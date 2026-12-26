namespace FieldOps.Modules.Identity.Infrastructure.RateLimiting;

/// <summary>Rate limiter policies for the anonymous identity endpoints, partitioned by client IP address.</summary>
public static class IdentityRateLimitPolicies
{
    /// <summary>Company registration; configured in <c>RateLimiting:Registration</c>.</summary>
    public const string Registration = "identity-registration";

    /// <summary>Sign-in; configured in <c>RateLimiting:Login</c>. Also limits deliberate account lockouts.</summary>
    public const string Login = "identity-login";
}

/// <summary>Fixed window limit: at most <see cref="PermitLimit"/> requests per <see cref="Window"/>.</summary>
public sealed class FixedWindowRateLimitOptions
{
    public int PermitLimit { get; set; }

    public TimeSpan Window { get; set; }
}
