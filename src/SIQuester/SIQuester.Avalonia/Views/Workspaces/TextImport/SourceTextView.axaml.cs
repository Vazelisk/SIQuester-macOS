using Avalonia.Controls;
using Avalonia.Threading;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// The first step of the import: the text is pasted, typed or read from a file.
/// </summary>
public sealed partial class SourceTextView : UserControl
{
    private SourceTextModel? _model;

    public SourceTextView()
    {
        InitializeComponent();

        rules.Text = ImportHelp.Rules;
        example.Text = ImportHelp.Example;
        textBox.PlaceholderText = ImportHelp.Placeholder;

        fileButton.Click += (_, _) => _model?.SelectFile();
        pasteButton.Click += (_, _) => Paste();
        exampleButton.Click += (_, _) => TryExample();
        startButton.Click += (_, _) => _model?.Start();
        continueButton.Click += (_, _) => _model?.Start();
        textNumberButton.Click += (_, _) => _model?.AcceptNumber(false);
        priceNumberButton.Click += (_, _) => _model?.AcceptNumber(true);
    }

    /// <summary>
    /// Control which gets the focus when the step is opened.
    /// </summary>
    internal Control InitialControl => textBox;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_model != null)
        {
            _model.PropertyChanged -= Model_PropertyChanged;
        }

        _model = DataContext as SourceTextModel;

        if (_model != null)
        {
            _model.PropertyChanged += Model_PropertyChanged;
        }
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SourceTextModel.Problem):
                ShowProblem();
                break;

            case nameof(SourceTextModel.EncodingName):
                // The binding does not notice that the model has refused the encoding selected by the user
                Dispatcher.UIThread.Post(() => encodingBox.SetCurrentValue(OptionPicker.ValueProperty, _model?.EncodingName));
                break;
        }
    }

    /// <summary>
    /// Selects the number which breaks the order. The selection is scrolled into view together with the caret.
    /// </summary>
    private void ShowProblem()
    {
        if (_model?.Problem is { } problem)
        {
            Dispatcher.UIThread.Post(() =>
            {
                textBox.Focus();
                textBox.CaretIndex = problem.Position;
                textBox.SelectionStart = problem.Position;
                textBox.SelectionEnd = problem.Position + problem.Length;
            }, DispatcherPriority.Input);
        }
    }

    private void Paste()
    {
        if (MacClipboardService.TryGetText() is { Length: > 0 } text)
        {
            ReplaceText(text);
        }
        else
        {
            textBox.Focus();
        }
    }

    private void TryExample()
    {
        helpButton.Flyout?.Hide();
        ReplaceText(ImportHelp.Example);
    }

    /// <summary>
    /// Replaces the text as if it was typed: the previous one can be returned with Undo.
    /// </summary>
    private void ReplaceText(string text)
    {
        textBox.SelectAll();
        textBox.SelectedText = text;
        _model?.ForgetFile();
        textBox.Focus();
    }
}
