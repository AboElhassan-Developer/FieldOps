namespace FieldOps.SharedKernel.Results;

/// <summary>
/// An expected business error. <see cref="Code"/> is stable and machine-readable
/// (e.g. <c>email_already_registered</c>); <see cref="Message"/> is for people.
/// </summary>
public sealed record Error(string Code, string Message, ErrorKind Kind)
{
    private static readonly IReadOnlyDictionary<string, string[]> NoFieldErrors = new Dictionary<string, string[]>();

    /// <summary>Errors per request field (JSON property name), for validation errors detected by the business logic.</summary>
    public IReadOnlyDictionary<string, string[]> FieldErrors { get; init; } = NoFieldErrors;

    public static Error Validation(string code, string message) => new(code, message, ErrorKind.Validation);

    public static Error Validation(string code, string message, IReadOnlyDictionary<string, string[]> fieldErrors) =>
        new(code, message, ErrorKind.Validation) { FieldErrors = fieldErrors };

    public static Error NotFound(string code, string message) => new(code, message, ErrorKind.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorKind.Conflict);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorKind.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorKind.Forbidden);
}
