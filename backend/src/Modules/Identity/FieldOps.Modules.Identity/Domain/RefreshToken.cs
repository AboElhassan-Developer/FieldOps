namespace FieldOps.Modules.Identity.Domain;

/// <summary>
/// A refresh token of one sign-in session. Tokens rotated from the same sign-in share a <see cref="FamilyId"/>;
/// only a hash of the token value is stored.
/// </summary>
public sealed class RefreshToken
{
    /// <summary>Length of a hex-encoded SHA-256 hash.</summary>
    public const int TokenHashLength = 64;

    private RefreshToken()
    {
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    /// <summary>Groups all tokens rotated from one sign-in.</summary>
    public Guid FamilyId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Absolute end of the sign-in session; rotation never extends a token beyond it.</summary>
    public DateTimeOffset SessionExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public Guid? ReplacedByTokenId { get; private set; }

    /// <summary>Creates the first token of a new sign-in session.</summary>
    public static RefreshToken StartSession(
        Guid userId, string tokenHash, DateTimeOffset now, TimeSpan lifetime, TimeSpan sessionLifetime)
    {
        var sessionExpiresAt = now + sessionLifetime;
        return Create(userId, Guid.CreateVersion7(), tokenHash, now, lifetime, sessionExpiresAt);
    }

    /// <summary>Creates the next token of this session; the caller revokes this token.</summary>
    public RefreshToken Rotate(string tokenHash, DateTimeOffset now, TimeSpan lifetime) =>
        Create(UserId, FamilyId, tokenHash, now, lifetime, SessionExpiresAt);

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    private static RefreshToken Create(
        Guid userId, Guid familyId, string tokenHash, DateTimeOffset now, TimeSpan lifetime, DateTimeOffset sessionExpiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentOutOfRangeException.ThrowIfNotEqual(tokenHash.Length, TokenHashLength, nameof(tokenHash));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero, nameof(lifetime));

        var expiresAt = now + lifetime;

        return new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = expiresAt < sessionExpiresAt ? expiresAt : sessionExpiresAt,
            SessionExpiresAt = sessionExpiresAt,
        };
    }
}
