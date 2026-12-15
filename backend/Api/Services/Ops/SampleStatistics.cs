namespace TrueMain.Services.Ops;

/// <summary>Order statistics the ops evaluators judge a reading against.</summary>
internal static class SampleStatistics
{
    /// <summary>
    /// Middle value, averaging the two middles on an even count. Null on an empty set: 0 would be a
    /// reference every reading clears, an empty one included.
    /// </summary>
    /// <remarks>Doubles in, so the even-count average can never truncate the way integer division would.</remarks>
    public static double? Median(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;

        return sorted.Length % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
