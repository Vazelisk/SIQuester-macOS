using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using SIQuester.ViewModel.Services;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// The first step of the import: the text, its file with the encoding and the order of prices.
/// </summary>
public sealed partial class SourceTextModel : ModelViewBase
{
    private const string Utf8 = "utf-8";
    private const string Utf16 = "utf-16";
    private const string WindowsCyrillic = "windows-1251";

    private readonly ImportTextViewModel _viewModel;

    /// <summary>
    /// Decisions of the user about numbers which break the order, by positions of the numbers.
    /// </summary>
    private Dictionary<int, NumberDecision> _decisions = [];

    private NumberingProblem? _problem;
    private string _text;
    private string _fileText = "";
    private string? _fileName;
    private string? _message;

    internal SourceTextModel(ImportTextViewModel viewModel)
    {
        _viewModel = viewModel;
        _text = Normalize(viewModel.Text);

        viewModel.PropertyChanged += ViewModel_PropertyChanged;

        if (viewModel.State == ImportTextViewModel.UIState.ImportFile)
        {
            LoadFile();
        }
    }

    /// <summary>
    /// Raised when the text has been replaced with the content of a file.
    /// </summary>
    internal event Action? FileLoaded;

    /// <summary>
    /// Raised when the text has been divided into questions.
    /// </summary>
    internal event Action<SplitResult>? Divided;

