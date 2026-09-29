using System.Data;
using Further.DbRivet.Locking;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;
using Xunit;

namespace Further.DbRivet.Tests;

[Trait("Category", "PostgreSql")]
public class PostgreSqlTransactionLockTests(PostgreSqlLockFixture fixture)
    : DbRivetIntegrationTestBase, IClassFixture<PostgreSqlLockFixture>
{
    [Theory]
    [InlineData("commit")]
    [InlineData("rollback")]
    [InlineData("dispose")]
    public async Task Same_Name_Waits_Until_Owning_Transaction_Ends(string completion)
    {
        var locks = GetRequiredService<ITransactionLock>();
        await using var first = await fixture.OpenAsync();
        await using var second = await fixture.OpenAsync();
        await using var tx1 = await first.BeginTransactionAsync();
        await using var tx2 = await second.BeginTransactionAsync();
        var name = $"DbRivet.Tests:{Guid.NewGuid():N}";

        await locks.AcquireAsync(tx1, name);
        await locks.AcquireAsync(tx1, name);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var waiting = locks.AcquireAsync(tx2, name, cancellationToken: cancellation.Token);
        try
        {
            await WaitForBlockedLockAsync(first, tx1, second.ProcessID);
            waiting.IsCompleted.ShouldBeFalse();
            // A different resource is independent, even while the first is held.
            await locks.AcquireAsync(tx1, name + ":other", TimeSpan.Zero);
            if (completion == "commit") await tx1.CommitAsync();
            else if (completion == "rollback") await tx1.RollbackAsync();
            else await tx1.DisposeAsync();
            await waiting;
            tx2.Connection.ShouldBeSameAs(second);
            await tx2.CommitAsync();
        }
        finally
        {
            await cancellation.CancelAsync();
            try { await waiting; } catch (OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task Reacquisition_After_Savepoint_Rollback_Must_Check_Actual_Database_Ownership()
    {
        var locks = GetRequiredService<ITransactionLock>();
        await using var first = await fixture.OpenAsync();
        await using var second = await fixture.OpenAsync();
        await using var tx1 = await first.BeginTransactionAsync();
        await using var tx2 = await second.BeginTransactionAsync();
        var name = $"DbRivet.Tests:{Guid.NewGuid():N}";

        await tx1.SaveAsync("before_lock");
        await locks.AcquireAsync(tx1, name);
        await tx1.RollbackAsync("before_lock");
        await locks.AcquireAsync(tx2, name, TimeSpan.Zero);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var waiting = locks.AcquireAsync(tx1, name, cancellationToken: cancellation.Token);
        try
        {
            await WaitForBlockedLockAsync(second, tx2, first.ProcessID);
            waiting.IsCompleted.ShouldBeFalse();
            await tx2.RollbackAsync();
            await waiting;
            await tx1.CommitAsync();
        }
        finally
        {
            await cancellation.CancelAsync();
            try { await waiting; } catch (OperationCanceledException) { }
        }
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("cancel")]
    public async Task Failed_Wait_Does_Not_Commit_Or_Dispose_The_Callers_Transaction(string failure)
    {
        var locks = GetRequiredService<ITransactionLock>();
        await using var first = await fixture.OpenAsync();
        await using var second = await fixture.OpenAsync();
        await using var tx1 = await first.BeginTransactionAsync();
        await using var tx2 = await second.BeginTransactionAsync();
        var name = $"DbRivet.Tests:{Guid.NewGuid():N}";
        await locks.AcquireAsync(tx1, name);

        if (failure == "timeout")
        {
            await Assert.ThrowsAsync<TimeoutException>(() =>
                locks.AcquireAsync(tx2, name, TimeSpan.FromMilliseconds(100)));
        }
        else
        {
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var waiting = locks.AcquireAsync(tx2, name, cancellationToken: cancellation.Token);
            try { await WaitForBlockedLockAsync(first, tx1, second.ProcessID); }
            finally { await cancellation.CancelAsync(); }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        }

        tx2.Connection.ShouldBeSameAs(second);
        // The provider must leave timeout settings and the surrounding transaction usable.
        await using (var probe = new NpgsqlCommand("SELECT 1", second, tx2))
            (await probe.ExecuteScalarAsync()).ShouldBe(1);
        await tx1.RollbackAsync();
        await locks.AcquireAsync(tx2, name, TimeSpan.Zero);
        await tx2.CommitAsync();
    }

    [Fact]
    public async Task Name_Protocol_Still_Contends_With_The_Previous_Raw_Sql_Key()
    {
        const string name = """["P0104.CaseApply","00000000-0000-0000-0000-000000000001","fixed-route-change","organization:00000000-0000-0000-0000-000000000002"]""";
        const long legacyKey = 2468087111775883664;
        var locks = GetRequiredService<ITransactionLock>();
        await using var first = await fixture.OpenAsync();
        await using var second = await fixture.OpenAsync();
        await using var tx1 = await first.BeginTransactionAsync();
        await using var tx2 = await second.BeginTransactionAsync();
        await using (var legacy = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@key)", first, tx1))
        {
            legacy.Parameters.AddWithValue("key", legacyKey);
            await legacy.ExecuteNonQueryAsync();
        }
        await Assert.ThrowsAsync<TimeoutException>(() => locks.AcquireAsync(tx2, name, TimeSpan.Zero));
        await tx1.CommitAsync();
        await locks.AcquireAsync(tx2, name, TimeSpan.Zero);
        await tx2.CommitAsync();
    }

    [Fact]
    public async Task Different_Names_Can_Be_Locked_By_Independent_Transactions()
    {
        var locks = GetRequiredService<ITransactionLock>();
        await using var first = await fixture.OpenAsync();
        await using var second = await fixture.OpenAsync();
        await using var tx1 = await first.BeginTransactionAsync();
        await using var tx2 = await second.BeginTransactionAsync();
        var name = $"DbRivet.Tests:{Guid.NewGuid():N}";
        await locks.AcquireAsync(tx1, name);
        await locks.AcquireAsync(tx2, name + ":different", TimeSpan.Zero);
        await tx1.CommitAsync();
        await tx2.CommitAsync();
    }

    [Fact]
    public async Task Should_Reject_Invalid_Inputs_And_Completed_Transactions()
    {
        var locks = GetRequiredService<ITransactionLock>();
        await using var connection = await fixture.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await Assert.ThrowsAsync<ArgumentNullException>(() => locks.AcquireAsync(null!, "name"));
        await Assert.ThrowsAsync<ArgumentException>(() => locks.AcquireAsync(transaction, " "));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            locks.AcquireAsync(transaction, "name", TimeSpan.FromSeconds(-2)));
        await Assert.ThrowsAsync<NotSupportedException>(() => locks.AcquireAsync(new UnsupportedTransaction(), "name"));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            locks.AcquireAsync(transaction, "name", cancellationToken: cancellation.Token));
        await transaction.CommitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => locks.AcquireAsync(transaction, "name"));
    }

    private sealed class UnsupportedTransaction : IDbTransaction
    {
        public IDbConnection? Connection => null;
        public IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        public void Commit() => throw new NotSupportedException();
        public void Rollback() => throw new NotSupportedException();
        public void Dispose() { }
    }

    private static async Task WaitForBlockedLockAsync(NpgsqlConnection observer,
        NpgsqlTransaction transaction, int pid)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            await using var command = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = @pid AND locktype = 'advisory' AND NOT granted)",
                observer, transaction);
            command.Parameters.AddWithValue("pid", pid);
            if ((bool)(await command.ExecuteScalarAsync())!) return;
            await Task.Delay(50);
        }
        Assert.Fail("The second transaction did not wait for the named database lock.");
    }
}

public sealed class PostgreSqlLockFixture : IAsyncLifetime
{
    private readonly string? _connectionString = Environment.GetEnvironmentVariable("DBRIVET_TEST_POSTGRES");
    private readonly PostgreSqlContainer? _postgres;

    public PostgreSqlLockFixture()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
            _postgres = new PostgreSqlBuilder("postgres:18-alpine")
                .WithDatabase("dbrivet_tests")
                .Build();
    }

    public async Task InitializeAsync()
    {
        if (_postgres != null) await _postgres.StartAsync();
        await using var connection = await OpenAsync();
    }

    public Task DisposeAsync() => _postgres?.DisposeAsync().AsTask() ?? Task.CompletedTask;

    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_postgres?.GetConnectionString() ?? _connectionString);
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
