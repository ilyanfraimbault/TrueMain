using Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Data;

public class TrueMainDbContext : DbContext
{
    public TrueMainDbContext(DbContextOptions<TrueMainDbContext> options) : base(options)
    {
    }

    public DbSet<RiotAccount> RiotAccounts => Set<RiotAccount>();
    public DbSet<Persona> Personas => Set<Persona>();
    public DbSet<PersonaLink> PersonaLinks => Set<PersonaLink>();
    public DbSet<PersonaAccount> PersonaAccounts => Set<PersonaAccount>();
    public DbSet<PersonaAccountConflict> PersonaAccountConflicts => Set<PersonaAccountConflict>();
    public DbSet<PersonaAccountExclusion> PersonaAccountExclusions => Set<PersonaAccountExclusion>();
    public DbSet<PersonaLinkExclusion> PersonaLinkExclusions => Set<PersonaLinkExclusion>();
    public DbSet<PersonaDistinctPair> PersonaDistinctPairs => Set<PersonaDistinctPair>();
    public DbSet<MatchParticipant> MatchParticipants => Set<MatchParticipant>();
    public DbSet<MatchParticipantTimelineSnapshot> MatchParticipantTimelineSnapshots => Set<MatchParticipantTimelineSnapshot>();
    public DbSet<MatchBan> MatchBans => Set<MatchBan>();
    public DbSet<TruncatedMatchSeat> TruncatedMatchSeats => Set<TruncatedMatchSeat>();
    public DbSet<ParticipantPerkSelection> ParticipantPerkSelections => Set<ParticipantPerkSelection>();
    public DbSet<PerkSelectionCatalog> PerkSelectionCatalogs => Set<PerkSelectionCatalog>();
    public DbSet<MainCandidate> MainCandidates => Set<MainCandidate>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<MainChampionStat> MainChampionStats => Set<MainChampionStat>();

    // The per-patch panel tables from here to the benchmarks are listed, with the family retention
    // deletes them in, in Data.Aggregation.PatchPanelTables.

    // Pre-aggregated read model for the champion page's global matchups leaderboard, with the lane
    // counters and gold/XP gaps in the same rows. The champion side is a main of that champion
    // (Data.Aggregation.ChampionCohort). Populated by ChampionMatchupLeadAggregationProcess in one pass.
    public DbSet<ChampionMatchupStat> ChampionMatchupStats => Set<ChampionMatchupStat>();

    // Pre-aggregated same-team co-occurrence for the champion synergies panel plus the marginal win rates
    // its expected-win-rate model is measured against, populated in one fold so they always describe the
    // same cohort of matches.
    public DbSet<ChampionSynergyStat> ChampionSynergyStats => Set<ChampionSynergyStat>();
    public DbSet<ChampionSynergyBaselineStat> ChampionSynergyBaselineStats => Set<ChampionSynergyBaselineStat>();

    // The opposing-pair twin of the two above, populated in the same pass by ChampionPairAggregationProcess.
    public DbSet<ChampionOpponentStat> ChampionOpponentStats => Set<ChampionOpponentStat>();
    public DbSet<ChampionOpponentBaselineStat> ChampionOpponentBaselineStats => Set<ChampionOpponentBaselineStat>();

    // Win rate by game length for the champion page's scaling panel, populated by
    // ChampionScalingAggregationProcess over the same cohort as the matchup rows.
    public DbSet<ChampionScalingStat> ChampionScalingStats => Set<ChampionScalingStat>();

    // Champion ban counts and the match totals they are divided by, populated in one fold so a ban rate
    // is always numerator and denominator over the same cohort of matches.
    public DbSet<ChampionBanStat> ChampionBanStats => Set<ChampionBanStat>();
    public DbSet<BanScopeTotal> BanScopeTotals => Set<BanScopeTotal>();

    // The light per-patch record: champion_aggregate_scopes summed per (queue, patch, champion, position,
    // bracket, population), folded in the transaction that replaces the scopes. Retention never deletes it.
    public DbSet<ChampionPatchStat> ChampionPatchStats => Set<ChampionPatchStat>();
    public DbSet<ChampionBuildPurgedPatch> ChampionBuildPurgedPatches => Set<ChampionBuildPurgedPatch>();

    // Measured champion profiles: per (champion, position, patch) sums of what the champion did in its
    // games, plus its ranged flag. Populated incrementally by ChampionProfileAggregationProcess over the
    // full participant pool; read by the situational item fold to qualify a draft.
    public DbSet<ChampionProfileStat> ChampionProfileStats => Set<ChampionProfileStat>();