    /// <summary>
    /// Text to import.
    /// </summary>
    public string Text
    {
        get => _text;
        set
        {
            value ??= "";

            if (_text != value)
            {
                _decisions = MoveDecisions(_decisions, _text, value);
                _text = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanStart));
            }
        }
    }

    public bool CanStart => !string.IsNullOrWhiteSpace(_text);

    /// <summary>
    /// Message about a problem of the text.
    /// </summary>
    public string? Message
    {
        get => _message;
        private set
        {
            _message = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Number which breaks the order of prices.
    /// </summary>
    internal NumberingProblem? Problem
    {
        get => _problem;
        private set
        {
            _problem = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasProblem));
        }
    }

    public bool HasProblem => _problem != null;

    #region File

    /// <summary>
    /// Name of the opened file. Null when the text has been typed or pasted.
    /// </summary>
    public string? FileName
    {
        get => _fileName;
        private set
        {
            _fileName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasFile));
        }
    }

    public bool HasFile => _fileName != null;

    /// <summary>
    /// Encodings of text files. Files with a byte order mark are read correctly with any of them.
    /// </summary>
    public IReadOnlyDictionary<string, string> Encodings { get; } = new Dictionary<string, string>
    {
        [Utf8] = "UTF-8",
        [WindowsCyrillic] = Loc.T("Windows-1251 (кириллица)", "Windows-1251 (Cyrillic)"),
        ["x-mac-cyrillic"] = Loc.T("Mac (кириллица)", "Mac (Cyrillic)"),
        [Utf16] = "UTF-16",
    };

    /// <summary>
    /// Encoding of the opened file.
    /// </summary>
    public string EncodingName
    {
        get => _viewModel.TextEncoding.WebName;
        set
        {
            if (value == null || value == EncodingName)
            {
                return;
            }

            if (ConfirmReplacement(_text))
            {
                try
                {
                    SetEncoding(value);
                    ShowFileText();
                }
                catch (Exception exc)
                {
                    MainViewModel.ShowError(exc);
                }
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Asks the user for a text file.
    /// </summary>
    public void SelectFile()
    {
        if (PlatformManager.Instance.ShowImportUI("txt", Resources.TxtFilesFilter) is { } path)
        {
            OpenFile(path, _text);
        }
    }

    /// <summary>
    /// Replaces the text with the content of the file.
    /// </summary>
    /// <param name="path">File path.</param>
    /// <param name="currentText">Text which is going to be lost.</param>
    internal void OpenFile(string path, string currentText)
    {
        if (!ConfirmReplacement(currentText))
        {
            return;
        }

        try
        {
            _viewModel.Import(new FileTextSource(path));
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// The text does not belong to the file any more: another one has been pasted.
    /// </summary>
    public void ForgetFile()
    {
        FileName = null;
        ClearMessages();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportTextViewModel.State) && _viewModel.State == ImportTextViewModel.UIState.ImportFile)
        {
            LoadFile();
        }
    }

    private void LoadFile()
    {
        FileName = _viewModel.FileName;

        if (HasFile)
        {
            DetectEncoding();
        }

        ShowFileText();
        _viewModel.ApproveImport.Execute(null);
        OnPropertyChanged(nameof(EncodingName));
        FileLoaded?.Invoke();
    }

    /// <summary>
    /// Finds the encoding of the file. Usually it is UTF-8; texts in other encodings contain characters which are not possible in it.
    /// </summary>
    private void DetectEncoding()
    {
        var previous = EncodingName;
        SetEncoding(Utf8);

        if (_viewModel.ImportText.Contains('\0'))
        {
            SetEncoding(Utf16);
        }
        else if (_viewModel.ImportText.Contains('\uFFFD'))
        {
            // The encoding selected for the previous file is probably suitable for this one too
            SetEncoding(previous is Utf8 or Utf16 ? WindowsCyrillic : previous);
        }
    }

    /// <summary>
    /// Changes the encoding. The file is read again.
    /// </summary>
    private void SetEncoding(string name) => _viewModel.TextEncoding = Encoding.GetEncoding(name);

    private void ShowFileText()
    {
        var isText = IsText(_viewModel.ImportText);
        _fileText = isText ? Normalize(_viewModel.ImportText) : "";
        Text = _fileText;
        ClearMessages();

        if (!isText)
        {
            Message = Loc.T(
                "Содержимое файла не похоже на текст. Если это документ Word или PDF, откройте его в своей программе, скопируйте текст и вставьте сюда. Если это текстовый файл, выберите другую кодировку",
                "The content of the file does not look like a text. If it is a Word document or a PDF, open it in its application, copy the text and paste it here. If it is a text file, select another encoding");
        }
    }

    /// <summary>
    /// Recognizes documents, archives and pictures: they contain many characters which do not exist in texts.
    /// A text field needs minutes to show them, and the application does not respond all this time.
    /// </summary>
    internal static bool IsText(string text)
    {
        var sample = text.AsSpan(0, Math.Min(text.Length, 20000));
        var wrongCount = 0;

        foreach (var character in sample)
        {
            wrongCount += IsWrong(character) ? 1 : 0;
        }

        return wrongCount <= sample.Length / 50;

        static bool IsWrong(char character) => char.GetUnicodeCategory(character) switch
        {
            UnicodeCategory.Control => !char.IsWhiteSpace(character),
            UnicodeCategory.PrivateUse => character is < '\uF000' or > '\uF0FF', // Bullets of lists copied from Word and PDF are there
            UnicodeCategory.OtherNotAssigned => true,
            _ => false,
        };
    }

    /// <summary>
    /// Asks for a confirmation if the work of the user is going to be lost.
    /// </summary>
    private bool ConfirmReplacement(string currentText) =>
        string.IsNullOrWhiteSpace(currentText)
        || currentText == _fileText
        || PlatformManager.Instance.Confirm(Loc.T(
            "Заменить текст содержимым файла? Внесённые изменения пропадут",
            "Replace the text with the content of the file? Your changes will be lost"));

    /// <summary>
    /// Makes texts from different programs similar: line breaks of all systems and word processors become the same,
    /// invisible characters of web pages and marks of Markdown ("**100.**", "## Кино") are removed.
    /// </summary>
    private static string Normalize(string text) =>
        MarkdownPattern().Replace(TextCleaner.Clean(text), "${content}");

    [GeneratedRegex(@"(?<![\w*])\*\*(?=\S)(?<content>[^*\n]*\S)\*\*(?![\w*])|^\#{1,6}[^\S\n]+(?<content>)", RegexOptions.Multiline)]
    private static partial Regex MarkdownPattern();

    #endregion

    #region Division

    /// <summary>
    /// Divides the text into questions. When it is not possible, explains the problem.
    /// </summary>
    public void Start()
    {
        Text = Normalize(_text);
        ClearMessages();

        if (!CanStart)
        {
            return;
        }

        var result = TextSplitter.Split(_text, _decisions);

        if (result.Problem != null)
        {
            Message = $"{Resources.SplittingError}. {ReadingProblem.Describe(result.Problem, _text)}";
            Problem = result.Problem;
        }
        else if (result.HasQuestions)
        {
            Divided?.Invoke(result);
        }
        else
        {
            Message = Loc.T(
                "Вопросы не найдены. Каждый вопрос должен начинаться с новой строки и со стоимости (100, 200, 300…) или с номера (1, 2, 3…)",
                "No questions are found. Every question must begin with a new line and a price (100, 200, 300…) or a number (1, 2, 3…)");
        }
    }

    /// <summary>
    /// Continues with the number which breaks the order.
    /// </summary>
    /// <param name="isPrice">Is the number a price. Otherwise it is a part of a text.</param>
    public void AcceptNumber(bool isPrice)
    {
        if (_problem != null)
        {
            _decisions[_problem.Position] = isPrice ? NumberDecision.Price : NumberDecision.Text;
            Start();
        }
    }

    private void ClearMessages()
    {
        Message = null;
        Problem = null;
    }

    /// <summary>
    /// Corrects positions of numbers after a change of the text.
    /// </summary>
    private static Dictionary<int, NumberDecision> MoveDecisions(Dictionary<int, NumberDecision> decisions, string oldText, string newText)
    {
        if (decisions.Count == 0)
        {
            return decisions;
        }

        var start = oldText.AsSpan().CommonPrefixLength(newText);
        var end = 0;
        var maximum = Math.Min(oldText.Length, newText.Length) - start;

        while (end < maximum && oldText[^(end + 1)] == newText[^(end + 1)])
        {
            end++;
        }

        return decisions
            .Where(item => item.Key < start || item.Key >= oldText.Length - end)
            .ToDictionary(item => item.Key < start ? item.Key : item.Key + newText.Length - oldText.Length, item => item.Value);
    }

    #endregion

    protected override void Dispose(bool disposing)
    {
        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        base.Dispose(disposing);
    }
}
