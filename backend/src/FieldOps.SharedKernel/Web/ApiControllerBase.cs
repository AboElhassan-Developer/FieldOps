using FieldOps.SharedKernel.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FieldOps.SharedKernel.Web;

/// <summary>Base class for API controllers in every module.</summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Converts an expected business error into a ProblemDetails response.</summary>
    protected ObjectResult Problem(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var statusCode = error.Kind switch
        {
            ErrorKind.Validation => StatusCodes.Status400BadRequest,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            _ => throw new ArgumentOutOfRangeException(nameof(error), error.Kind, "Unsupported error kind."),
        };

        // Field errors use the same response shape as request validation errors.
        var problem = error.FieldErrors.Count > 0
            ? ProblemDetailsFactory.CreateValidationProblemDetails(
                HttpContext, ToModelState(error.FieldErrors), statusCode, detail: error.Message)
            : ProblemDetailsFactory.CreateProblemDetails(HttpContext, statusCode, detail: error.Message);

        problem.Extensions[ErrorCodes.ExtensionKey] = error.Code;

        return new ObjectResult(problem) { StatusCode = statusCode };
    }

    private static ModelStateDictionary ToModelState(IReadOnlyDictionary<string, string[]> fieldErrors)
    {
        var modelState = new ModelStateDictionary();
        foreach (var (field, messages) in fieldErrors)
        {
            foreach (var message in messages)
            {
                modelState.AddModelError(field, message);
            }
        }

        return modelState;
    }
}
