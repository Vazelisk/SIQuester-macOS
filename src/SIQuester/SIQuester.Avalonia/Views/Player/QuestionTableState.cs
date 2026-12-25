using SIPackages.Core;
using SIQuester.Mac.Services;
using SIQuester.Properties;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Element shown on the question board.
/// </summary>
/// <param name="Type">Content type.</param>
/// <param name="Value">Text, path to a file or a link.</param>
internal sealed record TableItem(string Type, string Value);

/// <summary>
/// Row of the question board: a text or several pictures.
/// </summary>
/// <param name="Items">Row elements.</param>
/// <param name="Weight">Relative row height.</param>
internal sealed record TableGroup(IReadOnlyList<TableItem> Items, double Weight)
{
    public bool IsText => Items is [{ Type: ContentTypes.Text }];
}

/// <summary>
/// States of an answer option.
/// </summary>
internal enum TableOptionState
{
    Normal,
    Active,
    Right,
    Wrong
}

/// <summary>
/// Answer option.
/// </summary>
internal sealed record TableOption(string Label, TableItem Content, TableOptionState State)
{
    public bool IsImage => Content.Type == ContentTypes.Image;

    public string? ImagePath => IsImage ? Content.Value : null;

    public bool IsActive => State == TableOptionState.Active;

    public bool IsRight => State == TableOptionState.Right;

    public bool IsWrong => State == TableOptionState.Wrong;
}

/// <summary>
/// State of the simple question board. Processes the same messages as the original page and follows its rules.
/// </summary>
internal sealed class QuestionTableState : INotifyPropertyChanged
{
    /// <summary>
    /// Weight of a picture row.
    /// </summary>
    private const double MediaWeight = 5;

    private List<TableGroup> _content = [];
    private string _appendedText = "";
    private string _audio = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Text at the top of the board.
    /// </summary>
    public string Caption { get; private set; } = "";

    /// <summary>
    /// Phrase of the showman.
    /// </summary>
    public string Replic { get; private set; } = "";

    /// <summary>
    /// Players can press the button: the board has a white frame.
    /// </summary>
    public bool CanPress { get; private set; }

    /// <summary>
    /// Name of the announced question type.
    /// </summary>
    public string? TypeName { get; private set; }

    /// <summary>
    /// Description of the announced question type.
    /// </summary>
    public string? TypeHint { get; private set; }

    /// <summary>
    /// Sound played in the background.
    /// </summary>
    public TableItem? Audio => _audio.Length > 0 ? new TableItem(ContentTypes.Audio, _audio) : null;

    /// <summary>
    /// Answer options.
    /// </summary>
    public IReadOnlyList<TableOption> Options { get; private set; } = [];

    /// <summary>
    /// Rows of the board.
    /// </summary>
    public IReadOnlyList<TableGroup> Groups
    {
        get
        {
            // The text of a complex answer is shown together with its only picture or with a sound
            var hasSingleMedia = _audio.Length == 0 && _content is [{ IsText: false, Items.Count: 1 }];
            var hasOnlySound = _audio.Length > 0 && _content.Count == 0;

            return _appendedText.Length > 0 && (hasSingleMedia || hasOnlySound)
                ? [.. _content, CreateTextGroup(_appendedText)]
                : _content;
        }
    }

    /// <summary>
    /// There is nothing on the board except a sound.
    /// </summary>
    public bool IsSoundOnly => _audio.Length > 0 && Groups.Count == 0;

    /// <summary>
    /// Processes the message.
    /// </summary>
    public void Apply(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject message)
        {
            return;
        }

