using System.Buffers.Binary;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Further.DbRivet.Locking;
using Medallion.Threading.Postgres;
using Npgsql;
using Volo.Abp.DependencyInjection;

namespace Further.DbRivet.PostgreSql;

public sealed class PostgreSqlTransactionLock : ITransactionLock, ISingletonDependency
{
    public async Task AcquireAsync(IDbTransaction transaction, string name, TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (timeout is { } value && value != Timeout.InfiniteTimeSpan &&
            (value < TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue))
            throw new ArgumentOutOfRangeException(nameof(timeout));
        if (transaction is not NpgsqlTransaction postgresTransaction)
            throw new NotSupportedException("The PostgreSQL lock provider requires an Npgsql transaction.");
        var connection = postgresTransaction.Connection;
        if (connection is null || connection.State != ConnectionState.Open)
            throw new InvalidOperationException("Transaction locking requires an active transaction and open connection.");

        cancellationToken.ThrowIfCancellationRequested();
        // Keep the existing UTF-8 / SHA-256 / big-endian key protocol during rollout.
        var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(name)));

        // The package rejects reentrancy. PostgreSQL itself safely supports it, including
        // after rollback to a savepoint; do not cache ownership in process memory.
        await using var probe = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(@key)",
            connection, postgresTransaction);
        probe.Parameters.AddWithValue("key", key);
        if ((bool)(await probe.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!) return;

        await PostgresDistributedLock.AcquireWithTransactionAsync(
            new PostgresAdvisoryLockKey(key), postgresTransaction, timeout, cancellationToken)
            .ConfigureAwait(false);
    }
}
