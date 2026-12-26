using System.ComponentModel.DataAnnotations;
using System.Text;

namespace FieldOps.Modules.Identity.Application.Authentication;

/// <summary>Access token settings. The signing key is a secret and must come from secure configuration.</summary>
public sealed class JwtOptions : IValidatableObject
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 requires a key of at least 256 bits.</summary>
    public const int MinimumSigningKeyBytes = 32;

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Required]
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Encoding.UTF8.GetByteCount(SigningKey) < MinimumSigningKeyBytes)
        {
            yield return new ValidationResult(
                $"The JWT signing key must be at least {MinimumSigningKeyBytes} bytes.", [nameof(SigningKey)]);
        }

        if (AccessTokenLifetime <= TimeSpan.Zero)
        {
            yield return new ValidationResult("The access token lifetime must be positive.", [nameof(AccessTokenLifetime)]);
        }
    }
}
