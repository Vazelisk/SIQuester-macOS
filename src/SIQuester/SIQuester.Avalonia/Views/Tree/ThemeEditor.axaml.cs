using Avalonia;
using Avalonia.Controls;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Editor of a theme: name, authors, sources, comments. Shows how many questions are filled.
/// </summary>
public sealed partial class ThemeEditor : UserControl, ITreeRowEditor
{
    private readonly NodeWatcher<ThemeViewModel> _theme;

    public ThemeEditor()
    {
        InitializeComponent();
        _theme = new NodeWatcher<ThemeViewModel>(this, Attach, Detach);
    }

    /// <inheritdoc />
    Control ITreeRowEditor.TitleElement => nameBox;

    /// <inheritdoc />
    public void StartEditing(Visual? source = null)
    {
        nameBox.Focus();
        nameBox.SelectAll();
    }

    private void Attach(ThemeViewModel theme)
    {
        theme.PropertyChanged += Theme_PropertyChanged;
        theme.Questions.CollectionChanged += Questions_CollectionChanged;
        UpdateBadge();
    }

    private void Detach(ThemeViewModel theme)
    {
        theme.PropertyChanged -= Theme_PropertyChanged;
        theme.Questions.CollectionChanged -= Questions_CollectionChanged;
    }

    private void Theme_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ThemeViewModel.QuestionsWithTextCount) or nameof(ThemeViewModel.QuestionsWithAnswerCount))
        {
            UpdateBadge();
        }
    }

    private void Questions_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateBadge();

    private void UpdateBadge()
    {
        if (_theme.Value is not { } theme)
        {
            return;
        }

        var (total, texts, answers) = (theme.Questions.Count, theme.QuestionsWithTextCount, theme.QuestionsWithAnswerCount);
        var isFilled = texts == total && answers == total;

        badge.IsVisible = total > 0;
        badge.Classes.Set("filled", isFilled);

        badgeText.Text = isFilled
            ? $"✓ {total}"
            : $"{Strings.ThemeFillQuestions} {texts}/{total}  ·  {Strings.ThemeFillAnswers} {answers}/{total}";
    }
}
