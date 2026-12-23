using AwesomeAssertions;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class RiotAccountRiotIdCollisionTests(PostgresFixture fixture) : PostgresIntegrationTest(fixture)
{
    private const string Platform = "KR";

    [Fact]
    public async Task RenamingAnAccountOntoAnotherRowsRiotId_DoesNotViolateAConstraint()
    {
        // Riot IDs are recyclable: when a player renames, their old Riot ID is
        // free for someone else to take. Between two refresh cycles a stale row
        // and a freshly renamed one therefore legitimately carry the same
        // GameName/TagLine on the same platform. A unique index there would fail
        // the entire AccountRefresh batch (23505), leaving every account in the
        // batch unrefreshed cycle after cycle.
        var now = DateTime.UtcNow;

        await using (var seed = Postgres.CreateDbContext())
        {
            seed.RiotAccounts.Add(new RiotAccountBuilder()
                .WithPlatformId(Platform)
                .WithPuuid("puuid-stale")
                .WithGameName("Faker")
                .WithTagLine("KR1")
                .Build());
            seed.RiotAccounts.Add(new RiotAccountBuilder()
                .WithPlatformId(Platform)
                .WithPuuid("puuid-renamed")
                .WithGameName("Someone")
                .WithTagLine("KR2")
                .Build());
            await seed.SaveChangesAsync();
        }

        await using (var db = Postgres.CreateDbContext())
        {
            var renamed = db.RiotAccounts.Single(a => a.Puuid == "puuid-renamed");
            renamed.GameName = "Faker";
            renamed.TagLine = "KR1";
            renamed.UpdatedAtUtc = now;

            var save = async () => await db.SaveChangesAsync();
            await save.Should().NotThrowAsync();
        }

        await using var verify = Postgres.CreateDbContext();
        verify.RiotAccounts
            .Count(a => a.GameName == "Faker" && a.TagLine == "KR1" && a.PlatformId == Platform)
            .Should().Be(2);
    }
}
