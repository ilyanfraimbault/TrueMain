using Data;
using Data.Entities;
using TrueMain.TestKit.EntityBuilders;

namespace TrueMain.IntegrationTests;

/// <summary>
/// Shared seeding for harvest tests: adds a match plus one participant row, so the two
/// harvest suites don't drift apart if the schema evolves. Pass a non-null
/// <c>riotAccountId</c> to simulate a tracked (non-orphan) participant.
/// </summary>
internal static class MatchParticipantSeed
{
    // Process-wide counter, never reset between tests: it only guarantees distinct
    // ParticipantIds within a match (the unique constraint), which holds as long as the
    // value keeps increasing. Integration tests share one serial [Collection], so there is
    // no parallel race. Callers must NOT assert on the absolute ParticipantId — pin an
    // explicit value via the parameter if a test needs a specific one.
    private static int _nextParticipantId;

    public static void AddMatchWithParticipant(
        TrueMainDbContext db,
        string matchId,
        string platformId,
        int queueId,
        DateTime gameStartTimeUtc,
        string puuid,
        int championId,
        bool win,
        Guid? riotAccountId = null,
        int? participantId = null,
        int gameDurationSeconds = 1800,
        string teamPosition = "BOTTOM",
        string gameVersion = "16.6.1")
    {
        // Default to a process-unique id so two participants seeded into the same match never
        // collide on the (MatchId, ParticipantId) unique index, even if a caller forgets to
        // pass distinct ids. Callers can still pin an explicit value when they assert on it.
        var resolvedParticipantId = participantId ?? Interlocked.Increment(ref _nextParticipantId);

        db.Matches.Add(new Match
        {
            Id = matchId,
            PlatformId = platformId,
            QueueId = queueId,
            MapId = queueId == 450 ? 12 : 11,
            GameMode = queueId == 450 ? "ARAM" : "CLASSIC",
            GameType = "MATCHED_GAME",
            GameStartTimeUtc = gameStartTimeUtc,
            GameDurationSeconds = gameDurationSeconds,
            GameVersion = gameVersion,
            CreatedAtUtc = gameStartTimeUtc,
            TimelineIngested = true
        });

        db.MatchParticipants.Add(new MatchParticipantBuilder()
            .WithMatchId(matchId)
            .WithParticipantId(resolvedParticipantId)
            .WithPuuid(puuid)
            .WithRiotAccountId(riotAccountId)
            .WithChampionId(championId)
            .WithPosition(teamPosition)
            .WithRole("CARRY")
            .WithWin(win)
            .WithRoleBoundItem(null)
            .WithStatPerks(0, 0, 0)
            .Build());
    }
}
