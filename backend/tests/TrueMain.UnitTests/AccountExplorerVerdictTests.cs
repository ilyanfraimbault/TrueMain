using AwesomeAssertions;
using Data.Entities;
using TrueMain.ReadModels.Ops;
using TrueMain.Services.Ops.Accounts;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.UnitTests;

/// <summary>
/// The account explorer's verdict ladder and pruning detection, exercised from
/// hand-built rows — no database involved.
/// </summary>
public sealed class AccountExplorerVerdictTests
{
    private static readonly DateTime Now = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ResolveState_InvalidAccount_WinsOverAnActiveMain()
    {
        var account = new RiotAccountBuilder().WithStatus(RiotAccountStatus.Invalid).Build();

        var state = AccountExplorerVerdict.ResolveState(account, [MainRow(isMain: true, isActive: true)], []);

        state.Should().Be(AccountPipelineState.Invalidated);
    }

    [Fact]
    public void ResolveState_QueuedCandidateAlone_IsTracked()
    {
        var state = AccountExplorerVerdict.ResolveState(
            new RiotAccountBuilder().Build(), [], [Candidate(MainCandidateStatus.Queued)]);

        state.Should().Be(AccountPipelineState.Tracked);
    }

    [Fact]
    public void ResolveState_QueuedCandidateOnAnIngestedAccount_IsNotTracked()
    {
        // Breadth only claims never-ingested accounts, so a leftover Queued row on an
        // ingested account without an active main puts it in neither arm.
        var account = new RiotAccountBuilder().Build();
        account.LastMatchIngestAtUtc = Now.AddDays(-2);

        var state = AccountExplorerVerdict.ResolveState(account, [], [Candidate(MainCandidateStatus.Queued)]);

        state.Should().Be(AccountPipelineState.CandidateOnly);
    }

    [Fact]
    public void IsInNewCandidateArm_RequiresAQueuedCandidateAndNoIngestHistory()
    {
        var fresh = new RiotAccountBuilder().Build();
        var ingested = new RiotAccountBuilder().Build();
        ingested.LastMatchIngestAtUtc = Now.AddDays(-2);
        List<AccountExplorerCandidateReadModel> queued = [Candidate(MainCandidateStatus.Queued)];

        AccountExplorerVerdict.IsInNewCandidateArm(fresh, queued).Should().BeTrue();
        AccountExplorerVerdict.IsInNewCandidateArm(ingested, queued).Should().BeFalse();
        AccountExplorerVerdict.IsInNewCandidateArm(fresh, [Candidate(MainCandidateStatus.Scored)]).Should().BeFalse();
        AccountExplorerVerdict.HasQueuedCandidate(queued).Should().BeTrue("the raw flag still reports the row");
    }

    [Fact]
    public void ResolveState_IngestedAccountWithAnActiveMain_StaysTrackedThroughDepth()
    {
        var account = new RiotAccountBuilder().Build();
        account.LastMatchIngestAtUtc = Now.AddDays(-2);

        var state = AccountExplorerVerdict.ResolveState(
            account, [MainRow(isMain: true, isActive: true)], [Candidate(MainCandidateStatus.Queued)]);

        state.Should().Be(AccountPipelineState.Tracked);
    }

    [Fact]
    public void ResolveState_OnlyInactiveMainRows_IsRetired()
    {
        var state = AccountExplorerVerdict.ResolveState(
            new RiotAccountBuilder().Build(), [MainRow(isMain: true, isActive: false)], []);

        state.Should().Be(AccountPipelineState.Retired);
    }

    [Fact]
    public void ResolveState_AnalysedButNoMain_IsNotAMain()
    {
        var state = AccountExplorerVerdict.ResolveState(
            new RiotAccountBuilder().Build(), [MainRow(isMain: false, isActive: true)], [Candidate(MainCandidateStatus.Validated)]);

        state.Should().Be(AccountPipelineState.NotAMain);
    }

    [Fact]
    public void ResolveState_CandidatesWithoutRows_IsCandidateOnly_AndNothingIsDiscovered()
    {
        AccountExplorerVerdict.ResolveState(new RiotAccountBuilder().Build(), [], [Candidate(MainCandidateStatus.Scored)])
            .Should().Be(AccountPipelineState.CandidateOnly);
        AccountExplorerVerdict.ResolveState(new RiotAccountBuilder().Build(), [], [])
            .Should().Be(AccountPipelineState.Discovered);
    }

    [Fact]
    public void DescribeState_CandidateOnly_ListsStatusesInFunnelOrder()
    {
        var candidates = new[]
        {
            Candidate(MainCandidateStatus.Processing),
            Candidate(MainCandidateStatus.Scored),
            Candidate(MainCandidateStatus.Scored)
        };

        var detail = AccountExplorerVerdict.DescribeState(
            AccountPipelineState.CandidateOnly, new RiotAccountBuilder().Build(), candidates, [], new AccountExplorerMatchesIngestedReadModel());

        detail.Should().Contain("(3 row(s), status Scored, Processing)");
        detail.Should().EndWith("MainAnalysis has never run on this account.");
    }

    [Fact]
    public void EvaluatePruning_NoLiveRowsButAggregates_IsPruned()
    {
        var (pruned, note) = AccountExplorerVerdict.EvaluatePruning(0, 40, 3, null, Now);

        pruned.Should().BeTrue();
        note.Should().Contain("40 game(s) across 3 patch(es)");
    }

    [Fact]
    public void EvaluatePruning_AggregatesReachFurtherBack_IsPruned()
    {
        var (pruned, note) = AccountExplorerVerdict.EvaluatePruning(
            10, 40, 3, oldestRetained: Now, oldestAggregated: Now.AddDays(-30));

        pruned.Should().BeTrue();
        note.Should().Contain("2026-08-02 12:00 UTC").And.Contain("2026-09-01 12:00 UTC");
    }

    [Fact]
    public void EvaluatePruning_NoAggregates_IsNeverAProof()
    {
        var (pruned, note) = AccountExplorerVerdict.EvaluatePruning(5, 0, 0, Now, null);

        pruned.Should().BeFalse();
        note.Should().Contain("A negative here is not proof");
    }

    private static AccountExplorerMainRowReadModel MainRow(bool isMain, bool isActive)
        => new() { ChampionId = 1, IsMain = isMain, IsActive = isActive };

    private static AccountExplorerCandidateReadModel Candidate(MainCandidateStatus status)
        => new() { ChampionId = 1, Status = status };
}
