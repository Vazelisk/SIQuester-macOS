using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Defines what a table column contains.
/// </summary>
internal enum TableColumnKind
{
    Ignore,
    Number,
    RoundNumber,
    Round,
    RoundType,
    ThemeNumber,
    Theme,
    Price,
    QuestionType,
    Question,
    Files,
    Image,
    Audio,
    Video,
    Duration,
    Option,
    Answer,
    WrongAnswers,
    AnswerType,
    Deviation,
    AnswerContent,
    AnswerTime,
    SecretTheme,
    SecretPrice,
    SelectionMode,
    Author,
    Source,
    Comment,
    ShowmanComment,
    Parameters,
}

/// <summary>
/// Describes a kind of a table column.
/// </summary>
/// <param name="Kind">Column kind.</param>
/// <param name="Ru">Russian header.</param>
/// <param name="En">English header.</param>
/// <param name="Synonyms">Other headers in lower case that can be met in tables.</param>
internal sealed record TableColumn(TableColumnKind Kind, string Ru, string En, params string[] Synonyms)
{
    /// <summary>
    /// Header in the interface language.
    /// </summary>
    public string Title => Loc.T(Ru, En);

    /// <summary>
    /// All kinds in the order in which they are written.
    /// </summary>
    public static IReadOnlyList<TableColumn> All { get; } =
    [
        new(TableColumnKind.RoundNumber, "№ раунда", "Round number", "номер раунда", "round no"),
        new(TableColumnKind.Round, "Раунд", "Round", "раунды", "название раунда", "имя раунда", "тур", "rounds", "round name"),
        new(TableColumnKind.RoundType, "Тип раунда", "Round type"),
        new(TableColumnKind.ThemeNumber, "№ темы", "Theme number", "номер темы", "theme no"),
        new(TableColumnKind.Theme, "Тема", "Theme", "темы", "название темы", "имя темы", "категория", "рубрика", "themes", "topic", "category", "theme name"),
        new(TableColumnKind.Number, "№", "No.", "номер", "номер вопроса", "№ вопроса", "№ п п", "п п", "n", "no", "number", "question number", "question no", "nr"),
        new(TableColumnKind.Price, "Цена", "Price", "цены", "стоимость", "цена вопроса", "стоимость вопроса", "номинал", "очки", "баллы", "cost", "value", "points", "score"),
        new(TableColumnKind.QuestionType, "Тип", "Type", "тип вопроса", "вид вопроса", "question type"),
        new(TableColumnKind.Question, "Вопрос", "Question", "вопросы", "текст вопроса", "текст", "задание", "формулировка", "содержание", "questions", "question text", "text", "task"),
        new(TableColumnKind.Files, "Файлы", "Files", "файл", "медиа", "медиафайлы", "медиа файлы", "медиафайл", "имя файла", "имена файлов", "file", "media", "media files", "file name", "file names"),
        new(TableColumnKind.Image, "Картинка", "Image", "картинки", "изображение", "изображения", "кадр", "кадры", "фото", "скриншот", "images", "picture", "pictures", "photo", "photos", "frame", "frames"),
        new(TableColumnKind.Audio, "Аудио", "Audio", "звук", "музыка", "песня", "мелодия", "sound", "music", "song"),
        new(TableColumnKind.Video, "Видео", "Video", "ролик", "клип", "clip"),
        new(TableColumnKind.Duration, "Длительность", "Duration", "длительность показа", "длительность кадра", "время показа", "секунды", "секунд на кадр", "секунд", "seconds", "seconds per frame", "display time"),
        new(TableColumnKind.Option, "Вариант", "Option", "варианты", "варианты ответа", "варианты ответов", "вариант ответа", "options", "choice", "choices", "answer option", "answer options"),
        new(
            TableColumnKind.Answer,
            "Ответ",
            "Answer",
            "ответы", "правильный ответ", "правильные ответы", "верный ответ", "верные ответы",
            "название", "русское название", "английское название", "оригинальное название", "название фильма", "фильм", "оригинал",
            "название рус", "название англ", "название на русском", "название на английском", "на русском", "на английском", "по русски", "по английски", "русский", "английский", "рус", "англ",
            "answers", "right answer", "right answers", "correct answer", "correct answers",
            "title", "movie", "film", "russian title", "english title", "original title", "original", "russian", "english"),
        new(TableColumnKind.WrongAnswers, "Неверные ответы", "Wrong answers", "неверный ответ", "неправильные ответы", "неправильный ответ", "ложные ответы", "wrong answer", "incorrect answers", "incorrect answer"),
        new(TableColumnKind.AnswerType, "Тип ответа", "Answer type", "вид ответа"),
        new(TableColumnKind.Deviation, "Отклонение", "Deviation", "допустимое отклонение", "погрешность", "tolerance"),
        new(
            TableColumnKind.AnswerContent,
            "Показ ответа",
            "Answer display",
            "картинка ответа", "картинка к ответу", "изображение ответа", "медиа ответа", "файл ответа", "файлы ответа", "постер", "обложка",
            "answer media", "answer picture", "answer image", "answer file", "answer content", "poster", "cover"),
        new(TableColumnKind.AnswerTime, "Время на ответ", "Answer time", "время ответа", "секунд на ответ", "время", "time to answer", "time"),
        new(TableColumnKind.SecretTheme, "Тема секрета", "Secret theme", "тема кота"),
        new(TableColumnKind.SecretPrice, "Стоимость секрета", "Secret price", "цена секрета", "стоимость кота"),
        new(TableColumnKind.SelectionMode, "Кому передать", "Give to", "режим передачи", "selection mode"),
        new(TableColumnKind.Author, "Автор", "Author", "авторы", "authors"),
        new(TableColumnKind.Source, "Источник", "Source", "источники", "ссылка", "sources", "link"),
        new(TableColumnKind.Comment, "Комментарий", "Comment", "комментарии", "примечание", "примечания", "пояснение", "комментарий к ответу", "comments", "note", "notes"),
        new(TableColumnKind.ShowmanComment, "Комментарий ведущему", "Showman comment", "комментарии ведущему", "для ведущего", "ведущему", "showman comments", "host comment"),
        new(TableColumnKind.Parameters, "Прочие параметры", "Other parameters", "параметры", "parameters"),
    ];

    /// <summary>
    /// Kinds that can be used in a list of answers.
    /// </summary>
    public static IReadOnlyList<TableColumnKind> AnswerListKinds { get; } =
    [
        TableColumnKind.Number,
        TableColumnKind.Answer,
        TableColumnKind.WrongAnswers,
        TableColumnKind.Question,
        TableColumnKind.Round,
        TableColumnKind.Theme,
        TableColumnKind.Price,
        TableColumnKind.Comment,
        TableColumnKind.Source,
        TableColumnKind.Author,
    ];

    /// <summary>
    /// Gets a header of the column in the interface language.
    /// </summary>
    public static string GetTitle(TableColumnKind kind) =>
        All.FirstOrDefault(column => column.Kind == kind)?.Title ?? Loc.T("Не использовать", "Do not use");
}
