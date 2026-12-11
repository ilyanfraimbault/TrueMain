using Core.Lol.Patches;
using Data;
using Data.Aggregation;
using Data.BuildFacts;
using Microsoft.EntityFrameworkCore;

namespace Ingestor.Processes.Components.ProfileAggregation;

/// <summary>A match of a profile batch, as the fold reads it.</summary>
internal sealed record ProfileMatch(string GameVersion, int GameDurationSeconds, bool EndedInEarlySurrender);

/// <summary>
/// A participant of a profile batch: slim on purpose, never the ItemEvents/SkillEvents jsonb.
/// The final inventory is what the archetypes read; the context fields are the #1448 columns,
/// nullable so an unmeasured row can be told from a zero.
/// </summary>
internal sealed record ProfileParticipant(
    string MatchId,
    int ParticipantId,
    int ChampionId,
    int TeamId,
    string TeamPosition,
    bool Win,
    int Item0, int Item1, int Item2, int Item3, int Item4, int Item5, int? RoleBoundItemId,
    int? PhysicalDamage,
    int? MagicDamage,
    int? TrueDamage,
    int? TotalHeal,
    int? HealsOnTeammates,
    int? DamageShielded,
    int? TimeCCingOthers,
    int? TotalTimeCCDealt,
    int? DamageTaken,
    int? DamageSelfMitigated)
{
    /// <summary>
    /// Whether every #1448 field is present. Riot sends them together, so a row is
    /// measured or it is not; a partial row is treated as unmeasured rather than
    /// folding some sums and not others under one Games count.
    /// </summary>
    public bool HasContext =>
        PhysicalDamage.HasValue && MagicDamage.HasValue && TrueDamage.HasValue
        && TotalHeal.HasValue && HealsOnTeammates.HasValue && DamageShielded.HasValue
        && TimeCCingOthers.HasValue && TotalTimeCCDealt.HasValue
        && DamageTaken.HasValue && DamageSelfMitigated.HasValue;
}

/// <summary>One participant's timeline snapshot at a lane minute.</summary>
internal readonly record struct ProfileReading(int TotalGold, int Xp, int Kills);

/// <summary>
/// What one batch of <c>ChampionProfileAggregationProcess</c> reads: its matches, their
/// participants, and the 10/15-minute snapshots of the matches that carry the #1448 fields.
/// </summary>
internal sealed record ChampionProfileBatch(
    IReadOnlyDictionary<string, ProfileMatch> Matches,
    IReadOnlyDictionary<string, List<ProfileParticipant>> ParticipantsByMatch,
    IReadOnlyList<string> MeasuredMatchIds,
    IReadOnlyDictionary<(string MatchId, int ParticipantId, int Minute), ProfileReading> Readings)
{
    /// <summary>The early lane minute: gold, XP and kills.</summary>
    public const int EarlyMinute = 10;

    /// <summary>The lane minute: gold and XP.</summary>
    public const int LaneMinute = 15;

    /// <summary>Loads the batch of <paramref name="matchIds"/>.</summary>
    public static async Task<ChampionProfileBatch> LoadAsync(TrueMainDbContext db, List<string> matchIds, CancellationToken ct)
    {
        var matches = await db.Matches
            .AsNoTracking()
            .Where(m => matchIds.Contains(m.Id))
            .Select(m => new { m.Id, m.GameVersion, m.GameDurationSeconds, m.EndedInEarlySurrender })
            .ToDictionaryAsync(
                m => m.Id,
                m => new ProfileMatch(m.GameVersion, m.GameDurationSeconds, m.EndedInEarlySurrender),
                ct);

        var participants = await db.MatchParticipants
            .AsNoTracking()
            .Where(p => matchIds.Contains(p.MatchId))
            .Select(p => new ProfileParticipant(
                p.MatchId,
                p.ParticipantId,
                p.ChampionId,
                p.TeamId,
                p.TeamPosition,
                p.Win,
                p.Item0, p.Item1, p.Item2, p.Item3, p.Item4, p.Item5, p.RoleBoundItemId,
                p.PhysicalDamageDealtToChampions,
                p.MagicDamageDealtToChampions,
                p.TrueDamageDealtToChampions,
                p.TotalHeal,
                p.TotalHealsOnTeammates,
                p.TotalDamageShieldedOnTeammates,
                p.TimeCCingOthers,
                p.TotalTimeCCDealt,
                p.TotalDamageTaken,
                p.DamageSelfMitigated))
            .ToListAsync(ct);

        var participantsByMatch = participants
            .GroupBy(p => p.MatchId)
            .ToDictionary(g => g.Key, g => g.ToList());

        // Only the matches with at least one measured participant need their snapshots:
        // the pre-#1448 backlog folds to nothing and must not pay for a snapshot load.
        var measuredMatchIds = participantsByMatch
            .Where(kv => kv.Value.Any(p => p.HasContext))
            .Select(kv => kv.Key)
            .ToList();

        var readings = measuredMatchIds.Count == 0
            ? new Dictionary<(string MatchId, int ParticipantId, int Minute), ProfileReading>()
            : await db.MatchParticipantTimelineSnapshots
                .AsNoTracking()
                .Where(s => measuredMatchIds.Contains(s.MatchId)
                    && (s.IntervalMinute == EarlyMinute || s.IntervalMinute == LaneMinute))
                .Select(s => new { s.MatchId, s.ParticipantId, s.IntervalMinute, s.TotalGold, s.Xp, s.Kills })
                .ToDictionaryAsync(
                    s => (s.MatchId, s.ParticipantId, s.IntervalMinute),
                    s => new ProfileReading(s.TotalGold, s.Xp, s.Kills),
                    ct);

        return new ChampionProfileBatch(matches, participantsByMatch, measuredMatchIds, readings);
    }

    /// <summary>
    /// The measured matches that fold: a known patch, not a remake — each with its normalised
    /// patch and its participants.
    /// </summary>
    public IEnumerable<(string MatchId, ProfileMatch Match, string Patch, List<ProfileParticipant> Seats)> FoldableMatches()
    {
        foreach (var matchId in MeasuredMatchIds)
        {
            var match = Matches[matchId];
            var patch = PatchVersion.Normalize(match.GameVersion);
            if (!string.IsNullOrEmpty(patch) && !ChampionCohort.IsRemake(match.GameDurationSeconds, match.EndedInEarlySurrender))
            {
                yield return (matchId, match, patch, ParticipantsByMatch[matchId]);
            }
        }
    }
}

