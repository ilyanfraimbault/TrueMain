using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class MainChampionStatConfiguration : IEntityTypeConfiguration<MainChampionStat>
{
    public void Configure(EntityTypeBuilder<MainChampionStat> entity)
    {
        entity.ToTable("main_champion_stats");

        entity.Property(e => e.Id)
            .ValueGeneratedOnAdd();

        entity.Property(e => e.PlatformId)
            .HasMaxLength(8);

        entity.Property(e => e.Puuid)
            .HasMaxLength(128);

        // Defaults to true so every row written by a producer that predates the activity check is active until
        // MainActivityProcess proves otherwise.
        entity.Property(e => e.IsActive)
            .HasDefaultValue(true);

        // Defaults to false so every row written before the flag existed starts out trusted; the first analysis
        // cycle that recomputes an account to zero participants flips it.
        entity.Property(e => e.IsSampleRetired)
            .HasDefaultValue(false);

        entity.Property(e => e.IsExtendedSample)
            .HasDefaultValue(false);

        entity.Property(e => e.PrimaryPosition).IsLane(32);

        entity.Property(e => e.PositionBreakdown)
            .HasColumnType("jsonb");

        entity.HasIndex(e => new { e.PlatformId, e.Puuid, e.ChampionId })
            .IsUnique();

        // (PlatformId, Puuid) single index dropped: it is a leading prefix of
        // the (PlatformId, Puuid, ChampionId) unique above, which Postgres already
        // uses for (PlatformId) and (PlatformId, Puuid) lookups.

        // Covering index for main-account rosters filtered on (PlatformId, IsMain, IsActive) that project only
        // Puuid, served as an index-only scan; the planner uses it for several reads.
        entity.HasIndex(e => new { e.PlatformId, e.IsMain, e.IsActive })
            .IncludeProperties(e => e.Puuid);

        // Partial index for ActiveMainCoverageQuery.CountByPlatformAndChampionAsync
        // (WHERE IsMain AND IsActive GROUP BY PlatformId, ChampionId), the coverage signal
        // recomputed every scoring/main-analysis cycle. The (PlatformId, ...) index above
        // cannot serve it because it is not filtered to active mains, so this gives an
        // index-only scan over just those rows. Both grouping columns are in the key because coverage is
        // region-scoped. Inactive mains are outside the filter,
        // which is what keeps them from counting towards Coverage:TargetMainsPerChampion.
        entity.HasIndex(e => new { e.PlatformId, e.ChampionId })
            .HasFilter("\"IsMain\" AND \"IsActive\"")
            .HasDatabaseName("IX_main_champion_stats_is_main_champion");
    }
}
