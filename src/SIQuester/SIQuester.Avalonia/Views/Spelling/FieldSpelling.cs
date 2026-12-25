using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Views.Spelling;

/// <summary>
/// Checks the text of a focused field while it is being edited.
/// </summary>
internal sealed class FieldSpelling : IDisposable
{
    /// <summary>
    /// Pause after the last typed letter.
    /// </summary>
    private static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(300);

    private readonly SpellingKind _kind;
    private readonly SpellingService _service;
    private readonly DelayedOperation _check;
    private readonly TextPresenter? _presenter;
    private UnderlineLayer? _layer;

    /// <summary>
    /// Text for which positions of mistakes are valid.
    /// </summary>
    private string _text;

    /// <summary>
    /// Position of the caret after the last typed letter. -1 when the caret has been moved after that.
    /// </summary>
    private int _typedPosition = -1;

    private bool _isTyping;

    /// <summary>
    /// Checked field.
    /// </summary>
    public TextBox Box { get; }

    /// <summary>
    /// Unknown words, including the one which is being typed.
    /// </summary>
    public IReadOnlyList<SpellingMistake> Mistakes { get; private set; } = [];

    /// <summary>
    /// Is the field waiting for a check or being checked.
    /// </summary>
    internal bool IsActive => _check.IsActive;

    public FieldSpelling(TextBox box, SpellingKind kind, SpellingService service)
    {
        (Box, _kind, _service) = (box, kind, service);
        _text = box.Text ?? "";
        _check = new DelayedOperation(CheckDelay, CheckAsync, exc => FileLog.Write("Warning", nameof(FieldSpelling), exc.ToString()));

        box.ApplyTemplate(); // A new field can get the focus before it is shown
        _presenter = box.FindDescendant<TextPresenter>();

        box.PropertyChanged += Box_PropertyChanged;
        service.Changed += _check.Run;
        _check.Run();
    }

    private void Box_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty)
        {
            OnTextChanged(e.GetNewValue<string?>() ?? "");
        }
        else if (e.Property == TextBox.CaretIndexProperty)
        {
            SetTypedPosition(_isTyping ? Box.CaretIndex : -1);
        }
    }

    private void OnTextChanged(string text)
    {
        Mistakes = [.. MoveMistakes(Mistakes, _text, text)];
        _text = text;

        // The caret follows the text, and only then other keys are processed
        _isTyping = true;
        Dispatcher.UIThread.Post(() => _isTyping = false, DispatcherPriority.Send);
        SetTypedPosition(Box.CaretIndex);

        UpdateLayer();
        _check.Request();
    }

    private void SetTypedPosition(int position)
    {
        if (_typedPosition != position)
        {
            _typedPosition = position;
            UpdateLayer();
        }
    }

    /// <summary>
    /// Underlines stay under their words until the new text is checked. Changed words lose them.
    /// </summary>
    internal static IEnumerable<SpellingMistake> MoveMistakes(IReadOnlyList<SpellingMistake> mistakes, string oldText, string newText)
    {
        var start = oldText.AsSpan().CommonPrefixLength(newText);
        var (oldEnd, newEnd) = (oldText.Length, newText.Length);

        while (oldEnd > start && newEnd > start && oldText[oldEnd - 1] == newText[newEnd - 1])
        {
            oldEnd--;
            newEnd--;
        }

        foreach (var mistake in mistakes)
        {
            if (mistake.End <= start)
            {
                yield return mistake;
            }
            else if (mistake.Start >= oldEnd)
            {
                yield return mistake with { Start = mistake.Start + newEnd - oldEnd };
            }
        }
    }

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        var text = _text;
        var mistakes = new List<SpellingMistake>();

        if (_service.IsEnabled)
        {
            var portion = new WorkPortion();

            foreach (var mistake in SpellingChecker.Check(text, _kind, _service.IsKnown))
            {
                if (mistake != null)
                {
                    mistakes.Add(mistake.Value);
                }

                await portion.ContinueAsync(cancellationToken);
            }
        }

        // The user has continued typing during a long check: it will be repeated
        if (text == _text)
        {
            Mistakes = mistakes;
            UpdateLayer();
        }
    }

    private void UpdateLayer()
    {
        if (_layer == null && Mistakes.Count > 0 && _presenter?.Parent is Panel panel)
        {
            _layer = new UnderlineLayer(_presenter);
            panel.Children.Add(_layer);
        }

        // The word which is being typed is not finished yet
        _layer?.Show(Mistakes, Mistakes.Where(mistake => mistake.Start < _typedPosition && _typedPosition <= mistake.End).Select(mistake => mistake.Start).FirstOrDefault(-1));
    }

    /// <summary>
    /// Finds an unknown word for which a context menu is requested. The word is checked immediately: it could be not underlined yet.
    /// </summary>
    public SpellingMistake? FindMistake(ContextRequestedEventArgs e)
    {
        if (_presenter == null)
        {
            return null;
        }

        // The menu can be also requested with the keyboard
        var (start, end) = (Box.CaretIndex, Box.CaretIndex);

        if (e.TryGetPosition(_presenter, out var point))
        {
            var hit = _presenter.TextLayout.HitTestPoint(point.WithY(point.Y - UnderlineLayer.GetTextTop(_presenter)));

            if (!hit.IsInside)
            {
                return null;
            }

            start = hit.CharacterHit.FirstCharacterIndex;
            end = start + 1;
        }

        // Other lines do not matter
        var lineStart = _text.AsSpan(0, Math.Min(start, _text.Length)).LastIndexOfAny('\r', '\n') + 1;
        var lineEnd = _text.IndexOfAny(['\r', '\n'], lineStart);

        foreach (var mistake in SpellingChecker.Check(_text[lineStart..(lineEnd < 0 ? _text.Length : lineEnd)], _kind, _service.IsKnown).OfType<SpellingMistake>())
        {
            var found = mistake with { Start = mistake.Start + lineStart };

            if (found.Start <= start && end <= found.End)
            {
                return found;
            }
        }

        return null;
    }

    public void Dispose()
    {
        Box.PropertyChanged -= Box_PropertyChanged;
        _service.Changed -= _check.Run;
        _check.Dispose();

        if (_layer != null)
        {
            (_layer.Parent as Panel)?.Children.Remove(_layer);
            _layer = null;
        }
    }
}