        switch (GetString(message, "type"))
        {
            case "content":
                ApplyContent(message);
                break;

            case "replic":
                Replic = GetString(message, "text");
                break;

            case "tableCaption":
                Caption = GetString(message, "caption");
                break;

            case "beginPressButton":
                CanPress = true;
                break;

            case "endPressButtonByTimeout":
                CanPress = false;
                break;

            case "questionType":
                TypeName = OptionLists.GetName(OptionLists.QuestionTypes, GetString(message, "questionType")).ToUpper(CultureInfo.CurrentUICulture);
                TypeHint = GetTypeHint(GetString(message, "questionType"));
                break;

            case "answerOptionsLayout":
                TypeName = null;
                Options = [.. (message["typeNames"] as JsonArray ?? []).Select(type => new TableOption("", new TableItem(type?.GetValue<string>() ?? "", ""), TableOptionState.Normal))];
                break;

            case "answerOption":
                ReplaceOption(
                    GetInt(message, "index"),
                    option => new TableOption(GetString(message, "label"), new TableItem(GetString(message, "contentType"), GetString(message, "contentValue")), option.State));
                break;

            case "contentState":
                ReplaceOption(GetInt(message, "layoutId") - 1, option => option with { State = (TableOptionState)GetInt(message, "itemState") });
                break;

            case "rightAnswer":
            case "rightAnswerStart":
                ShowRightAnswer(GetString(message, "answer"));
                break;

            case "questionEnd":
                _content = [];
                _appendedText = "";
                _audio = "";
                Options = [];
                TypeName = null;
                break;

            default:
                return;
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); // All properties
    }

    private void ApplyContent(JsonObject message)
    {
        TypeName = null;
        var items = (message["content"] as JsonArray ?? []).OfType<JsonObject>().Select(item => new TableItem(GetString(item, "type"), GetString(item, "value"))).ToArray();

        if (GetString(message, "placement") == ContentPlacements.Background)
        {
            _audio = items.FirstOrDefault()?.Value ?? "";
            return;
        }

        _content = [];
        var media = new List<TableItem>();

        void addMedia()
        {
            if (media.Count > 0)
            {
                _content.Add(new TableGroup([.. media], MediaWeight * GetRowCount(media.Count)));
                media.Clear();
            }
        }

        foreach (var item in items)
        {
            if (item.Type == ContentTypes.Text)
            {
                addMedia();
                _content.Add(CreateTextGroup(item.Value));
            }
            else
            {
                media.Add(item);
            }
        }

        addMedia();
    }

    private void ShowRightAnswer(string answer)
    {
        TypeName = null;
        _audio = "";

        if (Options.Count > 0)
        {
            Options = [.. Options.Select(option => option.Label == answer ? option with { State = TableOptionState.Right } : option)];
            return;
        }

        Caption = ViewModel.Properties.Resources.RightAnswer;
        _appendedText = answer;

        if (answer.Length > 0)
        {
            _content = [];
        }
    }

    private void ReplaceOption(int index, Func<TableOption, TableOption> update)
    {
        if (index >= 0 && index < Options.Count)
        {
            Options = [.. Options.Select((option, i) => i == index ? update(option) : option)];
        }
    }

    private static TableGroup CreateTextGroup(string text) => new([new TableItem(ContentTypes.Text, text)], Math.Clamp(text.Length / 80.0, 1, 5));

    /// <summary>
    /// Gets the number of rows which gives the largest pictures on a wide screen.
    /// </summary>
    internal static int GetRowCount(int itemCount)
    {
        var (bestCount, bestSize) = (1, 0.0);

        for (var rows = 1; rows <= itemCount; rows++)
        {
            var columns = (itemCount + rows - 1) / rows;
            var size = Math.Min(9.0 / rows, 16.0 / columns);

            if (size > bestSize)
            {
                (bestCount, bestSize) = (rows, size);
            }
        }

        return bestCount;
    }

    private static string? GetTypeHint(string type) => type switch
    {
        QuestionTypes.Simple => Resources.QuestionTypeSimpleHint,
        QuestionTypes.Stake => Resources.QuestionTypeStakeHint,
        QuestionTypes.StakeAll => Resources.QuestionTypeStakeAllHint,
        QuestionTypes.Secret => Resources.QuestionTypeSecretHint,
        QuestionTypes.SecretPublicPrice => Resources.QuestionTypeSecretPublicPriceHint,
        QuestionTypes.SecretNoQuestion => Resources.QuestionTypeSecretNoQuestionHint,
        QuestionTypes.NoRisk => Resources.QuestionTypeNoRiskHint,
        QuestionTypes.ForAll => Resources.QuestionTypeForAllHint,
        _ => null
    };

    private static string GetString(JsonObject node, string name) => node[name]?.GetValue<string>() ?? "";

    private static int GetInt(JsonObject node, string name) => node[name]?.GetValue<int>() ?? -1;
}
