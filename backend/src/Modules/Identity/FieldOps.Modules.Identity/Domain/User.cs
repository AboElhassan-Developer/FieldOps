using FieldOps.SharedKernel.Globalization;
using FieldOps.SharedKernel.Persistence;
using Microsoft.AspNetCore.Identity;

namespace FieldOps.Modules.Identity.Domain;

public sealed class User : IdentityUser<Guid>, IAuditable
{
    public const int FullNameMaxLength = 200;
    public const int PhoneNumberMaxLength = 32;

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

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The admin who added the user; null for self-registered company owners.</summary>
    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public Guid? ModifiedBy { get; private set; }

    /// <summary>
    /// Creates an active user of a tenant. The email is also the user name used to sign in.
    /// Users created by an admin with a temporary password must change it on first sign-in.
    /// </summary>
    public static User CreateForTenant(
        Guid tenantId,
        string fullName,
        string email,
        string preferredLanguage,
        string? phoneNumber = null,
        bool mustChangePassword = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        if (!SupportedLanguages.IsSupported(preferredLanguage))
        {
            throw new ArgumentException($"'{preferredLanguage}' is not a supported language.", nameof(preferredLanguage));
        }

        var normalizedEmail = email.Trim();

        var user = new User
        {
            TenantId = tenantId,
            Email = normalizedEmail,
            UserName = normalizedEmail,
            PreferredLanguage = preferredLanguage,
            MustChangePassword = mustChangePassword,
        };
        user.UpdateDetails(fullName, phoneNumber);
        return user;
    }

    public void UpdateDetails(string fullName, string? phoneNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fullName.Trim().Length, FullNameMaxLength, nameof(fullName));

        var phone = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
        if (phone is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(phone.Length, PhoneNumberMaxLength, nameof(phoneNumber));
        }

        FullName = fullName.Trim();
        PhoneNumber = phone;
    }

    /// <summary>Blocks sign-in; the user's records and history are kept.</summary>
    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;

    /// <summary>Requires the user to replace a temporary password at the next sign-in.</summary>
    public void RequirePasswordChange() => MustChangePassword = true;

    /// <summary>The user chose their own password; a temporary password no longer applies.</summary>
    public void PasswordChanged() => MustChangePassword = false;

    public void ChangePreferredLanguage(string language)
    {
        if (!SupportedLanguages.IsSupported(language))
        {
            throw new ArgumentException($"'{language}' is not a supported language.", nameof(language));
        }

        PreferredLanguage = language;
    }
}
