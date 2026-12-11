using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Data.Configurations;

/// <summary>
/// The column shapes the aggregate tables repeat: a patch, a lane and an elo bracket. The
/// lengths are not uniform across tables — a few older tables carry 32 where the rest carry
/// 16 — and each call site keeps the length its column already has, because changing one is a
/// schema migration, not a refactor.
/// </summary>
internal static class ColumnShapeExtensions
{
    public static PropertyBuilder<TProperty> IsPatch<TProperty>(this PropertyBuilder<TProperty> property, int maxLength = 16)
        => property.HasMaxLength(maxLength);

    public static PropertyBuilder<TProperty> IsLane<TProperty>(this PropertyBuilder<TProperty> property, int maxLength = 16)
        => property.HasMaxLength(maxLength);

    public static PropertyBuilder<TProperty> IsEloBracket<TProperty>(this PropertyBuilder<TProperty> property)
        => property.HasMaxLength(20);

    /// <summary>
    /// The bracket stored in the snake_case <c>elo_bracket</c> column — the schema's one
    /// naming exception, kept on the tables that already have it and never copied to a new
    /// one (<c>decisions/backend-conventions.md</c>).
    /// </summary>
    /// <summary>
    /// The item-context grain shared by its stats, totals, verdicts and next-item terms: the
    /// lane, the patch and the item slot, plus the axis and its bucket where the table has them.
    /// The enum columns are stored as text (<c>decisions/backend-conventions.md</c>).
    /// </summary>
    public static void HasItemContextGrain<TEntity>(this EntityTypeBuilder<TEntity> entity, bool withAxis = true)
        where TEntity : class
    {
        entity.Property<string>("Position").IsLane();
        entity.Property<string>("Patch").IsPatch();
        entity.Property("Slot").HasConversion<string>().HasMaxLength(16);
        if (withAxis)
        {
            entity.Property("Axis").HasConversion<string>().HasMaxLength(32);
            entity.Property("Bucket").HasConversion<string>().HasMaxLength(8);
        }
    }

    public static PropertyBuilder<TProperty> IsLegacyEloBracket<TProperty>(this PropertyBuilder<TProperty> property)
        => property.IsEloBracket().HasColumnName("elo_bracket");
}
