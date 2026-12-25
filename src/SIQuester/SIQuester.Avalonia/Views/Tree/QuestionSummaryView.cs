using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Shows a question in one or two lines: type, frames, beginning of the text, answer.
/// </summary>
/// <remarks>
/// A list of questions is scrolled fast, so controls are created in code (templates with bindings are several times slower),
/// and those which exist in almost every question are reused for the next one.
/// </remarks>
internal sealed class QuestionSummaryView : Decorator
{
    /// <summary>
    /// Maximum number of shown content items.
    /// </summary>
    private const int MaxItemCount = 12;

    /// <summary>
    /// Width of a text which is shown together with other items.
    /// </summary>
    private const double MaxTextWidth = 460;

    /// <summary>
    /// When there is less space, the type, the content and the answer are placed one under another.
    /// </summary>
    private const double MinLineWidth = 420;

    private readonly WrapPanel _content = new() { ItemSpacing = 4, LineSpacing = 3, VerticalAlignment = VerticalAlignment.Center };
    private readonly WrapPanel _answer = new() { ItemSpacing = 4, LineSpacing = 3, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly DockPanel _body = new();
    private readonly TitlePanel _layout = new() { Spacing = 12, LineSpacing = 3, MinLineWidth = MinLineWidth, OthersShare = 0.6 };

    private readonly TextBlock _answerText = new();
    private readonly Border _answerLabel;

    /// <summary>
    /// Shown content items and their controls.
    /// </summary>
    private readonly Dictionary<ContentItemViewModel, Control> _items = [];

    private QuestionSummary? _summary;
    private Border? _type;
    private ContentItemViewModel? _currentItem;

    public QuestionSummaryView()
    {
        _answerLabel = new Border { Classes = { "summaryLabel", "answer" }, Child = _answerText };
        _body.Children.Add(_content);
        _layout.Children.Add(_body);
        _layout.Children.Add(_answer);
        Child = _layout;
    }

    /// <summary>
    /// Place answers at the right edge.
    /// </summary>
    public bool IsAnswerAtRight
    {
        get => _layout.IsStretched;
        set => _layout.IsStretched = value;
    }

    /// <summary>
    /// Content item which is used by commands of the toolbar: it can be selected from the side panel and from results of the package check.
    /// </summary>
    public ContentItemViewModel? CurrentItem
    {
        get => _currentItem;
        set
        {
            if (_currentItem != value)
            {
                MarkCurrent(false);
                _currentItem = value;
                MarkCurrent(true);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_type != null)
        {
            DockPanel.SetDock(_type, availableSize.Width < MinLineWidth ? Dock.Top : Dock.Left);
        }

        return base.MeasureOverride(availableSize);
    }

    private void MarkCurrent(bool isCurrent)
    {
        if (_currentItem != null && _items.TryGetValue(_currentItem, out var control))
        {
            control.Classes.Set("current", isCurrent);
        }
    }

    /// <summary>
    /// Shows the question. Does nothing when nothing has been changed since the last call.
    /// </summary>
    public void Show(QuestionSummary summary)
    {
        if (summary.Equals(_summary))
        {
            return;
        }

        if (_type != null && (_summary?.TypeName, _summary?.TypeDetails) != (summary.TypeName, summary.TypeDetails))
        {
            _body.Children.Remove(_type);
            _type = null;
        }

        if (_type == null && summary.TypeName.Length > 0)
        {
            _type = CreateTypeLabel(summary);
            _body.Children.Insert(0, _type);
        }

        _summary = summary;
        MarkCurrent(false);
        _items.Clear();

        EditorUi.SetChildren(_content, [.. CreateContent(summary, GetFrames(_content))]);
        EditorUi.SetChildren(_answer, [.. CreateAnswer(summary, GetFrames(_answer))]);
        MarkCurrent(true);
    }

    /// <summary>
    /// Releases pictures: the question is not visible any more. Controls wait for the next question.
    /// </summary>
    public void Clear()
    {
        _summary = null;
        MarkCurrent(false);

        foreach (var frame in _items.Values.OfType<SummaryFrame>())
        {
            frame.Item = null;
        }

        _items.Clear();
    }

    /// <summary>
    /// Gets frames which can be used for other pictures.
    /// </summary>
    private static Queue<SummaryFrame> GetFrames(WrapPanel panel) => new(panel.Children.OfType<SummaryFrame>());

    /// <summary>
    /// Finds out what is shown by the control.
    /// </summary>
    /// <returns>Part of the question and, if it is a content item, the item itself.</returns>
    public (QuestionPart Part, ContentItemViewModel? Item) GetPart(Visual? control)
    {
        var path = control?.GetSelfAndVisualAncestors().ToHashSet() ?? [];

        if (_items.FirstOrDefault(item => path.Contains(item.Value)).Key is { } item)
        {
            return (QuestionPart.Content, item);
        }

        return path.Contains(_answer)
            ? (QuestionPart.Answer, null)
            : (_type != null && path.Contains(_type) ? QuestionPart.Type : QuestionPart.Content, null);
    }

    private IEnumerable<Control> CreateContent(QuestionSummary summary, Queue<SummaryFrame> frames)
    {
        if (summary.IsContentMissing)
        {
            yield return CreateLabel(Loc.T("нет содержимого", "no content"), "missing");
        }

        foreach (var control in CreateItems(summary.Content, frames))
        {
            yield return control;
        }
    }

    private IEnumerable<Control> CreateAnswer(QuestionSummary summary, Queue<SummaryFrame> frames)
    {
        if (summary.AnswerDuration is { } seconds)
        {
            yield return CreateTimeLabel(TimeSpan.FromSeconds(seconds), Strings.AnswerDuration);
        }

        foreach (var control in CreateItems(summary.AnswerContent, frames))
        {
            yield return control;
        }

        if (summary.IsAnswerMissing)
        {
            yield return CreateLabel(Loc.T("нет ответа", "no answer"), "missing", summary.AnswerDetails);
        }
        else if (summary.Answer.Length > 0)
        {
            _answerText.Text = summary.Answer;
            ToolTip.SetTip(_answerLabel, summary.AnswerDetails);
            yield return _answerLabel;
        }

        if (summary.Info.Length > 0)
        {
            yield return CreateIcon("app_text", summary.Info);
        }
    }

    private IEnumerable<Control> CreateItems(IReadOnlyList<SummaryItem> items, Queue<SummaryFrame> frames)
    {
        foreach (var item in items.Take(MaxItemCount))
        {
            if (item.Type != ContentTypes.Image && item.Duration > TimeSpan.Zero)
            {
                yield return CreateTimeLabel(item.Duration, Strings.Duration); // Pictures show it themselves
            }

            var control = item.Type switch
            {
                // A frame with a mark is placed into another panel, so it cannot be reused
                ContentTypes.Image => GetFrame(item, item.IsJoined ? [] : frames),
                ContentTypes.Text => CreateText(item, items.Count > 1),
                _ => CreateFile(item)
            };

            _items[item.Source] = control;
            yield return item.IsJoined ? AddJoinMark(control) : control;
        }

        if (items.Count > MaxItemCount)
        {
            yield return CreateLabel($"+{items.Count - MaxItemCount}", "time");
        }
    }

    private static SummaryFrame GetFrame(SummaryItem item, Queue<SummaryFrame> frames)
    {
        if (!frames.TryDequeue(out var frame))
        {
            frame = new SummaryFrame();
        }

        frame.Item = item;
        return frame;
    }

    /// <summary>
    /// Adds a mark to the item which is played together with the next one.
    /// </summary>
    private static DockPanel AddJoinMark(Control item)
    {
        var mark = new TextBlock { Classes = { "summaryJoin" }, Text = "+" };
        DockPanel.SetDock(mark, Dock.Right);
        ToolTip.SetTip(mark, Loc.T("Показываются одновременно", "Shown together"));
        return new DockPanel { Children = { mark, item } };
    }

    private static Border CreateTimeLabel(TimeSpan time, string description) => CreateLabel(DurationText.FormatWithUnits(time), "time", description, "app_time");

    private static Control CreateText(SummaryItem item, bool isLimited)
    {
        var text = new TextBlock { Classes = { "summaryText" }, Text = item.Text, MaxWidth = isLimited ? MaxTextWidth : double.PositiveInfinity };

        if (!item.IsOral)
        {
            return text;
        }

        var icon = CreateIcon("app_message", Loc.T("Устный текст: его читает ведущий", "Oral text: it is read by the showman"));
        DockPanel.SetDock(icon, Dock.Left);
        return new DockPanel { Children = { icon, text } };
    }

    /// <summary>
    /// Creates a button which plays a sound or a video, or opens an HTML page.
    /// </summary>
    private static Control CreateFile(SummaryItem item)
    {
        if (item.IsMissing)
        {
            return CreateLabel(item.Text, "missing", $"{ViewModel.Properties.Resources.MissingFile}: {item.Text}", "app_warning");
        }

        var button = new Button
        {
            Classes = { "tool", "summaryFile" },
            Focusable = false,
            Content = CreateCaption(item.Text, ContentItemView.GetIcon(item.Type))
        };

        var action = item.Type == ContentTypes.Html ? Loc.T("Открыть в браузере", "Open in browser") : Loc.T("Воспроизвести", "Play");
        ToolTip.SetTip(button, $"{action}: {item.Text}");
        button.Click += (_, _) => Play(item);
        return button;
    }

    private static async void Play(SummaryItem item)
    {
        try
        {
            if (item.Type == ContentTypes.Html)
            {
                MediaPlayback.OpenInBrowser(item.Source);
            }
            else if (await item.Source.LoadMediaAsync() is { } media)
            {
                MediaPlayback.Play(media, item.Text, item.Type == ContentTypes.Video);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Shows the question type with its colour from the table.
    /// </summary>
    private static Border CreateTypeLabel(QuestionSummary summary)
    {
        var mark = new Border { Classes = { "summaryMark" } };
        DockPanel.SetDock(mark, Dock.Left);

        if (summary.TypeBrush != null)
        {
            mark.Background = summary.TypeBrush;
        }

        var label = new Border
        {
            Classes = { "summaryLabel", "type" },
            Child = new DockPanel { Children = { mark, new TextBlock { Text = summary.TypeName } } }
        };

        ToolTip.SetTip(label, $"{summary.TypeName}{Environment.NewLine}{summary.TypeDetails}");
        return label;
    }

    private static Border CreateLabel(string text, string className, string? details = null, string? icon = null)
    {
        var label = new Border { Classes = { "summaryLabel", className }, Child = CreateCaption(text, icon) };

        if (!string.IsNullOrEmpty(details))
        {
            ToolTip.SetTip(label, details);
        }

        return label;
    }

    private static Control CreateCaption(string text, string? icon)
    {
        var caption = new TextBlock { Text = text };

        if (icon == null)
        {
            return caption;
        }

        var image = CreateIcon(icon);
        DockPanel.SetDock(image, Dock.Left);
        return new DockPanel { Children = { image, caption } };
    }

    private static Icon CreateIcon(string name, string? details = null)
    {
        var icon = new Icon { Classes = { "summaryIcon" }, Data = EditorUi.GetGeometry(name), IconSize = 14 };
        ToolTip.SetTip(icon, details);
        return icon;
    }
}
