using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class MatchParticipantConfiguration : IEntityTypeConfiguration<MatchParticipant>
{
    public void Configure(EntityTypeBuilder<MatchParticipant> entity)
    {
        entity.ToTable("match_participants");

        entity.Property(e => e.Id)
            .ValueGeneratedOnAdd();

        entity.Property(e => e.MatchId)
            .HasMaxLength(32);

        entity.Property(e => e.Puuid)
            .HasMaxLength(128);

        entity.Property(e => e.SummonerName)
            .HasMaxLength(32);

        entity.Property(e => e.TeamPosition).IsLane(32);

        entity.Property(e => e.EloBracket)
            .IsLegacyEloBracket()
            .HasDefaultValue(string.Empty);

        entity.Property(e => e.IndividualPosition)
            .HasMaxLength(32);

        entity.Property(e => e.Lane)
            .HasMaxLength(32);

        entity.Property(e => e.Role)
            .HasMaxLength(32);

        entity.Property(e => e.TotalDamageDealtToChampions)
            .HasDefaultValue(0);

        entity.Property(e => e.PhysicalDamageDealtToChampions)
            .IsRequired(false);

        entity.Property(e => e.MagicDamageDealtToChampions)
            .IsRequired(false);

        entity.Property(e => e.TrueDamageDealtToChampions)
            .IsRequired(false);

        entity.Property(e => e.TotalHeal)
            .IsRequired(false);

        entity.Property(e => e.TotalHealsOnTeammates)
            .IsRequired(false);

        entity.Property(e => e.TotalDamageShieldedOnTeammates)
            .IsRequired(false);

        entity.Property(e => e.TimeCCingOthers)
            .IsRequired(false);

        entity.Property(e => e.TotalTimeCCDealt)
            .IsRequired(false);

        entity.Property(e => e.TotalDamageTaken)
            .IsRequired(false);

        entity.Property(e => e.DamageSelfMitigated)
            .IsRequired(false);

        entity.Property(e => e.VisionScore)
            .HasDefaultValue(0);

        // The two event payloads are the bulk of the table's TOAST: LZ4 compresses them smaller than PGLZ and
        // decompresses faster. SET COMPRESSION only affects values written after it; existing rows are rewritten
        // by a table repack, not by the migration.
        entity.Property(e => e.ItemEvents)
            .HasColumnType("jsonb")
            .UseCompressionMethod("lz4");

        entity.Property(e => e.SkillEvents)
            .HasColumnType("jsonb")
            .UseCompressionMethod("lz4");

        entity.HasIndex(e => new { e.Puuid, e.MatchId })
            .HasDatabaseName("IX_match_participants_puuid_match");

        // The natural key, and the index that answers "who played what in this match" without touching the
        // table: every live read of a draft probes participants by MatchId and needs only these narrow columns,
        // so carrying them makes those probes index-only scans.
        //
        // `Puuid` and `Win` are the costly pair to carry and the reason it works: without them the probe still
        // falls back to the heap for every row.
        entity.HasIndex(e => new { e.MatchId, e.ParticipantId })
            .IsUnique()
            .IncludeProperties(e => new
            {
                e.TeamId,
                e.TeamPosition,
                e.ChampionId,
                e.Win,
                e.Puuid,
            });

        entity.HasIndex(e => e.RiotAccountId);

        // The champion-page reads all filter the tracked-account rows by champion + lane. A partial index on
        // those columns (only the tracked rows) turns them into an index seek instead of a table scan. EloBracket
        // trails so the same index serves the (champion, lane) prefix reads and the rank-filtered ones.
        // Both indexes below share the same columns, so each needs an explicit model name: two unnamed HasIndex
        // calls on the same property set would collapse into one model index.
        entity.HasIndex(
                e => new { e.ChampionId, e.TeamPosition, e.EloBracket },
                "IX_match_participants_champion_position_tracked")
            .HasFilter("\"RiotAccountId\" IS NOT NULL");

        // The composition-build recommender searches the full participant pool, harvested rows included
        // (itemization/rune data is valid whoever played), so this index carries no filter. Same column order as
        // above. Must be pre-created out-of-band (CREATE INDEX CONCURRENTLY); the migration is IF NOT EXISTS so
        // startup stays a fast no-op.
        entity.HasIndex(
                e => new { e.ChampionId, e.TeamPosition, e.EloBracket },
                "IX_match_participants_champion_position_full")
            // Covering for the same reason as the unique index above: the selection reads a champion's rows by
            // (champion, lane) and needs only these columns.
            .IncludeProperties(e => new
            {
                e.MatchId,
                e.ParticipantId,
                e.TeamId,
                e.Win,
                e.Puuid,
            });

        // The role-bound backfill's work queue: bot-lane rows ingested before the column existed. Partial, so
        // the steady-state scan is an empty index read.
        entity.HasIndex(e => e.Id, "IX_match_participants_role_bound_pending")
            .HasFilter("\"RoleBoundItemId\" IS NULL AND \"TeamPosition\" = 'BOTTOM'");

        // The Lane Position Fix's candidate scan: the (match, team) pairs that still carry an unresolved lane, in
        // key order. No other index leads on TeamPosition. Partial, so it holds only the unresolved rows.
        entity.HasIndex(e => new { e.MatchId, e.TeamId }, "IX_match_participants_team_position_pending")
            .HasFilter("\"TeamPosition\" = ''");

        // The elo bracket enrichment's work queue and the Aggregation panel's backlog count: tracked rows still
        // waiting for their stamp. Partial, keyed on Id, the enrichment's keyset cursor. Pre-built out of band
        // on preprod/prod (docs/production-migrations.md).
        entity.HasIndex(e => e.Id, "IX_match_participants_elo_bracket_pending")
            .HasFilter("\"RiotAccountId\" IS NOT NULL AND elo_bracket = ''");

        entity.HasOne(e => e.RiotAccount)
            .WithMany()
            .HasForeignKey(e => e.RiotAccountId);
    }
}
