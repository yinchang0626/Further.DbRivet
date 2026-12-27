# Further.DbRivet

Database capabilities outside ORM. This is an ABP standard module, not a DDD
module: no entities, repositories, EF Core integration, application services or
HTTP API. Localization is provided by Contracts in English and Traditional Chinese.

## Install

Requires .NET 10 or .NET 11. Consumers use `Further.DbRivet.Contracts`; hosts additionally
use `Further.DbRivet`. Both packages are published to NuGet.org and GitHub Packages.
Prefer NuGet.org for downloads without authentication.

```shell
dotnet add package Further.DbRivet --source https://api.nuget.org/v3/index.json
```

This project is MIT licensed. See [release instructions](docs/releasing.md) for
versioning, registry setup and source-submodule alignment.

## Transaction Locks

Consumers reference `Further.DbRivet.Contracts` and depend on
`DbRivetContractsModule`. A host loads `DbRivetModule`, which currently registers
the PostgreSQL implementation of `ITransactionLock`.

```csharp
await transactionLock.AcquireAsync(
    transaction,
    resourceName,
    timeout: TimeSpan.FromSeconds(30),
    cancellationToken: cancellationToken);
```

- Supply an existing, active `IDbTransaction`; the current provider requires
  `NpgsqlTransaction`. There is no fallback to a process or Redis lock.
- The caller owns the transaction, connection, commit and rollback. Returning
  from `AcquireAsync` does not release the lock. There is no disposable lock handle.
- A transaction can acquire the same name again. Rollback to a savepoint before
  acquisition releases that lock; a later acquisition checks the database again.
- Names are exact and case-sensitive. Callers define their business scope and
  isolation level. All cooperating writers must use the same name/protocol.
- A null timeout waits indefinitely; zero never waits. A finite timeout must be
  between zero and `Int32.MaxValue` milliseconds. Cancellation stops acquisition;
  callers remain responsible for transaction cleanup when an operation fails.
- Do not execute concurrent operations on the same transaction/connection.

The PostgreSQL name protocol is UTF-8, SHA-256, then the first eight bytes read
as a big-endian signed integer. This retains compatibility with the previous WG
CaseApply SQL lock. Changing either the scope serialization or hash protocol
requires coordinating all writers, including old instances during deployment.

`DistributedLock.Postgres` handles contended acquisition and its timeout/cancel
behavior. A non-blocking `pg_try_advisory_xact_lock` probe preserves PostgreSQL's
reentrant behavior, which the package otherwise rejects. No ownership cache is
maintained in memory.

## Host Integration

The host adapter checks its business scope and unit of work, then passes the
active transaction and serialized resource name to `ITransactionLock`. The module
does not reference business entities, tenants, organizations or EF Core. Hosts
load the implementation; consumers can reference only Contracts.

This module does not register or replace `IDistributedLockProvider` or
`IAbpDistributedLock`. ABP's existing Redis distributed locks remain independent.

## Verification

```powershell
dotnet test Further.DbRivet.slnx -c Release
```

The PostgreSQL tests default to Docker and use a disposable PostgreSQL container.
CI supplies a workflow-local PostgreSQL service through `DBRIVET_TEST_POSTGRES`
(an Npgsql connection string), without exposing the host Docker socket. For this
mode, use a dedicated test database; the fixture does not own or remove it.
They cover transaction completion, reentrancy, independent names, savepoint
rollback, timeout, cancellation and legacy lock-key compatibility. No development
database is used.

Provider API reference:
https://github.com/madelson/DistributedLock/blob/master/docs/DistributedLock.Postgres.md
