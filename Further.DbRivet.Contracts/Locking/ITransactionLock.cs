using System.Data;

namespace Further.DbRivet.Locking;

/// <summary>
/// Acquires an exclusive named lock on a caller-owned database transaction.
/// </summary>
/// <remarks>
/// The caller supplies a stable, namespaced name and owns the transaction and connection.
/// Successful acquisition does not commit, dispose or release the transaction. The lock
/// remains held until transaction completion or rollback to a preceding savepoint.
/// Repeated acquisition on the same transaction is allowed; concurrent use of the same
/// transaction/connection is not. All cooperating writers must use the same name/protocol.
/// Business scope, authorization and the required isolation level belong to the caller.
/// </remarks>
public interface ITransactionLock
{
    /// <param name="transaction">An active transaction supported by the host's provider.</param>
    /// <param name="name">An exact, case-sensitive resource name; never trimmed or normalized.</param>
    /// <param name="timeout">Wait limit; null means indefinitely, zero means do not wait.</param>
    /// <param name="cancellationToken">Cancels acquisition, not the caller's transaction.</param>
    Task AcquireAsync(IDbTransaction transaction, string name, TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}
