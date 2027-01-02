using FieldOps.SharedKernel.Persistence;
using FluentValidation;

namespace FieldOps.SharedKernel.Validation;

public static class RowVersionRules
{
    /// <summary>The <c>version</c> the client read must be sent back unchanged.</summary>
    public static IRuleBuilderOptions<T, string> RowVersion<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(Persistence.RowVersion.IsValid)
            .WithMessage("The version is missing or not valid. Reload and try again.");
}
