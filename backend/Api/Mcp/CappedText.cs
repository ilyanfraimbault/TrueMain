using System.Text;

namespace TrueMain.Mcp;

/// <summary>
/// The text of one tool answer, cut at a row and a character budget and saying so when it was: a
/// session must never take a cut answer for a complete one.
/// </summary>
internal sealed class CappedText(int maxRows, int maxCharacters)
{
    private readonly StringBuilder _text = new();
    private int _rows;
    private bool _cut;

    /// <summary>Adds a line outside the row count (a header).</summary>
    public void AddHeader(string line) => Append(line);

    /// <summary>Adds a row; false once a budget is spent, and nothing more should be read.</summary>
    public bool TryAddRow(string row)
    {
        if (_rows >= maxRows || _text.Length + row.Length > maxCharacters)
        {
            _cut = true;
            return false;
        }

        _rows++;
        Append(row);
        return true;
    }

    public override string ToString()
    {
        var summary = _cut
            ? $"({_rows} rows, TRUNCATED: more rows exist. Aggregate, filter or select fewer columns.)"
            : $"({_rows} rows)";
        return _text + summary;
    }

    private void Append(string line) => _text.Append(line).Append('\n');
}