    // Stored participants per (platform, patch, queue, position, champion): the operator champion stats'
    // "Games", recomputed by ChampionGameCountRefreshProcess so that read never scans match_participants.
    public DbSet<ChampionGameCount> ChampionGameCounts => Set<ChampionGameCount>();

    // Damage profile per build archetype, so a champion that goes both ways (AD/AP Kai'Sa) can be told
    // from a 50/50 one. Folded in the profile's pass.
    public DbSet<ChampionDamageProfileStat> ChampionDamageProfileStats => Set<ChampionDamageProfileStat>();

    // Situational item context: how often a champion builds each item in games at one end of a draft
    // axis (stats), how many games each bucket held (totals), and the precomputed verdict the page reads.
    // Stats and totals are folded additively per match; the verdicts are rebuilt from them at the end of
    // the same run, so the read carries no statistics.
    public DbSet<ChampionItemContextStat> ChampionItemContextStats => Set<ChampionItemContextStat>();
    public DbSet<ChampionItemContextTotal> ChampionItemContextTotals => Set<ChampionItemContextTotal>();
    public DbSet<ChampionItemContextVerdict> ChampionItemContextVerdicts => Set<ChampionItemContextVerdict>();

    // The next-item model: terms derived from the two counters above, read by the desktop app's in-game
    // panel through POST champions/{id}/next-item.
    public DbSet<ChampionNextItemTerm> ChampionNextItemTerms => Set<ChampionNextItemTerm>();

    // The order the mains buy each item's components in, served on each next-item candidate as its
    // build path.
    public DbSet<ChampionItemComponentOrder> ChampionItemComponentOrders => Set<ChampionItemComponentOrder>();

    // The desktop overlay's pace benchmark: per-minute CS and gold-earned histograms per (patch, tier,
    // position), folded from each timeline in memory at ingestion, never a per-minute participant grid.
    public DbSet<PaceBenchmarkStat> PaceBenchmarkStats => Set<PaceBenchmarkStat>();

    // The desktop dashboard's form benchmark: end-of-game KDA, kill participation, CS/min, deaths and
    // vision/min histograms per (patch, tier, position), folded with the pace benchmark.
    public DbSet<FormBenchmarkStat> FormBenchmarkStats => Set<FormBenchmarkStat>();

    // The low-tier pace sampler's ledger: matches it folded without storing them.
    public DbSet<PaceSampledMatch> PaceSampledMatches => Set<PaceSampledMatch>();

    public DbSet<ChampionAggregateScope> ChampionAggregateScopes => Set<ChampionAggregateScope>();

    // Junction-table aggregate + globally-deduplicated dimension tables: the pattern
    // aggregation writes pattern + dim rows exclusively, and the Api's build query
    // services join them for their own reads.
    public DbSet<ChampionAggregatePattern> ChampionAggregatePatterns => Set<ChampionAggregatePattern>();
    public DbSet<ChampionDimBuild> ChampionDimBuilds => Set<ChampionDimBuild>();
    public DbSet<ChampionDimRunePage> ChampionDimRunePages => Set<ChampionDimRunePage>();
    public DbSet<ChampionDimSkillOrder> ChampionDimSkillOrders => Set<ChampionDimSkillOrder>();
    public DbSet<ChampionDimSpellPair> ChampionDimSpellPairs => Set<ChampionDimSpellPair>();
    public DbSet<ChampionDimStarterItems> ChampionDimStarterItems => Set<ChampionDimStarterItems>();

    public DbSet<RankSnapshot> RankSnapshots => Set<RankSnapshot>();

    public DbSet<DiscoveryCursor> DiscoveryCursors => Set<DiscoveryCursor>();

    public DbSet<LadderSyncCursor> LadderSyncCursors => Set<LadderSyncCursor>();

    public DbSet<ApexCutoffSnapshot> ApexCutoffSnapshots => Set<ApexCutoffSnapshot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TrueMainDbContext).Assembly);

        // After the configurations, because it walks the mapped tables they declare.
        DataQuality.ChampionStatInvariants.Apply(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // One explicit scale rule for the EF-mapped stat doubles. Npgsql maps double to `double precision`
        // and ignores the facet, so this carries no schema delta; it does not reach doubles inside jsonb.
        //
        // No matching Properties<DateTime>().HavePrecision(6): `timestamp with time zone` already stores
        // microseconds, yet EF would scaffold an ALTER COLUMN TYPE for every timestamp column, a schema-wide
        // rewrite risk for no runtime change.
        configurationBuilder.Properties<double>().HavePrecision(18, 6);
    }
}
