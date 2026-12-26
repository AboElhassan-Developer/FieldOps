using System.ComponentModel.DataAnnotations;

namespace FieldOps.Modules.Identity.Application.Authentication;

/// <summary>Refresh token lifetimes for sign-in sessions.</summary>
public sealed class RefreshTokenOptions : IValidatableObject
{
    public const string SectionName = "RefreshTokens";

    /// <summary>Lifetime of each refresh token; every refresh issues a new one.</summary>
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromDays(7);

    /// <summary>Absolute session lifetime from sign-in; after it the user must sign in again.</summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromDays(30);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Lifetime <= TimeSpan.Zero)
        {
            yield return new ValidationResult("The refresh token lifetime must be positive.", [nameof(Lifetime)]);
        }

        if (SessionLifetime < Lifetime)
        {
            yield return new ValidationResult(
                "The session lifetime must be at least the refresh token lifetime.", [nameof(SessionLifetime)]);
        }
    }
}
