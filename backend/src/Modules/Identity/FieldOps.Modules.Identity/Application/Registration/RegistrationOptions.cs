namespace FieldOps.Modules.Identity.Application.Registration;

/// <summary>Company self-registration settings.</summary>
public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    /// <summary>
    /// When false the registration endpoint responds as if it did not exist, e.g. on a public demo
    /// whose hosting terms do not allow collecting real users' personal data.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
