namespace FieldOps.SharedKernel.Results;

/// <summary>Category of an expected error; determines the HTTP status code returned to the client.</summary>
public enum ErrorKind
{
    /// <summary>The request breaks a business rule (400).</summary>
    Validation,

    /// <summary>The requested resource does not exist (404).</summary>
    NotFound,

    /// <summary>The request conflicts with the current state, e.g. a duplicate (409).</summary>
    Conflict,

    /// <summary>The caller could not be authenticated, e.g. invalid credentials (401).</summary>
    Unauthorized,

    /// <summary>The caller is known but not allowed to perform the action (403).</summary>
    Forbidden,
}
