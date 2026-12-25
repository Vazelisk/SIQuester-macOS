using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Edits a template: objects are coloured, special elements can be inserted from the menu.
/// </summary>
public sealed partial class TemplateEditor : UserControl
{
    private const int MaximumMenuTextLength = 90;

    private TemplateItem? Item => DataContext as TemplateItem;

    public TemplateEditor()
    {
        InitializeComponent();

        variantsButton.Flyout = CreateMenu(CreateVariantItems);
        objectButton.Flyout = CreateMenu(CreateObjectItems);
        addButton.Click += (_, _) => ChangeVariant(item => item.AddVariant());
        optionalButton.Click += (_, _) => InsertOptional();
        cutButton.Click += (_, _) => Cut();
        copyButton.Click += (_, _) => MacClipboardService.SetText(Item?.Text ?? "");
        pasteButton.Click += (_, _) => Paste();
    }

    /// <summary>
    /// Creates a menu which is filled every time before it is shown.
    /// </summary>
    private static DocumentMenuFlyout CreateMenu(Func<IEnumerable<Control>> createItems)
    {
        var menu = new DocumentMenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        menu.Opening += (_, _) => menu.Add(createItems());
        return menu;
    }

    private static MenuItem CreateMenuItem(string caption, Action action)
    {
        // Underscores are access keys in menu captions, so the caption is a text block
        var item = new MenuItem { Header = new TextBlock { Text = caption } };
        item.Click += (_, _) => action();
        return item;
    }

    private IEnumerable<Control> CreateObjectItems()
    {
        foreach (var item in Item?.Objects ?? [])
        {
            var menuItem = CreateMenuItem(item.Name, () => Insert(TemplateSet.Object(item)));
            menuItem.Icon = new Border { Width = 12, Height = 12, CornerRadius = new(3), Background = Brush.Parse(item.Color) };
            yield return menuItem;
        }
    }

    private IEnumerable<Control> CreateVariantItems()
    {
        foreach (var variant in Item?.Variants ?? [])
        {
            var text = ReadingProblem.ToSingleLine(variant);

            var menuItem = CreateMenuItem(
                text.Length > MaximumMenuTextLength ? string.Concat(text.AsSpan(0, MaximumMenuTextLength), "…") : text,
                () => ChangeVariant(template => template.Select(variant)));

            menuItem.ToggleType = MenuItemToggleType.Radio;
            menuItem.IsChecked = variant == Item?.Text;
            yield return menuItem;
        }

        yield return new Separator();
        yield return CreateMenuItem(Loc.T("Удалить этот вариант", "Remove this variant"), () => ChangeVariant(template => template.RemoveVariant()));
    }

    /// <summary>
    /// Shows another variant in the field.
    /// </summary>
    private void ChangeVariant(Action<TemplateItem> action)
    {
        if (Item is { } template)
        {
            action(template);
            FocusEditor();
        }
    }

    /// <summary>
    /// Replaces the selection with the text.
    /// </summary>
    private void Insert(string text)
    {
        editor.SelectedText = text;
        FocusEditor();
    }

    private void InsertOptional()
    {
        var selected = editor.SelectedText;
        Insert($"[{selected}]");

        if (string.IsNullOrEmpty(selected))
        {
            editor.CaretIndex--; // The content of the fragment is typed between the brackets
        }
    }

    private void Cut()
    {
        if (Item is { } template)
        {
            MacClipboardService.SetText(template.Text);
            template.Text = "";
        }
    }

    private void Paste()
    {
        if (Item is { } template && MacClipboardService.TryGetText() is { Length: > 0 } text)
        {
            template.Text = text.ReplaceLineEndings("\n");
        }
    }

    /// <summary>
    /// The user can go on typing after a command. Posted: a closed menu returns the focus to its owner.
    /// </summary>
    private void FocusEditor() => Dispatcher.UIThread.Post(() => editor.Focus());
}
