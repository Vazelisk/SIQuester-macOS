using SIPackages.Core;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Tells an editor that the first right answer or the deviation has been changed, for example by undo.
/// </summary>
internal sealed class AnswerWatcher(QuestionViewModel question, Action update)
{
    private StepParameterViewModel? _deviation;

    public void Start()
    {
        question.Right.CollectionChanged += OnCollectionChanged;
        question.Parameters.CollectionChanged += OnCollectionChanged;
        WatchDeviation();
    }

    public void Stop()
    {
        question.Right.CollectionChanged -= OnCollectionChanged;
        question.Parameters.CollectionChanged -= OnCollectionChanged;

        if (_deviation != null)
        {
            _deviation.Model.PropertyChanged -= Deviation_PropertyChanged;
            _deviation = null;
        }
    }

    private void WatchDeviation()
    {
        var deviation = QuestionParameters.Find(question, QuestionParameterNames.AnswerDeviation);

        if (deviation == _deviation)
        {
            return;
        }

        if (_deviation != null)
        {
            _deviation.Model.PropertyChanged -= Deviation_PropertyChanged;
        }

        _deviation = deviation;

        if (_deviation != null)
        {
            _deviation.Model.PropertyChanged += Deviation_PropertyChanged;
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        WatchDeviation();
        update();
    }

    private void Deviation_PropertyChanged(object? sender, PropertyChangedEventArgs e) => update();
}
