using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using System.Collections;
using System.Collections.Specialized;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Edits the package directory of authors or sources. Rounds, themes and questions refer to its entries.
/// </summary>
public sealed partial class TextsStorageView : UserControl
{
    private readonly SideCollection<TextsCard> _cards = [];
    private TextsStorageViewModelBase? _storage;
    private QDocument? _document;
    private bool _isAttached;
    private bool _isUpdateScheduled;

    private bool IsAuthors => _storage is AuthorsStorageViewModel;

    /// <summary>
    /// Entries of the directory.
    /// </summary>
    private IList Entries => _storage switch
    {
        AuthorsStorageViewModel authors => authors.Collection,
        SourcesStorageViewModel sources => sources.Collection,
        _ => Array.Empty<object>()
    };

    private TextsCard? SelectedCard => list.SelectedItem as TextsCard;

    public TextsStorageView()
    {
        InitializeComponent();
        list.ItemsSource = _cards;

        addButton.Click += (_, _) => AddEntry();
        upButton.Click += (_, _) => Move(-1);
        downButton.Click += (_, _) => Move(1);
        list.SelectionChanged += (_, _) => UpdateButtons();

        // A card is selected as soon as one of its fields gets the focus
        list.AddHandler(GotFocusEvent, OnFieldFocused);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Connect();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        Connect();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        Connect();
    }

    private void Connect()
    {
        var storage = _isAttached ? DataContext as TextsStorageViewModelBase : null;

        if (_storage == storage)
        {
            return;
        }

        if (_storage != null)
        {
            ((INotifyCollectionChanged)Entries).CollectionChanged -= OnEntriesChanged;
            _document?.OperationsManager.Changed -= ScheduleUpdate;
        }

        _storage = storage;
        _document = this.FindAncestor<SidePanelView>()?.DataContext as QDocument;

        if (_storage != null)
        {
            ((INotifyCollectionChanged)Entries).CollectionChanged += OnEntriesChanged;
            _document?.OperationsManager.Changed += ScheduleUpdate;

            emptyText.Text = IsAuthors
                ? Loc.T(
                    "Здесь можно описать авторов один раз и затем указывать их в раундах, темах и вопросах ссылкой: кнопка «…» в панели команд автора",
                    "Describe authors here once and then refer to them in rounds, themes and questions with the \"…\" button on the author toolbar")
                : Loc.T(
                    "Здесь можно описать источники один раз и затем указывать их в раундах, темах и вопросах ссылкой: кнопка «…» в панели команд источника",
                    "Describe sources here once and then refer to them in rounds, themes and questions with the \"…\" button on the source toolbar");

            UpdateCards();
        }
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateCards();

    private void ScheduleUpdate()
    {
        if (!_isUpdateScheduled)
        {
            _isUpdateScheduled = true;
            Dispatcher.UIThread.Post(UpdateCards, DispatcherPriority.Background);
        }
    }

    private void UpdateCards()
    {
        _isUpdateScheduled = false;

        if (_document is not { } document)
        {
            return;
        }

        var selected = SelectedCard;
        var usage = LinkUsage.Collect(document, IsAuthors);
        TextsCard[] cards = [.. Entries.OfType<IdOwner>().Select(entry => _cards.FirstOrDefault(card => card.Entry == entry) ?? new TextsCard(entry))];

        foreach (var card in cards)
        {
            card.Update(usage);
        }

        _cards.Update(cards);

        if (selected != null && _cards.Contains(selected))
        {
            list.SelectedItem = selected;
        }

        emptyText.IsVisible = _cards.Count == 0;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        upButton.IsEnabled = list.SelectedIndex > 0;
        downButton.IsEnabled = list.SelectedIndex > -1 && list.SelectedIndex + 1 < _cards.Count;
    }

    private void OnFieldFocused(object? sender, FocusChangedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestor<ListBoxItem>()?.DataContext is TextsCard card)
        {
            list.SelectedItem = card;
        }
    }

    private void AddEntry()
    {
        if (_document is not { } document || _storage is not { } storage)
        {
            return;
        }

        DocumentCommands.Edit(document, storage switch
        {
            AuthorsStorageViewModel authors => authors.Add,
            SourcesStorageViewModel sources => sources.Add,
            _ => null
        });

        list.SelectedIndex = _cards.Count - 1;
        FocusSelectedCard();
    }

    /// <summary>
    /// Moves the focus to the first field of the selected card. Posted: the card could be not shown yet.
    /// </summary>
    private void FocusSelectedCard() => Dispatcher.UIThread.Post(() =>
    {
        if (SelectedCard is { } card)
        {
            list.ScrollIntoView(card);
            list.ContainerFromItem(card)?.FindDescendant<TextBox>()?.Focus();
        }
    }, DispatcherPriority.Loaded);

    private void Move(int offset)
    {
        var index = list.SelectedIndex;

        if (_document is not { } document || index < 0 || index + offset < 0 || index + offset >= _cards.Count)
        {
            return;
        }

        var card = _cards[index];
        var isEditing = list.IsKeyboardFocusWithin;

        DocumentCommands.Edit(document, () =>
        {
            switch (_storage)
            {
                case AuthorsStorageViewModel authors:
                    authors.Collection.Move(index, index + offset);
                    break;

                case SourcesStorageViewModel sources:
                    sources.Collection.Move(index, index + offset);
                    break;
            }
        });

        list.SelectedItem = card;
        list.ScrollIntoView(card);

        if (isEditing)
        {
            FocusSelectedCard(); // The list is created again, so the edited field does not exist any more
        }
    }

    private void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TextsCard card })
        {
            Remove(card);
        }
    }

    private void OnUsageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TextsCard card } && _document is { } document)
        {
            EditCommands.Flush();
            card.NavigateNext(document);
        }
    }

    /// <summary>
    /// Removes the entry. Its links are replaced with a text: otherwise players would see an identifier instead of a name.
    /// </summary>
    /// <remarks>
    /// The command of the view model is not used: it stops watching the entry, so changes made after undo are not tracked.
    /// </remarks>
    private void Remove(TextsCard card)
    {
        if (_document is not { } document)
        {
            return;
        }

        if (card.IsUsed && !PlatformManager.Instance.ConfirmExclamationWithWindow(string.Format(
            Loc.T("«{0}» указан в пакете ({1}). Удалить карточку и заменить ссылки обычным текстом?", "\"{0}\" is specified in the package ({1}). Delete the card and replace links with plain text?"),
            card.Entry,
            card.Places.Count)))
        {
            return;
        }

        var index = _cards.IndexOf(card);

        DocumentCommands.Edit(document, () =>
        {
            foreach (var node in card.Places.Distinct())
            {
                var links = LinkUsage.GetLinks(node, IsAuthors);

                for (var i = 0; i < links.Count; i++)
                {
                    if (LinkUsage.GetId(links[i], out var tail) == card.Entry.Id)
                    {
                        links[i] = $"{card.Entry}{tail}";
                    }
                }
            }

            Entries.Remove(card.Entry);
        });

        list.SelectedIndex = Math.Min(index, _cards.Count - 1);
    }

    /// <summary>
    /// Deletes the selected card.
    /// </summary>
    internal void DeleteSelected()
    {
        if (SelectedCard is { } card)
        {
            Remove(card);
        }
    }
}
