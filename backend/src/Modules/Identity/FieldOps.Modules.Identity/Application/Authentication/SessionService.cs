using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using FieldOps.Modules.Identity.Domain;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FieldOps.Modules.Identity.Application.Authentication;

/// <summary>A refresh token value to send to the client, with its expiry.</summary>
public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>Tokens of a signed-in session: the access token response body and the refresh token for the cookie.</summary>
public sealed record SessionTokens(LoginResponse AccessToken, IssuedRefreshToken RefreshToken);

/// <summary>
/// Starts, refreshes and ends sign-in sessions (US-03). Refresh tokens are rotated on every use;
/// presenting a token that was already rotated revokes the whole session.
/// </summary>
public sealed partial class SessionService(
    IdentityModuleDbContext dbContext,
    UserManager<User> userManager,
    AccessTokenIssuer accessTokenIssuer,
    IOptions<RefreshTokenOptions> options,
    TimeProvider timeProvider,
    ILogger<SessionService> logger)
{
    private const string TokenType = "Bearer";
    private const int TokenSizeInBytes = 32;

    public async Task<SessionTokens> StartAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        var (value, hash) = CreateTokenValue();
        var settings = options.Value;
        var refreshToken = RefreshToken.StartSession(
            user.Id, hash, timeProvider.GetUtcNow(), settings.Lifetime, settings.SessionLifetime);

        dbContext.RefreshTokens.Add(refreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new SessionTokens(
            await IssueAccessTokenAsync(user, refreshToken.FamilyId),
            new IssuedRefreshToken(value, refreshToken.ExpiresAt));
    }

    public async Task<Result<SessionTokens>> RefreshAsync(string? tokenValue, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(tokenValue))
        {
            return SessionErrors.InvalidRefreshToken;
        }

        var tokenHash = Hash(tokenValue);
        var current = await dbContext.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
        if (current is null)
        {
            return SessionErrors.InvalidRefreshToken;
        }

        var now = timeProvider.GetUtcNow();

        if (current.RevokedAt is not null)
        {
            // An already rotated token is being used again: it may have been stolen. End the whole session.
            await RevokeSessionAsync(current.FamilyId, now, cancellationToken);
            LogTokenReuse(logger, current.UserId, current.FamilyId);
            return SessionErrors.InvalidRefreshToken;
        }

        if (current.IsExpired(now))
        {
            return SessionErrors.InvalidRefreshToken;
        }

        var user = await userManager.FindByIdAsync(current.UserId.ToString());
        var accessError = user is null ? SessionErrors.InvalidRefreshToken : await GetAccessErrorAsync(user, cancellationToken);
        if (accessError is not null)
        {
            await RevokeSessionAsync(current.FamilyId, now, cancellationToken);
            return accessError;
        }

        var (value, hash) = CreateTokenValue();
        var rotation = await dbContext.ExecuteInTransactionAsync<Result<RefreshToken>>(
            async token =>
            {
                var next = current.Rotate(hash, now, options.Value.Lifetime);

                // Conditional update: of two concurrent refreshes with the same token, only one can revoke it.
                var revoked = await dbContext.RefreshTokens
                    .Where(refreshToken => refreshToken.Id == current.Id && refreshToken.RevokedAt == null)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(refreshToken => refreshToken.RevokedAt, now)
                            .SetProperty(refreshToken => refreshToken.ReplacedByTokenId, next.Id),
                        token);
                if (revoked == 0)
                {
                    return SessionErrors.InvalidRefreshToken;
                }

                dbContext.RefreshTokens.Add(next);
                await dbContext.SaveChangesAsync(token);
                return next;
            },
            cancellationToken);

        if (rotation.IsFailure)
        {
            return rotation.Error;
        }

        return new SessionTokens(
            await IssueAccessTokenAsync(user!, current.FamilyId),
            new IssuedRefreshToken(value, rotation.Value.ExpiresAt));
    }

    /// <summary>Ends the session of the given refresh token. Unknown or empty tokens are ignored.</summary>
    public async Task EndAsync(string? tokenValue, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(tokenValue))
        {
            return;
        }

        var tokenHash = Hash(tokenValue);
        var familyId = await dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => (Guid?)token.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);

        if (familyId is { } id)
        {
            await RevokeSessionAsync(id, timeProvider.GetUtcNow(), cancellationToken);
        }
    }

    /// <summary>
    /// Ends every session of the user except <paramref name="keepSessionId"/>, e.g. after a password change.
    /// Without a session to keep, all sessions end.
    /// </summary>
    public Task<int> EndAllForUserExceptAsync(Guid userId, Guid? keepSessionId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null && token.FamilyId != keepSessionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
    }

    /// <summary>Ends every session of the user, e.g. after deactivation or a password reset.</summary>
    public Task<int> EndAllForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
    }

    private async Task<Error?> GetAccessErrorAsync(User user, CancellationToken cancellationToken)
    {
        if (!user.IsActive)
        {
            return LoginErrors.UserDeactivated;
        }

        var tenantSuspended = user.TenantId is { } tenantId && await dbContext.Tenants.AnyAsync(
            tenant => tenant.Id == tenantId && tenant.Status == TenantStatus.Suspended,
            cancellationToken);

        return tenantSuspended ? LoginErrors.TenantSuspended : null;
    }

    /// <summary>Issues an access token for an existing session, e.g. after the user changed their password.</summary>
    public async Task<LoginResponse> IssueAccessTokenAsync(User user, Guid? sessionId)
    {
        ArgumentNullException.ThrowIfNull(user);

        var roles = await userManager.GetRolesAsync(user);
        var accessToken = accessTokenIssuer.Issue(user, roles, sessionId);
        return new LoginResponse(
            accessToken.Value, TokenType, (int)accessToken.Lifetime.TotalSeconds, user.MustChangePassword);
    }

    private Task<int> RevokeSessionAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

    // 256 random bits: cannot be guessed, so a fast hash (SHA-256) is enough to protect stored values.
    private static (string Value, string Hash) CreateTokenValue()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenSizeInBytes));
        return (value, Hash(value));
    }

    private static string Hash(string tokenValue) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tokenValue)));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refresh token reuse detected for user {UserId}; session {FamilyId} revoked")]
    private static partial void LogTokenReuse(ILogger logger, Guid userId, Guid familyId);
}

internal static class SessionErrors
{
    public static readonly Error InvalidRefreshToken = Error.Unauthorized(
        "invalid_refresh_token",
        "The session has expired or is no longer valid. Sign in again.");
}