/// <summary>
/// Accumulates one batch into the profile sums and the per-archetype damage sums (#1905).
/// Nothing is divided here: shares, means and per-minute rates are read-time arithmetic.
/// </summary>
internal sealed class ChampionProfileFold
{
    public Dictionary<ProfileKey, ProfileAccumulator> Profiles { get; } = [];

    public Dictionary<DamageProfileKey, DamageProfileAccumulator> DamageProfiles { get; } = [];

    /// <summary>The participants folded.</summary>
    public int Participants { get; private set; }

    /// <summary>
    /// Folds every measured seat on a canonical position of one match. <paramref name="ranged"/>
    /// is the patch's ranged flag per champion, null when Data Dragon was unavailable.
    /// </summary>
    public void AddMatch(
        string matchId,
        ProfileMatch match,
        string patch,
        List<ProfileParticipant> seats,
        IReadOnlyDictionary<(string MatchId, int ParticipantId, int Minute), ProfileReading> readings,
        IReadOnlyDictionary<int, ItemMetadata> itemMetadata,
        IReadOnlyDictionary<int, bool>? ranged)
    {
        foreach (var self in seats)
        {
            if (!self.HasContext || !ChampionCohort.IsCanonicalPosition(self.TeamPosition))
            {
                continue;
            }

            var acc = Profile(new ProfileKey(self.ChampionId, self.TeamPosition, patch));
            Participants++;
            AddContext(acc, self, match.GameDurationSeconds);
            AddTeamDamageTaken(acc, self, seats);

            var opponent = seats.FirstOrDefault(other =>
                other.TeamPosition == self.TeamPosition && other.TeamId != self.TeamId);
            if (opponent is not null)
            {
                AddLane(acc, readings, matchId, self, opponent);
            }

            var inventory = FinalInventory.Of(
                self.Item0, self.Item1, self.Item2, self.Item3, self.Item4, self.Item5, self.RoleBoundItemId);
            AddArchetypes(acc, ItemArchetypes.ClassifyInventory(inventory, itemMetadata));
            AddDamageProfile(
                new DamageProfileKey(self.ChampionId, self.TeamPosition, patch, ItemArchetypes.Dominant(inventory, itemMetadata)),
                self);

            if (ranged is not null && ranged.TryGetValue(self.ChampionId, out var isRanged))
            {
                acc.IsRanged = isRanged;
            }
        }
    }

