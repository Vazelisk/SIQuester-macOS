using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits a numeric answer and its allowed deviation.
/// </summary>
internal sealed class NumericAnswerEditor : StackPanel
{
    private const int MaxValue = 999_999;

    private readonly QuestionViewModel _question;
    private readonly AnswerWatcher _watcher;
    private DockPanel? _warning;
    private bool _isUpdating;

    /// <summary>
    /// Right answer.
    /// </summary>
    public NumberBox Answer { get; } = CreateBox(-MaxValue, Strings.Answer);

    /// <summary>
    /// Allowed deviation.
    /// </summary>
    public NumberBox Deviation { get; } = CreateBox(0, Strings.AnswerDeviation);

    /// <summary>
    /// Shown when the package contains an answer which is not a number.
    /// </summary>
    public Control? Warning => _warning is { Parent: not null } ? _warning : null;

    public NumericAnswerEditor(QuestionViewModel question)
    {
        _question = question;
        _watcher = new AnswerWatcher(question, Update);

        Spacing = 4;

        Answer.PropertyChanged += (_, e) => Write(e, () => QuestionParameters.SetNumber(question, Answer.Value));
        Deviation.PropertyChanged += (_, e) => Write(e, () => QuestionParameters.SetDeviation(question, Deviation.Value));

        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                Answer,
                new TextBlock { Text = Strings.Deviation, FontSize = 18, VerticalAlignment = VerticalAlignment.Center }.WithResource(TextBlock.ForegroundProperty, "WindowForegroundBrush"),
                Deviation
            }
        });

        Update();
    }

    private static NumberBox CreateBox(int minimum, string toolTip) => new NumberBox
    {
        Minimum = minimum,
        Maximum = MaxValue,
        Width = 84,
        VerticalAlignment = VerticalAlignment.Center
    }.WithResource(BackgroundProperty, "RightAnswerBrush").WithToolTip(toolTip);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _watcher.Start();
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _watcher.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void Write(AvaloniaPropertyChangedEventArgs e, Action write)
    {
        if (e.Property == NumberBox.ValueProperty && !_isUpdating)
        {
            write();
        }
    }

    private void Update()
    {
        var isNumber = QuestionParameters.TryGetNumber(_question, out var number);
        _isUpdating = true;

        try
        {
            Answer.Value = number;
            Deviation.Value = (int)Math.Clamp(QuestionParameters.GetDeviation(_question), 0, MaxValue);
        }
        finally
        {
            _isUpdating = false;
        }

        if (isNumber)
        {
            if (_warning != null)
            {
                Children.Remove(_warning);
                _warning = null;
            }

            return;
        }

        if (_warning == null)
        {
            Children.Add(_warning = new DockPanel { MaxWidth = 300, HorizontalAlignment = HorizontalAlignment.Left });
        }

        var icon = EditorUi.CreateIcon("app_warning", 15, "WarningBrush");
        icon.Margin = new Thickness(2, 0, 6, 0);

        var button = EditorUi.CreateTextButton($"{Loc.T("Записать", "Set")} {Answer.Value}", () => QuestionParameters.SetNumber(_question, Answer.Value), "app_edit", "IconBrush");
        var message = EditorUi.CreateHint($"{Loc.T("В пакете записано не целое число", "The package contains not an integer")}: «{QuestionParameters.GetAnswer(_question)}»");

        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(button, Dock.Right);
        EditorUi.SetChildren(_warning, [icon, button, message]);
    }
}
