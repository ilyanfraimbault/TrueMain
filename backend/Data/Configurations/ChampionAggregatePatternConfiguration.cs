using Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

public sealed class ChampionAggregatePatternConfiguration : IEntityTypeConfiguration<ChampionAggregatePattern>
{
    public void Configure(EntityTypeBuilder<ChampionAggregatePattern> entity)
    {
        entity.ToTable("champion_aggregate_patterns");

        // The natural key of a pattern is (scope, build, runes, skill, spells,
        // starters). UNIQUE on this tuple gives us idempotent INSERT ...
        // ON CONFLICT (...) DO UPDATE for the get-or-create write path.
        entity.HasIndex(e => new
        {
            e.ScopeId,
            e.BuildId,
            e.RunePageId,
            e.SkillOrderId,
            e.SpellPairId,
            e.StarterItemsId
        }).IsUnique();

        // Per-pivot indexes for the read-side correlation queries
        // ("for build X, what runes / skills / spells / starters"). ScopeId leads each one because every
        // correlation query is scope-bound. (ScopeId, BuildId) has no
        // dedicated index: it is the leading prefix of the UNIQUE one above.
        entity.HasIndex(e => new { e.ScopeId, e.RunePageId });
        entity.HasIndex(e => new { e.ScopeId, e.SkillOrderId });
        entity.HasIndex(e => new { e.ScopeId, e.SpellPairId });
        entity.HasIndex(e => new { e.ScopeId, e.StarterItemsId });

        // Scope cascade: deleting a scope drops its patterns, so an aggregate
        // is replaced by scope.
        entity.HasOne(e => e.Scope)
            .WithMany()
            .HasForeignKey(e => e.ScopeId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        // Dim references are restrict: a dim row cannot be deleted while
        // any pattern still points at it. In steady state dims are
        // append-only, so this should never fire — it's a guard against
        // accidental cleanup that would orphan patterns.
        entity.HasOne(e => e.Build)
            .WithMany()
            .HasForeignKey(e => e.BuildId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(e => e.RunePage)
            .WithMany()
            .HasForeignKey(e => e.RunePageId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(e => e.SkillOrder)
            .WithMany()
            .HasForeignKey(e => e.SkillOrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(e => e.SpellPair)
            .WithMany()
            .HasForeignKey(e => e.SpellPairId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(e => e.StarterItems)
            .WithMany()
            .HasForeignKey(e => e.StarterItemsId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
