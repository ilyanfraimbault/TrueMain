using AwesomeAssertions;
using Data.Entities;
using Ingestor.Options;
using Ingestor.Persistence;
using Ingestor.Processes;
using Ingestor.Processes.Components.Coverage;
using Ingestor.Processes.Summaries;
using Ingestor.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Observability.Ops;
using TrueMain.UnitTests.Fixtures;

namespace TrueMain.UnitTests;

public sealed class ScoringProcessNoOpTests
{
    [Fact]
    public async Task RunAsync_WhenNoCandidates_RecordsNoOpRun()
    {
        var sessionFactory = Substitute.For<IDataSessionFactory>();
        var session = Substitute.For<IDataSession>();
        var mainCandidates = Substitute.For<IMainCandidateRepository>();
        var runRecorder = Substitute.For<IProcessRunRecorder>();
        var coverageProvider = Substitute.For<IChampionCoverageProvider>();
        coverageProvider.GetSnapshotAsync(Arg.Any<IDataSession>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ChampionCoverageSnapshot.Empty));

        mainCandidates.GetNewBatchAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new List<MainCandidate>()));

        session.MainCandidates.Returns(mainCandidates);
        sessionFactory.CreateAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(session));

        var process = new ScoringProcess(
            NullLogger<ScoringProcess>.Instance,
            sessionFactory,
            coverageProvider,
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new ScoringOptions()),
            Microsoft.Extensions.Options.Options.Create(new MatchIngestionOptions()),
            Microsoft.Extensions.Options.Options.Create(new IntakeOptions()));

        await process.RunRecordedAsync(runRecorder);

        await runRecorder.Received(1).RecordStartAsync(
            "Scoring",
            Arg.Any<DateTime>(),
            Arg.Any<CancellationToken>());

        await runRecorder.Received(1).RecordAsync(
            Arg.Any<Guid>(),
            "Scoring",
            Arg.Any<DateTime>(),
            Arg.Any<DateTime>(),
            ProcessRunStatus.Success,
            Arg.Any<IProcessRunSummary>(),
            null,
            Arg.Any<CancellationToken>());

        await session.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_WhenCandidatesExist_UsesSingleSessionForScoringAndPromotion()
    {
        var sessionFactory = Substitute.For<IDataSessionFactory>();
        var session = Substitute.For<IDataSession>();
        var mainCandidates = Substitute.For<IMainCandidateRepository>();
        var runRecorder = Substitute.For<IProcessRunRecorder>();
        var coverageProvider = Substitute.For<IChampionCoverageProvider>();
        coverageProvider.GetSnapshotAsync(Arg.Any<IDataSession>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ChampionCoverageSnapshot.Empty));
        var candidate = new MainCandidate
        {
            PlatformId = "KR",
            Puuid = "puuid-score-1",
            ChampionId = 22,
            ChampionRankInMasteryTop = 1,
            ChampionPoints = 750_000,
            LastPlayTimeUtc = DateTime.UtcNow.AddDays(-1),
            DiscoveredAtUtc = DateTime.UtcNow.AddHours(-1),
            Status = MainCandidateStatus.New
        };

        mainCandidates.GetNewBatchAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(new List<MainCandidate> { candidate }),
                Task.FromResult(new List<MainCandidate>()));
        mainCandidates.GetScoredByPlatformAsync("KR", Arg.Any<int>(), Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new List<MainCandidate> { candidate }));

        session.MainCandidates.Returns(mainCandidates);
        sessionFactory.CreateAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(session));

        var process = new ScoringProcess(
            NullLogger<ScoringProcess>.Instance,
            sessionFactory,
            coverageProvider,
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new ScoringOptions()),
            Microsoft.Extensions.Options.Options.Create(new MatchIngestionOptions()),
            Microsoft.Extensions.Options.Options.Create(new IntakeOptions()));

        await process.RunRecordedAsync(runRecorder);

        await sessionFactory.Received(1).CreateAsync(Arg.Any<CancellationToken>());
        await coverageProvider.Received(1).GetSnapshotAsync(session, Arg.Any<CancellationToken>());
        await mainCandidates.Received(1).GetScoredByPlatformAsync("KR", Arg.Any<int>(), Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_AppliesScarcityBonus_ForUnderCoveredChampion()
    {
        // Same candidate scored under an under-covered snapshot (champion 22 has 0 mains,
        // deficit = 1) must outscore the neutral baseline where the scarcity term is 0.
        // Champion 22 is absent from this populated snapshot (the WHERE IsMain query never
        // returns a 0 count), so its deficit is 1 — exercising the realistic absent-key path.
        var scarceScore = await ScoreSingleCandidateAsync(
            new ChampionCoverageSnapshot(new Dictionary<(string, int), int> { [("KR", 99)] = 5 }, targetMainsPerChampion: 20));
        var neutralScore = await ScoreSingleCandidateAsync(ChampionCoverageSnapshot.Empty);

        // scarcityWeight 0.25, deficit 1, weight-sum 1.25 => a ~20-point bonus
        // (100 * 0.25 / 1.25). Assert the magnitude, not just the direction.
        scarceScore.Should().BeGreaterThan(neutralScore + 15);
    }

    [Fact]
    public async Task RunAsync_PassesSaturatedChampions_ToThePromotionQueue()
    {
        // Champions already at the coverage target must reach the promotion query as
        // deprioritised, so their candidates only take the slots under-covered champions
        // leave free — the depth-over-breadth lever on the intake side.
        var sessionFactory = Substitute.For<IDataSessionFactory>();
        var session = Substitute.For<IDataSession>();
        var mainCandidates = Substitute.For<IMainCandidateRepository>();
        var candidate = new MainCandidate
        {
            PlatformId = "KR",
            Puuid = "puuid-saturated-1",
            ChampionId = 22,
            ChampionRankInMasteryTop = 1,
            ChampionPoints = 500_000,
            LastPlayTimeUtc = DateTime.UtcNow.AddDays(-1),
            DiscoveredAtUtc = DateTime.UtcNow.AddHours(-1),
            Status = MainCandidateStatus.New
        };

        mainCandidates.GetNewBatchAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(new List<MainCandidate> { candidate }),
                Task.FromResult(new List<MainCandidate>()));
        mainCandidates.GetScoredByPlatformAsync("KR", Arg.Any<int>(), Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new List<MainCandidate> { candidate }));

        session.MainCandidates.Returns(mainCandidates);
        sessionFactory.CreateAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(session));

        var coverageProvider = Substitute.For<IChampionCoverageProvider>();
        coverageProvider.GetSnapshotAsync(Arg.Any<IDataSession>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ChampionCoverageSnapshot(
                new Dictionary<(string, int), int> { [("KR", 22)] = 40, [("KR", 51)] = 2 },
                targetMainsPerChampion: 20)));

        var process = new ScoringProcess(
            NullLogger<ScoringProcess>.Instance,
            sessionFactory,
            coverageProvider,
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new ScoringOptions()),
            Microsoft.Extensions.Options.Options.Create(new MatchIngestionOptions()),
            Microsoft.Extensions.Options.Options.Create(new IntakeOptions()));

        await process.RunCoreAsync(RunInput.Whole, CancellationToken.None);

        await mainCandidates.Received(1).GetScoredByPlatformAsync(
            "KR",
            Arg.Any<int>(),
            Arg.Is<IReadOnlyCollection<int>>(ids => ids.Contains(22) && !ids.Contains(51)),
            Arg.Any<CancellationToken>());
    }

    private static async Task<double> ScoreSingleCandidateAsync(ChampionCoverageSnapshot coverage)
    {
        var sessionFactory = Substitute.For<IDataSessionFactory>();
        var session = Substitute.For<IDataSession>();
        var mainCandidates = Substitute.For<IMainCandidateRepository>();
        var candidate = new MainCandidate
        {
            PlatformId = "KR",
            Puuid = "puuid-scarce-1",
            ChampionId = 22,
            ChampionRankInMasteryTop = 3,
            ChampionPoints = 200_000,
            LastPlayTimeUtc = DateTime.UtcNow.AddDays(-2),
            DiscoveredAtUtc = DateTime.UtcNow.AddHours(-1),
            Status = MainCandidateStatus.New
        };

        mainCandidates.GetNewBatchAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(new List<MainCandidate> { candidate }),
                Task.FromResult(new List<MainCandidate>()));
        mainCandidates.GetScoredByPlatformAsync("KR", Arg.Any<int>(), Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new List<MainCandidate> { candidate }));

        session.MainCandidates.Returns(mainCandidates);
        sessionFactory.CreateAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(session));

        var coverageProvider = Substitute.For<IChampionCoverageProvider>();
        coverageProvider.GetSnapshotAsync(Arg.Any<IDataSession>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(coverage));

        var process = new ScoringProcess(
            NullLogger<ScoringProcess>.Instance,
            sessionFactory,
            coverageProvider,
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new ScoringOptions()),
            Microsoft.Extensions.Options.Options.Create(new MatchIngestionOptions()),
            Microsoft.Extensions.Options.Options.Create(new IntakeOptions()));

        await process.RunCoreAsync(RunInput.Whole, CancellationToken.None);

        return candidate.Score;
    }
}
