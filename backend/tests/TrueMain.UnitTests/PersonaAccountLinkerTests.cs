using AwesomeAssertions;
using Data;
using Data.Entities;
using Microsoft.EntityFrameworkCore;
using TrueMain.Requests.Ops;
using TrueMain.Services.Personas.Conflicts;
using TrueMain.Services.Personas.Editing;

namespace TrueMain.UnitTests;

/// <summary>
/// The account decisions a persona upsert takes before it needs the database: a malformed Riot ID,
/// one an operator excluded, and one the persona already holds linked. The context refuses every
/// connection, so a decision that reached the database would throw instead of answering.
/// </summary>
public sealed class PersonaAccountLinkerTests
{
    [Theory]
    [InlineData("", "EUW", "EUW1")]
    [InlineData("Faker", "", "KR")]
    [InlineData("undefined", "EUW", "EUW1")]
    [InlineData("Faker", "null", "KR")]
    [InlineData("ThisGameNameIsFarLongerThanThirtyTwoCharacters", "EUW", "EUW1")]
    [InlineData("Faker", "TAGLINE99", "KR")]
    [InlineData("Faker", "KR1", "MOON1")]
    public async Task AMalformedRiotIdIsInvalid(string gameName, string tagLine, string platformId)
    {
        await using var db = CreateContext();
        var linker = CreateLinker(db);

        var result = await linker.MergeAccountAsync(
            new Persona { Slug = "someone", DisplayName = "Someone", Source = PersonaSource.Manual },
            new PersonaAccountEntry { GameName = gameName, TagLine = tagLine, PlatformId = platformId },
            PersonaSource.Manual,
            seedMissing: true,
            PersonaExclusions.None,
            CancellationToken.None);

        result.Status.Should().Be("invalid");
    }

    [Fact]
    public async Task ARiotIdAnOperatorExcludedIsExcluded_AndTheInputIsTrimmed()
    {
        await using var db = CreateContext();
        var linker = CreateLinker(db);
        var exclusions = new PersonaExclusions([PersonaExclusions.Key("KR", "Faker", "KR1")], []);

        var result = await linker.MergeAccountAsync(
            new Persona { Slug = "someone", DisplayName = "Someone", Source = PersonaSource.Manual },
            new PersonaAccountEntry { GameName = " Faker ", TagLine = "#kr1", PlatformId = "kr" },
            PersonaSource.Manual,
            seedMissing: true,
            exclusions,
            CancellationToken.None);

        result.Status.Should().Be("excluded");
        result.GameName.Should().Be("Faker");
        result.TagLine.Should().Be("kr1");
        result.PlatformId.Should().Be("KR");
    }

    [Fact]
    public async Task AnAccountThePersonaAlreadyHoldsLinkedStaysLinked()
    {
        await using var db = CreateContext();
        var linker = CreateLinker(db);
        var persona = new Persona { Slug = "someone", DisplayName = "Someone", Source = PersonaSource.Manual };
        persona.Accounts.Add(new PersonaAccount
        {
            GameName = "Faker",
            TagLine = "KR1",
            PlatformId = "KR",
            RiotAccountId = Guid.NewGuid(),
            Source = PersonaSource.Manual,
        });

        var result = await linker.MergeAccountAsync(
            persona,
            new PersonaAccountEntry { GameName = "faker", TagLine = "kr1", PlatformId = "KR" },
            PersonaSource.Manual,
            seedMissing: true,
            PersonaExclusions.None,
            CancellationToken.None);

        result.Status.Should().Be("linked");
        persona.Accounts.Should().ContainSingle();
    }

    [Fact]
    public async Task NoPendingAccountMeansNothingToResolve()
    {
        await using var db = CreateContext();
        var linker = CreateLinker(db);

        var resolve = () => linker.ResolvePendingAsync(
            new Persona { Slug = "someone", DisplayName = "Someone", Source = PersonaSource.Manual },
            [],
            PersonaExclusions.None,
            CancellationToken.None);

        await resolve.Should().NotThrowAsync();
    }

    private static PersonaAccountLinker CreateLinker(TrueMainDbContext db) =>
        new(db, seedRequestService: null!, new PersonaConflictRecorder(db, TimeProvider.System), TimeProvider.System);

    private static TrueMainDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TrueMainDbContext>()
            .UseNpgsql("Host=localhost;Database=truemain-persona-linker;Username=none;Password=none")
            .AddInterceptors(new RefuseConnections())
            .Options;

        return new TrueMainDbContext(options);
    }
}
