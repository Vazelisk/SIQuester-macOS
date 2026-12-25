using SIPackages;
using System.ComponentModel;

namespace SIQuester.ViewModel;

public sealed class ShowmanCommentsViewModel : ModelViewBase
{
    private readonly Info _info;

    public bool HasValue => _info.ShowmanComments != null;

    public string Text
    {
        get => _info.ShowmanComments?.Text ?? "";
        set
        {
            if (_info.ShowmanComments is not { } comments)
            {
                if (value.Length > 0)
                {
                    // Listeners get the comment together with its text: a field shown for an empty comment would not know that the text is a stub
                    _info.ShowmanComments = new Comments { Text = value };
                    OnPropertyChanged<string>("");
                }

                return;
            }

            if (value.Length == 0)
            {
                var oldValue = comments.Text;
                _info.ShowmanComments = null;
                OnPropertyChanged<string>(oldValue, nameof(Text));
                return;
            }

            if (comments.Text != value)
            {
                var oldValue = comments.Text;
                comments.Text = value;
                OnPropertyChanged<string>(oldValue);
                OnPropertyChanged(nameof(HasValue));
            }
        }
    }

    public ShowmanCommentsViewModel(Info info)
    {
        _info = info;
        _info.PropertyChanged += Info_PropertyChanged;
    }

    private void Info_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Info.ShowmanComments))
        {
            OnPropertyChanged(nameof(HasValue));
            OnPropertyChanged(nameof(Text));
        }
    }

    public void Clear() => Text = "";

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _info.PropertyChanged -= Info_PropertyChanged;
        }

        base.Dispose(disposing);
    }
}
