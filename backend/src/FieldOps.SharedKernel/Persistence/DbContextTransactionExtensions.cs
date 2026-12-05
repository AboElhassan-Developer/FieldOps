using FieldOps.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.SharedKernel.Persistence;

public static class DbContextTransactionExtensions
{
    /// <summary>
    /// Runs <paramref name="operation"/> in a database transaction inside the context's execution strategy,
    /// so the whole unit is retried on transient failures. The transaction is committed only when the
    /// operation returns a successful result; a failed result or an exception rolls everything back.
    /// </summary>
    /// <remarks>
    /// The change tracker is cleared before each attempt, so all changes must be made inside
    /// <paramref name="operation"/>; anything tracked before the call is discarded.
    /// </remarks>
    public static Task<TResult> ExecuteInTransactionAsync<TResult>(
        this DbContext dbContext,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken)
        where TResult : Result
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(operation);

        var strategy = dbContext.Database.CreateExecutionStrategy();

        return strategy.ExecuteAsync(
            async attemptCancellationToken =>
            {
                dbContext.ChangeTracker.Clear();

                await using var transaction = await dbContext.Database.BeginTransactionAsync(attemptCancellationToken);

                var result = await operation(attemptCancellationToken);

                if (result.IsSuccess)
                {
                    await transaction.CommitAsync(attemptCancellationToken);
                }
                else
                {
                    await transaction.RollbackAsync(attemptCancellationToken);
                }

                return result;
            },
            cancellationToken);
    }
}
