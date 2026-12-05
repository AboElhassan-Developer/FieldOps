namespace FieldOps.Modules.Identity.Application.Registration;

/// <summary>Limits how many registrations one client IP address can make in a time window.</summary>
public sealed class RegistrationRateLimitOptions
{
    public const string SectionName = "RateLimiting:Registration";

    /// <summary>Rate limiter policy applied to the registration endpoint.</summary>
    public const string PolicyName = "identity-registration";

    public int PermitLimit { get; set; } = 5;

    public TimeSpan Window { get; set; } = TimeSpan.FromHours(1);
}
