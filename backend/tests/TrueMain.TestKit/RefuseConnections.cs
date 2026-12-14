using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TrueMain.TestKit;

/// <summary>
/// Stops a query once EF has compiled it, before any network call, so a test can assert on
/// the shape EF accepts (or the warnings it throws) without a database.
/// </summary>
public sealed class RefuseConnections : DbConnectionInterceptor
{
    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
        => throw new QueryReachedTheDatabase();

    public override InterceptionResult ConnectionOpening(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result)
        => throw new QueryReachedTheDatabase();
}

/// <summary>Thrown by <see cref="RefuseConnections"/> when EF tries to open a connection.</summary>
public sealed class QueryReachedTheDatabase : Exception;
