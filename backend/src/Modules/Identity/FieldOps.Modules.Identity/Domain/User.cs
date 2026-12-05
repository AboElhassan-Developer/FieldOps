using FieldOps.SharedKernel.Globalization;
using Microsoft.AspNetCore.Identity;

namespace FieldOps.Modules.Identity.Domain;

public sealed class User : IdentityUser<Guid>
{
    public const int FullNameMaxLength = 200;

    public User()
    {
        Id = Guid.CreateVersion7();
    }

    /// <summary>Owning tenant; null only for platform administrators.</summary>
    public Guid? TenantId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    /// <summary>Language code: <c>en</c> or <c>ar</c>.</summary>
    public string PreferredLanguage { get; private set; } = string.Empty;

    public bool MustChangePassword { get; private set; }

    /// <summary>Creates an active user of a tenant. The email is also the user name used to sign in.</summary>
    public static User CreateForTenant(Guid tenantId, string fullName, string email, string preferredLanguage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fullName.Trim().Length, FullNameMaxLength, nameof(fullName));

        if (!SupportedLanguages.IsSupported(preferredLanguage))
        {
            throw new ArgumentException($"'{preferredLanguage}' is not a supported language.", nameof(preferredLanguage));
        }

        var normalizedEmail = email.Trim();

        return new User
        {
            TenantId = tenantId,
            FullName = fullName.Trim(),
            Email = normalizedEmail,
            UserName = normalizedEmail,
            PreferredLanguage = preferredLanguage,
        };
    }
}
