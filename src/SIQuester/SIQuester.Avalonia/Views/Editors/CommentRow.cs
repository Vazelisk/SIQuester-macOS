using Avalonia.Controls;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Views.Spelling;
using SIQuester.ViewModel;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Row with a comment.
/// </summary>
internal sealed class CommentRow : InfoRow
{
    private readonly INotifyPropertyChanged _comments;
    private readonly Action<string> _write;

    /// <summary>
    /// Text field.
    /// </summary>
    public CommitTextBox Box { get; }

    public CommentRow(string caption, INotifyPropertyChanged comments, Func<string> read, Action<string> write, bool isForm) : base(caption, isForm)
    {
        _comments = comments;
        _write = write;

        Box = new CommitTextBox { AcceptsReturn = true };
        Box.Connect(comments, nameof(CommentsViewModel.Text), read, write);
        SpellCheck.SetKind(Box, SpellingKind.Text);

        UseFrame(Box);
        Children.Add(Wrap(Box));
    }

    public override void ActivateIfRequested()
    {
        if (!EditorActivation.Take(_comments))
        {
            return;
        }

        // The command writes this word only to make the field appear
        if (Box.Text == ViewModel.Properties.Resources.Comment)
        {
            Box.Text = "";
        }

        EditorActivation.Focus(Box);
    }

    public override void Commit() => Box.Commit();

    private void Clear()
    {
        // The row stays while its field is being edited
        if (!IsForm && IsKeyboardFocusWithin)
        {
            EditorUi.FocusOwner(this);
        }

        _write("");
    }

    protected override IEnumerable<Button> CreateButtons()
    {
        if (!string.IsNullOrEmpty(Box.Text))
        {
            yield return EditorUi.CreateButton("app_delete", Strings.RemoveComment, Clear, 9);
        }
    }
}