    private ProfileAccumulator Profile(ProfileKey key)
    {
        if (!Profiles.TryGetValue(key, out var acc))
        {
            acc = new ProfileAccumulator();
            Profiles[key] = acc;
        }

        return acc;
    }

    private static void AddContext(ProfileAccumulator acc, ProfileParticipant self, int gameDurationSeconds)
    {
        acc.Games++;
        if (self.Win)
        {
            acc.Wins++;
        }

        acc.GameDurationSecondsSum += gameDurationSeconds;
        acc.PhysicalDamageSum += self.PhysicalDamage!.Value;
        acc.MagicDamageSum += self.MagicDamage!.Value;
        acc.TrueDamageSum += self.TrueDamage!.Value;
        acc.TotalHealSum += self.TotalHeal!.Value;
        acc.HealsOnTeammatesSum += self.HealsOnTeammates!.Value;
        acc.DamageShieldedSum += self.DamageShielded!.Value;
        acc.TimeCCingOthersSum += self.TimeCCingOthers!.Value;
        acc.TotalTimeCCDealtSum += self.TotalTimeCCDealt!.Value;
        acc.DamageTakenSum += self.DamageTaken!.Value;
        acc.DamageSelfMitigatedSum += self.DamageSelfMitigated!.Value;
    }

    /// <summary>
    /// The frontline share needs every teammate's damage taken. All ten rows of a match are
    /// ingested together, so this only fails on a mixed match, but the gate is kept explicit
    /// rather than assumed.
    /// </summary>
    private static void AddTeamDamageTaken(ProfileAccumulator acc, ProfileParticipant self, List<ProfileParticipant> seats)
    {
        var teammates = seats.Where(p => p.TeamId == self.TeamId).ToList();
        if (teammates.All(p => p.DamageTaken.HasValue))
        {
            acc.TeamDamageTakenGames++;
            acc.TeamDamageTakenSum += teammates.Sum(p => (long)p.DamageTaken!.Value);
        }
    }

    private static void AddLane(
        ProfileAccumulator acc,
        IReadOnlyDictionary<(string MatchId, int ParticipantId, int Minute), ProfileReading> readings,
        string matchId,
        ProfileParticipant self,
        ProfileParticipant opponent)
    {
        if (readings.TryGetValue((matchId, self.ParticipantId, ChampionProfileBatch.EarlyMinute), out var self10)
            && readings.TryGetValue((matchId, opponent.ParticipantId, ChampionProfileBatch.EarlyMinute), out var opp10))
        {
            acc.LaneGamesAt10++;
            acc.GoldLeadAt10Sum += self10.TotalGold - opp10.TotalGold;
            acc.XpLeadAt10Sum += self10.Xp - opp10.Xp;
            acc.KillsBy10Sum += self10.Kills;
        }

        if (readings.TryGetValue((matchId, self.ParticipantId, ChampionProfileBatch.LaneMinute), out var self15)
            && readings.TryGetValue((matchId, opponent.ParticipantId, ChampionProfileBatch.LaneMinute), out var opp15))
        {
            acc.LaneGamesAt15++;
            acc.GoldLeadAt15Sum += self15.TotalGold - opp15.TotalGold;
            acc.XpLeadAt15Sum += self15.Xp - opp15.Xp;
        }
    }

    private static void AddArchetypes(ProfileAccumulator acc, ItemArchetype archetypes)
    {
        acc.ItemGames++;
        acc.CritGames += archetypes.HasFlag(ItemArchetype.Crit) ? 1 : 0;
        acc.ArmorPenetrationGames += archetypes.HasFlag(ItemArchetype.ArmorPenetration) ? 1 : 0;
        acc.OnHitGames += archetypes.HasFlag(ItemArchetype.OnHit) ? 1 : 0;
        acc.AbilityPowerGames += archetypes.HasFlag(ItemArchetype.AbilityPower) ? 1 : 0;
        acc.TankGames += archetypes.HasFlag(ItemArchetype.Tank) ? 1 : 0;
    }

    /// <summary>The same damage, filed under the one archetype the build leaned on (#1905).</summary>
    private void AddDamageProfile(DamageProfileKey key, ProfileParticipant self)
    {
        if (!DamageProfiles.TryGetValue(key, out var damage))
        {
            damage = new DamageProfileAccumulator();
            DamageProfiles[key] = damage;
        }

        damage.Games++;
        damage.PhysicalDamageSum += self.PhysicalDamage!.Value;
        damage.MagicDamageSum += self.MagicDamage!.Value;
        damage.TrueDamageSum += self.TrueDamage!.Value;
    }
}
