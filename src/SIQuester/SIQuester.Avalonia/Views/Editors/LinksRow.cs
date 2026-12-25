using Avalonia.Controls;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Row with authors or sources. Items can be links to the global lists of the package.
/// </summary>
internal sealed class LinksRow : InfoRow
{
    private readonly LinksViewModel _links;
    private readonly Decorator _place = new();
    private TextListEditor? _editor;
    private CommitTextBox? _emptyBox;

    /// <summary>
    /// List editor. Null when the list is empty.
    /// </summary>
    public TextListEditor? Editor => _editor;

    /// <summary>
    /// Field which is shown instead of an empty list.
    /// </summary>
    public TextBox? EmptyBox => _emptyBox;

    public LinksRow(string caption, LinksViewModel links, bool isForm) : base(caption, isForm)
    {
        _links = links;
        EditScope.SetItem(this, links);
        Children.Add(Wrap(_place));
    }

    /// <summary>
    /// Shows a list editor or an empty field.
    /// </summary>
    public void Update()
    {
        if (_links.Count > 0)
        {
            if (_editor == null)
            {
                _editor = new TextListEditor { LinkResolver = text => LinkNames.Resolve(_links, text), Items = _links };
                EditorUi.RemoveLastByBackspace(_editor, _links, LeaveEmptyList);
                (_place.Child, _emptyBox) = (_editor, null);
            }
        }
        else if (_emptyBox == null)
        {
            _emptyBox = new CommitTextBox { CommitOnEnter = true };
            _emptyBox.Connect(_links, nameof(LinksViewModel.Count), () => "", AddItem);
            UseFrame(_emptyBox);
            (_place.Child, _editor) = (_emptyBox, null);
        }
    }

    /// <summary>
    /// The last item has been removed from the keyboard: the user can type another one, or the whole row disappears.
    /// </summary>
    private void LeaveEmptyList()
    {
        if (IsForm)
        {
            Update();
            _emptyBox?.Focus();
        }
        else
        {
            // Not the row of the node: the next Backspace would delete the whole node. An arrow moves the focus there
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        }
    }

    private void AddItem(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var isFocused = _emptyBox?.IsFocused == true;
        _links.Add(text);
        Update();

        if (isFocused)
        {
            _editor?.FocusItem(0, true);
        }
        else if (TopLevel.GetTopLevel(this) is Window { IsActive: false } window)
        {
            window.Activated += OnActivated;
        }

        // The beginning of a source is typed, and its link is being copied in a browser. The field where it must be pasted is replaced with the first item
        void OnActivated(object? sender, EventArgs e)
        {
            ((Window)sender!).Activated -= OnActivated;

            if (_links.Count > 0)
            {
                _editor?.FocusItem(0, true);
            }
        }
    }

    public override void ActivateIfRequested()
    {
        if (EditorActivation.Take(_links))
        {
            _editor?.FocusItem(_links.Count - 1);
        }
    }

    public override void Commit()
    {
        _editor?.Commit();
        _emptyBox?.Commit();
    }

    protected override IEnumerable<Button> CreateButtons()
    {
        if (_links is SourcesViewModel { Url: not null } sources)
        {
            yield return EditorUi.CreateButton("app_right", Strings.OpenLink, () => MediaPlayback.ExternalOpener(sources.Url));
        }

        if (LinkNames.GetEntries(_links).Count > 0 || IsLinkSelected)
        {
            yield return EditorUi.CreateButton(
                _links is SourcesViewModel ? "app_source" : "app_author",
                Loc.T("Выбрать из списка пакета", "Select from the package list"),
                button => CreateLinkMenu().ShowAt(button));
        }
    }

    private bool IsLinkSelected => _links.CurrentPosition > -1 && _links.CurrentPosition < _links.Count && LinkNames.Resolve(_links, _links[_links.CurrentPosition]) != null;

    /// <summary>
    /// Creates a menu with entries of the global list. A selected entry replaces the current item.
    /// </summary>
    internal MenuFlyout CreateLinkMenu()
    {
        var menu = new MenuFlyout();

        foreach (var entry in LinkNames.GetEntries(_links))
        {
            menu.Items.Add(EditorUi.CreateMenuItem($"{entry}".Replace("_", "__"), () => LinkTo(entry)));
        }

        if (IsLinkSelected)
        {
            var position = _links.CurrentPosition;
            var link = _links[position];

            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

            if (_links is SourcesViewModel)
            {
                menu.Items.Add(EditorUi.CreateMenuItem(Loc.T("Уточнить источник…", "Clarify the source…"), () => Clarify(position)));
            }

            menu.Items.Add(EditorUi.CreateMenuItem(
                Loc.T("Заменить ссылку текстом", "Replace the link with a text"),
                () => _links[position] = LinkNames.Resolve(_links, link, false) ?? link));
        }

        return menu;
    }

    /// <summary>
    /// Asks for a clarification of the linked source.
    /// </summary>
    private void Clarify(int position)
    {
        if (PlatformManager.Instance.AskText(Loc.T("Уточнение источника: страница, глава, время", "Clarification of the source: page, chapter, time")) is { } text)
        {
            _links[position] = LinkNames.Clarify(_links[position], text);
        }
    }

    private void LinkTo(object entry) => _links.OwnerDocument?.OperationsManager.RecordComplexChange(() =>
    {
        if (_links.Count == 0)
        {
            _links.Add("");
        }

        if (_links.CurrentPosition < 0 || _links.CurrentPosition >= _links.Count)
        {
            _links.CurrentPosition = _links.Count - 1;
        }

        _links.LinkItem.Execute(entry);
    });
}
