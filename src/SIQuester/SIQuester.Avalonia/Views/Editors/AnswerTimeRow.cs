using Avalonia.Controls;
using Avalonia.Layout;
using SIQuester.Mac.Controls;
using SIQuester.ViewModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits time for the answer.
/// </summary>
internal sealed class AnswerTimeRow : FieldPanel
{
    private const int MaxSeconds = 120;

    private readonly QuestionViewModel _question;
    private bool _isUpdating;

    /// <summary>
    /// Number of seconds.
    /// </summary>
    public NumberBox Box { get; } = new() { Minimum = 0, Maximum = MaxSeconds, Width = 60, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>
    /// Button which removes the parameter.
    /// </summary>
    public Button RemoveButton { get; }

    public AnswerTimeRow(QuestionViewModel question)
    {
        _question = question;

        RemoveButton = EditorUi.CreateButton("app_delete", Strings.RemoveParameter, () => _question.AnswerDuration = null, 8);

        SetContent(
            ParameterRow.CreateCaption(Strings.AnswerDuration),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { Box, RemoveButton } },
            null);

        Box.PropertyChanged += (_, e) =>
        {
            // Zero removes the parameter
            if (e.Property == NumberBox.ValueProperty && !_isUpdating)
            {
                _question.AnswerDuration = Box.Value;
            }
        };
    }

    /// <summary>
    /// Shows the current value.
    /// </summary>
    public void Update()
    {
        _isUpdating = true;
        Box.Value = _question.AnswerDuration ?? 0;
        _isUpdating = false;
    }

    public void FocusEditor()
    {
        Box.SelectAll();
        EditorActivation.Focus(Box);
    }
}
