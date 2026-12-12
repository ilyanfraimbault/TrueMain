using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionAggregateScopeConfiguration : IEntityTypeConfiguration<ChampionAggregateScope>
{
    public void Configure(EntityTypeBuilder<ChampionAggregateScope> entity)
    {
        entity.ToTable("champion_aggregate_scopes");

        entity.Property(e => e.GameVersion).HasMaxLength(32);
        entity.Property(e => e.PlatformId).HasMaxLength(8);
        entity.Property(e => e.Position).IsLane();
        entity.Property(e => e.EloBracket).IsLegacyEloBracket();
        // Defaults to true: every scope that existed before this column did was
        // produced by a mains-only pipeline, so backfilling it as `true` restates
        // history rather than inventing it.
        entity.Property(e => e.IsMain).HasDefaultValue(true);
        entity.Property(e => e.Kills).HasDefaultValue(0);
        entity.Property(e => e.Deaths).HasDefaultValue(0);
        entity.Property(e => e.Assists).HasDefaultValue(0);

        entity.HasIndex(e => new
        {
            e.RiotAccountId,
            e.ChampionId,
            e.GameVersion,
            e.PlatformId,
            e.QueueId,
            e.Position,
            e.EloBracket
        }).IsUnique();

        entity.HasIndex(e => new { e.RiotAccountId, e.ChampionId, e.GameVersion, e.PlatformId, e.Position });

        // Reader path: builds are filtered by (champion, patch, platform, queue,
        // position, bracket) and then, by default, narrowed to mains — so the
        // flag rides the same index and the default read stays a single seek
        // rather than a seek plus a filter over every non-main row. It also serves
        // every (champion, patch, platform, queue) lookup, which therefore has no
        // index of its own (#1244).
        entity.HasIndex(e => new
        {
            e.ChampionId,
            e.GameVersion,
            e.PlatformId,
            e.QueueId,
            e.Position,
            e.EloBracket,
            e.IsMain
        });

        entity.HasOne(e => e.RiotAccount)
            .WithMany()
            .HasForeignKey(e => e.RiotAccountId)
            .IsRequired();
    }
}
