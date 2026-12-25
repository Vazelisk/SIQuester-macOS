using System.Text;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Plain text split into lines. All export formats are created from it.
/// </summary>
internal sealed class PackageText
{
    private readonly StringBuilder _line = new();
    private readonly List<string> _lines = [];

    /// <summary>
    /// Text lines.
    /// </summary>
    public IReadOnlyList<string> Lines => [.. _lines, _line.ToString()];

    /// <summary>
    /// Adds the text to the current line. Line breaks inside the text are kept.
    /// </summary>
    public PackageText Write(string text)
    {
        var parts = text.ReplaceLineEndings("\n").Split('\n');

        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                Break();
            }

            _line.Append(parts[i]);
        }

        return this;
    }

    /// <summary>
    /// Starts a new line.
    /// </summary>
    public PackageText Break()
    {
        _lines.Add(_line.ToString());
        _line.Clear();
        return this;
    }

    public override string ToString() => string.Join('\n', Lines);
}
