using System.ComponentModel.DataAnnotations;
using TrueMain.Configuration;

namespace TrueMain.Options;

/// <summary>
/// Tuning knobs for the composition-based match search.
/// </summary>
public sealed class CompositionSearchOptions : IApiOptions, IValidatableObject
{
    public const string SectionName = "CompositionSearch";

    static string IApiOptions.Section => SectionName;

    /// <summary>
    /// Weight granted when the candidate game has the requested role opponent, the enemy at the
    /// player's own position: the strongest signal, since the direct matchup dominates itemization.
    /// </summary>
    public int RoleOpponentWeight { get; set; } = 10;

    /// <summary>
    /// Weight per matching enemy slot other than the role opponent.
    /// </summary>
    public int EnemyWeight { get; set; } = 4;

    /// <summary>
    /// Weight per matching ally slot (the four teammates besides the player).
    /// </summary>
    public int AllyWeight { get; set; } = 2;

    /// <summary>
    /// Number of most-similar games kept for the build aggregation, applied only when the draft pins
    /// no role opponent: the pool is then the champion's recent games at the position, and past the
    /// first hundred similarity decides nothing. With the opponent pinned every game of the matchup is
    /// kept, bounded by <see cref="CandidatePoolCap"/>.
    /// </summary>
    public int TopK { get; set; } = 100;

    /// <summary>
    /// Upper bound on the candidate games scanned per request, most recent first. Bounds both the SQL
    /// join and the in-memory scoring pass (Postgres runs the scan single-threaded). A guardrail, not
    /// the selection rule: it keeps a huge matchup or an unpinned request on a popular champion from
    /// becoming an unbounded fold.
    /// </summary>
    public int CandidatePoolCap { get; set; } = 5_000;

    /// <summary>
    /// Vote weight of a winning game in the build aggregation (losses weigh
    /// 1). Weights only pick each dimension's winner — reported games and
    /// rates stay raw counts.
    /// </summary>
    public double WinWeight { get; set; } = 2d;

    /// <summary>
    /// Vote multiplier of a game played on the patch being recommended for. Crossed with
    /// <see cref="MainGameWeight"/>: builds do not survive a patch, and a dedicated pilot's game says
    /// more about the build than an incidental one.
    /// </summary>
    public double CurrentPatchWeight { get; set; } = 3d;

    /// <summary>
    /// Vote multiplier of a game played on any older retained patch. A straggler from further back
    /// weighs the same rather than being dropped, which would thin an already sparse matchup.
    /// </summary>
    public double PreviousPatchWeight { get; set; } = 2d;

    /// <summary>
    /// Vote multiplier of a game piloted by an active main of the champion.
    /// </summary>
    public double MainGameWeight { get; set; } = 4d;

    /// <summary>
    /// Vote multiplier of a game piloted by anyone else.
    /// </summary>
    public double NonMainGameWeight { get; set; } = 1d;

    /// <summary>
    /// Extra vote weight granted at full draft similarity: a game's vote is
    /// multiplied by <c>1 + boost × (score / maxScore)</c>, so a perfect
    /// reproduction of the draft outweighs a barely-matching game by
    /// <c>1 + boost</c> while a slotless request leaves every game at 1.
    /// </summary>
    public double SimilarityWeightBoost { get; set; } = 3d;

    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (RoleOpponentWeight < 0 || EnemyWeight < 0 || AllyWeight < 0)
        {
            yield return new ValidationResult("CompositionSearch weights must be >= 0.");
        }

        if (TopK <= 0)
        {
            yield return new ValidationResult("CompositionSearch:TopK must be > 0.");
        }

        if (CandidatePoolCap < TopK)
        {
            yield return new ValidationResult("CompositionSearch:CandidatePoolCap must be >= TopK.");
        }

        if (WinWeight < 1d)
        {
            yield return new ValidationResult("CompositionSearch:WinWeight must be >= 1.");
        }

        // Vote multipliers: zero would silence a whole tier of games rather than down-weight it, and a
        // current patch worth less than an older one would invert the recency the recommendation is built on.
        if (CurrentPatchWeight <= 0d || PreviousPatchWeight <= 0d || CurrentPatchWeight < PreviousPatchWeight)
        {
            yield return new ValidationResult("CompositionSearch:CurrentPatchWeight must be > 0 and >= PreviousPatchWeight (which must be > 0).");
        }

        if (MainGameWeight <= 0d || NonMainGameWeight <= 0d || MainGameWeight < NonMainGameWeight)
        {
            yield return new ValidationResult("CompositionSearch:MainGameWeight must be > 0 and >= NonMainGameWeight (which must be > 0).");
        }

        // A negative threshold would make every lane "won" and its mirror "lost" at once.
    }
}
