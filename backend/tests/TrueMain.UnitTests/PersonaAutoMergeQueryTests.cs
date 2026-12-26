using System.Data.Common;
using AwesomeAssertions;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Observability.Logging;
using TrueMain.Services.Personas.Conflicts;
using TrueMain.Services.Personas.Editing;
using TrueMain.Services.Personas.Homonyms;
using TrueMain.Services.Personas.Merging;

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
        var merger = new PersonaMerger(db, TimeProvider.System);
        var auditLog = Substitute.For<IAuditLog>();
        var service = new PersonaAutoMergeService(
            db,
            new PersonaConflictResolutionService(
                db, merger, auditLog, NullLogger<PersonaConflictResolutionService>.Instance, TimeProvider.System),
            new PersonaChannelConflictFinder(db),
            new PersonaHomonymService(db, merger, new PersonaAudit(auditLog, NullLogger<PersonaAudit>.Instance)),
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
