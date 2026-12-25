using Avalonia.Controls;
using Avalonia.Threading;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// The second step of the import: templates describe the format of the text, fragments which do not match them are repaired.
/// </summary>
public sealed partial class ReadingView : UserControl
{
    private ReadingModel? _model;

    public ReadingView()
    {
        InitializeComponent();

        notationHelp.Text = ImportHelp.Notation;

        backButton.Click += (_, _) => _model?.Return();
        autoButton.Click += (_, _) => _model?.DetectTemplates();
        snsButton.Click += (_, _) => _model?.LoadSnsTemplates();
        lastButton.Click += (_, _) => _model?.LoadLastTemplates();
        goButton.Click += (_, _) => Go();
        skipButton.Click += (_, _) => Repair(model => model.Skip());
        skipAllButton.Click += (_, _) => Repair(model => model.SkipAll());
        returnButton.Click += (_, _) => Repair(model => model.ReturnFragment());
    }

    /// <summary>
    /// Control which gets the focus when the step is opened.
    /// </summary>
    internal Control InitialControl => _model?.IsReady == true ? goButton : autoButton;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        _model = DataContext as ReadingModel;
    }

    /// <summary>
    /// Goes to the next problem or finishes the import.
    /// </summary>
    internal async void Go()
    {
        if (_model is not { IsReady: true } model)
        {
            return;
        }

        try
        {
            await model.GoAsync();
            ShowProblem();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void Repair(Action<ReadingModel> action)
    {
        if (_model != null)
        {
            action(_model);
            ShowProblem();
        }
    }

    /// <summary>
    /// Makes the current fragment ready for corrections: the caret is placed where the reading has stopped.
    /// </summary>
    private void ShowProblem() => Dispatcher.UIThread.Post(() =>
    {
        if (_model is not { IsRepairing: true } model)
        {
            return;
        }

        if (model is { CanSkip: true, Current.Match: { } match })
        {
            fragmentBox.Focus();
            fragmentBox.CaretIndex = match.Position;
        }
        else
        {
            goButton.Focus(); // Nothing to repair in this fragment
        }
    }, DispatcherPriority.Input);
}
