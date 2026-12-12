using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class MainCandidateConfiguration : IEntityTypeConfiguration<MainCandidate>
{
    public void Configure(EntityTypeBuilder<MainCandidate> entity)
    {
        entity.ToTable("main_candidates");

        entity.Property(e => e.Id)
            .ValueGeneratedOnAdd();

        entity.Property(e => e.PlatformId)
            .HasMaxLength(8);

        entity.Property(e => e.Puuid)
            .HasMaxLength(128);

        entity.Property(e => e.Source)
            .HasDefaultValue(MainCandidateSource.Ladder);

        entity.Property(e => e.ObservedGames)
            .HasDefaultValue(0);

        entity.Property(e => e.ObservedWins)
            .HasDefaultValue(0);

        entity.Property(e => e.DiscoveredAtUtc)
            .ValueGeneratedOnAdd()
            .HasDefaultValueSql("now()");

        // Optimistic concurrency via Postgres' system xmin column (#231). The
        // candidate Status is advanced concurrently by the discovery, scoring and
        // main-analysis passes; xmin makes a tracked SaveChanges fail loudly on a
        // lost update instead of silently overwriting. System column, so no
        // physical schema change — a shadow concurrency token only.
        entity.UseXminAsConcurrencyToken();

        entity.HasIndex(e => new { e.PlatformId, e.Puuid, e.ChampionId })
            .IsUnique();

        // (PlatformId) and (ChampionId) single-column indexes dropped (#236): the
        // composite unique above is a prefix index for any PlatformId-leading scan,
        // and no query filters MainCandidate by ChampionId alone (the only
        // ChampionId predicate is the composite-covered (PlatformId, Puuid,
        // ChampionId) lookup in MainCandidateRepository).
        entity.HasIndex(e => new { e.PlatformId, e.Status, e.Score });

        // The admin candidate list's ordering (Score, DiscoveredAtUtc, Id, all
        // descending — walked backwards), unfiltered and per status, so a page is
        // read off the index instead of sorting the whole table (#2304).
        entity.HasIndex(e => new { e.Score, e.DiscoveredAtUtc, e.Id })
            .HasDatabaseName("IX_main_candidates_list_order");
        entity.HasIndex(e => new { e.Status, e.Score, e.DiscoveredAtUtc, e.Id })
            .HasDatabaseName("IX_main_candidates_status_list_order");
    }
}
