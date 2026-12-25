using Avalonia;
using Avalonia.Controls;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Editor of package properties: name, logo, tags, language and so on.
/// </summary>
public sealed partial class PackageEditor : UserControl, ITreeRowEditor
{
    /// <summary>
    /// When there is less space, the logo is placed under the fields.
    /// </summary>
    private const double MinWideWidth = 470;

    private readonly NodeWatcher<PackageViewModel> _package;

    public PackageEditor()
    {
        InitializeComponent();
        _package = new NodeWatcher<PackageViewModel>(this, Attach, Detach);

        todayButton.Click += (_, _) => EditCommands.Execute(_package.Value?.SetDateToday);
        tagsButton.Click += (_, _) => EditCommands.Execute(_package.Value?.AddTags);
        qualityBox.Click += (_, _) => SwitchQualityControl();
        difficultyUp.Click += (_, _) => ChangeDifficulty(1);
        difficultyDown.Click += (_, _) => ChangeDifficulty(-1);
        publisherBox.GotFocus += (_, _) => _package.Value?.Document.StorageContext.EnsureLoaded();
    }

    /// <inheritdoc />
    Control ITreeRowEditor.TitleElement => nameBox;

    /// <inheritdoc />
    public void StartEditing(Visual? source = null)
    {
        nameBox.Focus();
        nameBox.SelectAll();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        DockPanel.SetDock(logo, availableSize.Width < MinWideWidth ? Dock.Bottom : Dock.Left);
        return base.MeasureOverride(availableSize);
    }

    private void Attach(PackageViewModel package)
    {
        package.Document.PropertyChanged += Document_PropertyChanged;
        package.Tags.CollectionChanged += Tags_CollectionChanged;

        UpdateTags();
        UpdateStatistics();
    }

    private void Detach(PackageViewModel package)
    {
        package.Document.PropertyChanged -= Document_PropertyChanged;
        package.Tags.CollectionChanged -= Tags_CollectionChanged;
    }

    private void Document_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(QDocument.HasQuestionStatistics) or nameof(QDocument.ShowQuestionStatistics))
        {
            UpdateStatistics();
        }
    }

    private void Tags_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateTags();

    private void UpdateStatistics() => statistics.IsVisible = _package.Value?.Document is { HasQuestionStatistics: true, ShowQuestionStatistics: true };

    private void UpdateTags()
    {
        var tags = string.Join(", ", _package.Value?.Tags ?? Enumerable.Empty<string>());
        tagsText.Text = tags.Length > 0 ? tags : Loc.T("не заданы", "not set");
        tagsText.Classes.Set("empty", tags.Length == 0);
    }

    /// <summary>
    /// Enabling checks the whole package and can be refused, so the real value is shown after it.
    /// </summary>
    private void SwitchQualityControl()
    {
        if (_package.Value is not { } package)
        {
            return;
        }

        try
        {
            EditCommands.Flush();
            package.HasQualityControl = !package.HasQualityControl;
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
        finally
        {
            qualityBox.SetCurrentValue(CheckBox.IsCheckedProperty, package.HasQualityControl);
        }
    }

    private void ChangeDifficulty(int shift)
    {
        difficultyBox.Commit();
        difficultyBox.SetCurrentValue(NumberBox.ValueProperty, Math.Clamp(difficultyBox.Value + shift, difficultyBox.Minimum, difficultyBox.Maximum));
    }
}
