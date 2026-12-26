using System.Security.Claims;
using System.Text;
using FieldOps.Modules.Identity.Domain;
using FieldOps.SharedKernel.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FieldOps.Modules.Identity.Application.Authentication;

public sealed record AccessToken(string Value, TimeSpan Lifetime);

/// <summary>Creates signed JWT access tokens.</summary>
public sealed class AccessTokenIssuer(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _tokenHandler = new();

    /// <param name="sessionId">The sign-in session (refresh token family) the token belongs to.</param>
    public AccessToken Issue(User user, IEnumerable<string> roles, Guid? sessionId)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(roles);

        var settings = options.Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        List<Claim> claims =
        [
            new(FieldOpsClaimTypes.UserId, user.Id.ToString()),
            new(FieldOpsClaimTypes.TokenId, Guid.NewGuid().ToString()),
            new(FieldOpsClaimTypes.Email, user.Email ?? string.Empty),
        ];

        if (user.TenantId is { } tenantId)
        {
            claims.Add(new Claim(FieldOpsClaimTypes.TenantId, tenantId.ToString()));
        }

        if (sessionId is { } session)
        {
            claims.Add(new Claim(FieldOpsClaimTypes.SessionId, session.ToString()));
        }

        if (user.MustChangePassword)
        {
            claims.Add(new Claim(FieldOpsClaimTypes.MustChangePassword, "true"));
        }

        claims.AddRange(roles.Select(role => new Claim(FieldOpsClaimTypes.Role, role)));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = now + settings.AccessTokenLifetime,
            SigningCredentials = new SigningCredentials(CreateSigningKey(settings), SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(_tokenHandler.CreateToken(descriptor), settings.AccessTokenLifetime);
    }

    public static SymmetricSecurityKey CreateSigningKey(JwtOptions settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
    }
}
