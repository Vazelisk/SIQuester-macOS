using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Text.RegularExpressions;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Fragment of the text in the list.
/// </summary>
public sealed partial class FragmentItem : ModelViewBase
{
    /// <summary>
    /// Background of the part that has been read.
    /// </summary>
    private const string ReadColor = "#F0E0C0";

    private readonly int _themeNumber;
    private string _text;
    private FragmentMatch? _match;
    private bool _isSkipped;

    /// <param name="fragment">Fragment.</param>
    /// <param name="isLast">Is it the last fragment of its group.</param>
    /// <param name="isStandardLogic">Does an answer follow its question.</param>
    internal FragmentItem(TextFragment fragment, bool isLast, bool isStandardLogic)
    {
        Fragment = fragment;
        IsLast = isLast;
        IsAnswer = FragmentReader.IsAnswerGroup(isStandardLogic, fragment.Group);
        _themeNumber = isStandardLogic ? fragment.Group : (fragment.Group + 1) / 2;
        _text = fragment.Text;
    }

    /// <summary>
    /// Raised when the user changes the text.
    /// </summary>
    internal event Action? Changed;

    internal TextFragment Fragment { get; }

    internal bool IsLast { get; }

    /// <summary>
    /// Does the fragment belong to a group of answers.
    /// </summary>
    internal bool IsAnswer { get; }

    internal bool IsHeader => Fragment.Group == 0;

    public string Caption => IsHeader
        ? Loc.T("Начало текста", "Beginning of the text")
        : $"{Resources.Theme} {_themeNumber} · {(IsAnswer ? Resources.Answer.ToLowerInvariant() + " " : "")}{Fragment.Price}";

    /// <summary>
    /// Fragment text.
    /// </summary>
    public string Text
    {
        get => _text;
        set
        {
            value ??= "";

            if (_text != value)
            {
                _text = value;
                _isSkipped = false;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ListText));
                OnStateChanged();
                Changed?.Invoke();
            }
        }
    }

    /// <summary>
    /// Text without empty lines at the edges.
    /// </summary>
    public string ListText => _text.Trim();

    /// <summary>
    /// Result of the reading. Null when templates are not set.
    /// </summary>
    internal FragmentMatch? Match
    {
        get => _match;
        set
        {
            _match = value;

            if (value is { IsSuccess: true })
            {
                _isSkipped = false; // Changed templates suit the fragment now
            }

            OnStateChanged();
        }
    }

    /// <summary>
    /// Must the fragment be moved to comments as it is.
    /// </summary>
    public bool IsSkipped
    {
        get => _isSkipped;
        internal set
        {
            _isSkipped = value;
            OnStateChanged();
        }
    }

    public bool IsRead => _match?.IsSuccess == true && !_isSkipped;

    public bool IsProblem => _match?.IsSuccess == false && !_isSkipped;

    /// <summary>
    /// The fragment has been read, but there is one more answer inside the text of the question.
    /// Usually these are two questions, and the second one, for example of the final round, has no price.
    /// </summary>
    public bool IsDoubtful => IsRead && !IsHeader && _match!.Get(TextObjects.Question) is { } question && AnswerMark().IsMatch(question);

    [GeneratedRegex(@"^\s*(ответ|answer)\s*[:.–—-]", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex AnswerMark();

    /// <summary>
    /// Colours of found objects.
    /// </summary>
    public IReadOnlyList<TextHighlight> Highlights => GetHighlights(0);

    /// <summary>
    /// Colours of found objects in <see cref="ListText" />.
    /// </summary>
    public IReadOnlyList<TextHighlight> ListHighlights => GetHighlights(_text.Length - _text.TrimStart().Length);

    private TextHighlight[] GetHighlights(int offset)
    {
        if (_match == null)
        {
            return [];
        }

        // Only names of the next theme and round are taken from a skipped fragment
        var found = _isSkipped ? _match.Names?.Objects.Where(item => item.Object != TextObjects.Trash) ?? [] : _match.Objects;
        var highlights = found.Select(item => new TextHighlight(item.Start - offset, item.Length, item.Object.Color));

        // When the reading has stopped, its border must be visible
        return IsProblem ? [new TextHighlight(0, Math.Max(0, _match.Position - offset), ReadColor), .. highlights] : [.. highlights];
    }

    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(IsSkipped));
        OnPropertyChanged(nameof(IsRead));
        OnPropertyChanged(nameof(IsProblem));
        OnPropertyChanged(nameof(IsDoubtful));
        OnPropertyChanged(nameof(Highlights));
        OnPropertyChanged(nameof(ListHighlights));
    }
}
