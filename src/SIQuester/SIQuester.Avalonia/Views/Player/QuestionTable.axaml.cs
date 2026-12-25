using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Media;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Model;
using System.ComponentModel;
using Orientation = Avalonia.Layout.Orientation;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Simple question board: shows texts, pictures and answer options without a web view. Audio and video are opened in the player.
/// </summary>
internal sealed partial class QuestionTable : UserControl
{
    /// <summary>
    /// The original page uses larger margins on wide screens.
    /// </summary>
    private const double WideWidth = 1100;

    /// <summary>
    /// Pictures are decoded to this width.
    /// </summary>
    private const int ImageWidth = 1280;

    private readonly QuestionTableState _state = new();
    private readonly PlayerMedia? _media;
    private IReadOnlyList<TableGroup> _groups = [];

    /// <summary>
    /// Creates an empty board. Required by the XAML infrastructure.
    /// </summary>
    public QuestionTable() : this(null) { }

    public QuestionTable(PlayerMedia? media)
    {
        _media = media;
        InitializeComponent();

        DataContext = _state;
        _state.PropertyChanged += OnStateChanged;
    }

    /// <summary>
    /// Decodes pictures of the next step in background, so frames follow each other without a blank screen.
    /// </summary>
    public void Preload(PlayStep step)
    {
        if (_media == null || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        var width = (int)Math.Ceiling(ImageWidth * topLevel.RenderScaling);
        var images = step.Items.Where(item => item.Type == ContentTypes.Image).ToArray();

        _ = Task.Run(async () =>
        {
            foreach (var image in images)
            {
                if (_media.TryGetPath(image) is { } path)
                {
                    await ThumbnailCache.GetAsync(path, width);
                }
            }
        });
    }

    /// <summary>
    /// Processes a message of the player.
    /// </summary>
    public void Apply(string message) => _state.Apply(message);

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        var isWide = e.NewSize.Width >= WideWidth;
        replicPanel.CornerRadius = new CornerRadius(isWide ? 30 : 0);
        replicPanel.Margin = new Thickness(isWide ? 5 : 0);
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        audioName.Text = _state.Audio is { } audio ? GetName(audio) : "";
        board.ColumnDefinitions[1].Width = _state.Options.Count > 0 ? GridLength.Star : new GridLength(0);

        var groups = _state.TypeName == null ? _state.Groups : [];

        if (!groups.SequenceEqual(_groups))
        {
            _groups = groups;
            ShowGroups();
        }
    }

    private void ShowGroups()
    {
        contentGrid.Children.Clear();
        contentGrid.RowDefinitions.Clear();

        for (var i = 0; i < _groups.Count; i++)
        {
            var group = _groups[i];
            contentGrid.RowDefinitions.Add(new RowDefinition(group.Weight, GridUnitType.Star));

            Control row = group.IsText ? new FittedText { Text = group.Items[0].Value, Margin = new Thickness(5) } : CreateMediaGrid(group.Items);
            Grid.SetRow(row, i);
            contentGrid.Children.Add(row);
        }
    }

    private MediaGrid CreateMediaGrid(IReadOnlyList<TableItem> items)
    {
        var grid = new MediaGrid();

        foreach (var item in items)
        {
            grid.Children.Add(item.Type == ContentTypes.Image ? CreateImage(item) : CreateFileCard(item));
        }

        return grid;
    }

    private Panel CreateImage(TableItem item)
    {
        var image = new MediaImage { Path = item.Value, DecodeWidth = ImageWidth };

        var error = new TextBlock
        {
            Text = $"{Loc.T("Не удалось показать изображение", "The image cannot be shown")}\n{GetName(item)}",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 18,
        };

        error.Bind(IsVisibleProperty, image.GetObservable(MediaImage.HasErrorProperty));
        return new Panel { Children = { image, error } };
    }

    /// <summary>
    /// Creates a card for content which cannot be shown on the board itself.
    /// </summary>
    private StackPanel CreateFileCard(TableItem item)
    {
        var isVideo = item.Type == ContentTypes.Video;

        var button = new Button
        {
            Classes = { "media" },
            Content = isVideo ? Loc.T("Воспроизвести", "Play") : Loc.T("Открыть в браузере", "Open in browser"),
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        button.Click += (_, _) => Open(item);

        return new StackPanel
        {
            Orientation = Orientation.Vertical,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 14,
            Children =
            {
                new Icon { Data = this.FindResource(isVideo ? "app_video" : "app_html") as Geometry, IconSize = 96, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = GetName(item), FontSize = 18, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                button,
            }
        };
    }

    private string GetName(TableItem item) => _media?.GetName(item.Value) ?? Path.GetFileName(item.Value);

    private void OnPlayAudio(object? sender, RoutedEventArgs e)
    {
        if (_state.Audio is { } audio)
        {
            Open(audio);
        }
    }

    private void Open(TableItem item)
    {
        try
        {
            if (item.Type == ContentTypes.Html)
            {
                MediaPlayback.OpenExternally(new Media(item.Value), GetName(item));
            }
            else
            {
                MediaPlayback.Play(new Media(item.Value), GetName(item), item.Type == ContentTypes.Video);
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }
}
