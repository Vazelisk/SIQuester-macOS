using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Editor of a round: name, type, authors, sources and comments.
/// </summary>
public sealed partial class RoundEditor : UserControl, ITreeRowEditor
{
    public RoundEditor() => InitializeComponent();

    /// <inheritdoc />
    Control ITreeRowEditor.TitleElement => nameBox;

    /// <inheritdoc />
    public void StartEditing(Visual? source = null)
    {
        nameBox.Focus();
        nameBox.SelectAll();
    }
}
