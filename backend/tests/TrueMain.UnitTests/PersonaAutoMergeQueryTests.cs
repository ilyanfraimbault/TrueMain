using System.Data.Common;
using AwesomeAssertions;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrueMain.Services.Personas;

namespace TrueMain.UnitTests;

/// <summary>
/// The same-name conflict sweep picks its next conflict with a raw SQL query that already orders
/// and limits itself to one row. EF wraps raw SQL in a subquery, so taking that row with
/// <c>FirstOrDefault</c> made it log <see cref="CoreEventId.FirstWithoutOrderByAndFilterWarning"/>
/// at Warning on the API's startup sweep, seen in preprod.
///
/// <para>No database is involved: the warning is raised while EF compiles the query, so a context
/// that throws on it and refuses to open a connection tells the two apart.</para>
/// </summary>
public sealed class PersonaAutoMergeQueryTests
{
    [Fact]
    public async Task TheNextConflictReadCompilesWithoutTheFirstWithoutOrderByWarning()
    {
        await using var db = CreateContext();
        var service = new PersonaAutoMergeService(
            db,
            Substitute.For<IPersonaConflictResolutionService>(),
            new PersonaChannelConflictFinder(db),
            Substitute.For<IPersonaHomonymService>(),
            NullLogger<PersonaAutoMergeService>.Instance);

        var sweep = () => service.MergeHomonymConflictsAsync(CancellationToken.None);

        await sweep.Should().ThrowAsync<QueryReachedTheDatabase>();
    }

    private static TrueMainDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TrueMainDbContext>()
            .UseNpgsql("Host=localhost;Database=truemain-sql-shape;Username=none;Password=none")
            .ConfigureWarnings(warnings => warnings.Throw(CoreEventId.FirstWithoutOrderByAndFilterWarning))
            .AddInterceptors(new RefuseConnections())
            .Options;

        return new TrueMainDbContext(options);
    }

    private sealed class QueryReachedTheDatabase : Exception;

    /// <summary>Stops a query once EF has compiled it, before any network call.</summary>
    private sealed class RefuseConnections : DbConnectionInterceptor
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
}
