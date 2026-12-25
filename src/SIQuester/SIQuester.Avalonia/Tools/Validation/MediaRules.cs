using SIPackages;
using SIPackages.Core;
using SIPackages.Models;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Model;
using System.Text;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Rules for content items and media files. Every rule has a stable identifier.
/// </summary>
internal sealed class MediaRules
{
    /// <summary>
    /// The game stops audio and video without a duration after this time.
    /// </summary>
    private static readonly TimeSpan MaxPlayTime = TimeSpan.FromSeconds(120);

    /// <summary>
    /// A longer item is a mistake. For example, a plain number in the markup is a number of days.
    /// </summary>
    private static readonly TimeSpan MaxDuration = TimeSpan.FromHours(1);

    private static readonly PackageLimits Limits = new();

    private readonly PackageSnapshot _snapshot;
    private readonly Dictionary<(string ContentType, string Name), SnapshotFile> _files = [];
    private readonly Dictionary<(string ContentType, string Name), SnapshotFile> _normalizedFiles = [];
    private readonly ILookup<(string ContentType, string Name), SnapshotFile> _similarFiles;

    /// <summary>
    /// Files which are not used now, but will be after the correction of references.
    /// </summary>
    private readonly HashSet<SnapshotFile> _expectedFiles = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<SnapshotFile, TimeSpan?> _durations = [];

    /// <summary>
    /// Problems which are only recommendations become errors when the quality control is on.
    /// </summary>
    private Severity QualitySeverity => _snapshot.Package.HasQualityControl ? Severity.Error : Severity.Warning;

    public MediaRules(PackageSnapshot snapshot)
    {
        _snapshot = snapshot;

        foreach (var file in snapshot.Files)
        {
            _files.TryAdd((file.ContentType, file.Name), file);
            _normalizedFiles.TryAdd((file.ContentType, file.Name.Normalize(NormalizationForm.FormC)), file);
        }

        _similarFiles = snapshot.Files.ToLookup(file => (file.ContentType, GetSimilarName(file.Name)));
    }

    /// <summary>
    /// Gets a name without details which are usually wrong: the letter case, spaces around it and the folder.
    /// </summary>
    private static string GetSimilarName(string name) =>
        name[(name.LastIndexOfAny(['/', '\\']) + 1)..].Trim().Normalize(NormalizationForm.FormC).ToUpperInvariant();

    /// <summary>
    /// Finds the file used by the content item.
    /// </summary>
    public SnapshotFile? FindFile(ContentItem item) => item.IsRef ? _files.GetValueOrDefault((item.Type, item.Value)) : null;

    /// <summary>
    /// Gets the length of an audio or video file.
    /// </summary>
    public TimeSpan? GetDuration(SnapshotFile file)
    {
        if (!_durations.TryGetValue(file, out var duration))
        {
            try
            {
                using var stream = file.Open();
                duration = stream == null ? null : MediaDuration.TryGet(stream, file.Name);
            }
            catch (Exception exc) when (exc is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                duration = null;
            }

            _durations[file] = duration;
        }

        return duration;
    }

    #region Content items

    public IEnumerable<Finding> CheckContent(QuestionContext context) => context.IsEmpty
        ? []
        : context.Content.SelectMany(item => new[]
        {
            CheckFileExists(context, item),
            CheckLink(context, item),
            CheckPlacement(context, item),
            CheckTextReference(context, item),
            CheckText(context, item),
            CheckDuration(context, item)
        }.SelectMany(findings => findings));

    private static bool IsMedia(ContentItem item) => item.Type != ContentTypes.Text;

    /// <summary>
    /// I01: the file does not exist. C09: the file exists, but the reference is written in another form.
    /// </summary>
    private IEnumerable<Finding> CheckFileExists(QuestionContext context, ContentItem item)
    {
        if (!IsMedia(item) || !item.IsRef || CollectionNames.TryGetCollectionName(item.Type) == null || FindFile(item) != null)
        {
            yield break;
        }

        // Letters like "й" can be stored as one character or as two characters
        if (_normalizedFiles.TryGetValue((item.Type, item.Value.Normalize(NormalizationForm.FormC)), out var file))
        {
            yield return context.Find(
                item,
                "C09",
                Severity.Error,
                Loc.T($"Файл {item.Value} записан в архив так, что игра его не найдёт", $"File {item.Value} is written to the archive in such a way that the game will not find it"),
                Loc.T("Имя файла и ссылка на него записаны разными символами Юникода", "The file name and the reference to it are written by different Unicode characters"))
                with
                {
                    Fix = file.Name.IsNormalized(NormalizationForm.FormC)
                        ? new FindingFix(FixKind.CorrectReference, item, file.Name)
                        : new FindingFix(FixKind.RenameFile, file, item.Value.Normalize(NormalizationForm.FormC))
                };

            _expectedFiles.Add(file);
        }
        else if (_files.TryGetValue((item.Type, Uri.UnescapeDataString(item.Value)), out file))
        {
            // Names inside the archive are escaped, and some programs write them to references
            yield return context.Find(
                item,
                "C09",
                Severity.Warning,
                Loc.T($"Редактор не покажет файл {file.Name}: ссылка на него записана необычно", $"The editor does not show file {file.Name}: the reference to it is written in an unusual way"),
                Loc.T($"Сейчас ссылка такая: {item.Value}", $"Now the reference is: {item.Value}"))
                with { Fix = new FindingFix(FixKind.CorrectReference, item, file.Name) };
        }
        else if (_similarFiles[(item.Type, GetSimilarName(item.Value))].Take(2).ToArray() is [var similar])
        {
            yield return context.Find(
                item,
                "C09",
                Severity.Error,
                Loc.T($"Игра не найдёт файл {item.Value}: он называется {similar.Name}", $"The game will not find file {item.Value}: its name is {similar.Name}"),
                Loc.T("Ссылка должна в точности совпадать с именем файла, включая большие и маленькие буквы", "The reference must be exactly the same as the file name, including the letter case"))
                with { Fix = new FindingFix(FixKind.CorrectReference, item, similar.Name) };

            _expectedFiles.Add(similar);
        }
        else
        {
            yield return context.Find(item, "I01", Severity.Error, $"{VmResources.MissingFile} «{item.Value}»");
        }
    }

    /// <summary>
    /// I02: external links.
    /// </summary>
    private IEnumerable<Finding> CheckLink(QuestionContext context, ContentItem item)
    {
        if (!IsMedia(item) || item.IsRef)
        {
            yield break;
        }

        if (!Uri.TryCreate(item.Value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            yield return context.Find(item, "I02", Severity.Error, Loc.T($"Неверная ссылка «{item.Value}»", $"Wrong link \"{item.Value}\""));
        }
        else if (_snapshot.Package.HasQualityControl)
        {
            yield return context.Find(item, "I02", Severity.Error, $"{VmResources.ExternalLinksAreForbidden}: {item.Value}");
        }
        else
        {
            yield return context.Find(
                item,
                "I02",
                Severity.Warning,
                Loc.T($"Внешняя ссылка: {item.Value}", $"External link: {item.Value}"),
                Loc.T(
                    "Файл не хранится в пакете: без интернета или после его удаления вопрос не сыграет",
                    "The file is not stored in the package: the question will not work without the internet or after the file is removed"));
        }
    }

    /// <summary>
    /// I03: the game silently skips items with an unsupported placement.
    /// </summary>
    private static IEnumerable<Finding> CheckPlacement(QuestionContext context, ContentItem item)
    {
        var isValid = item.Type switch
        {
            ContentTypes.Text => item.Placement is ContentPlacements.Screen or ContentPlacements.Replic,
            ContentTypes.Image or ContentTypes.Video or ContentTypes.Html => item.Placement == ContentPlacements.Screen,
            ContentTypes.Audio => item.Placement == ContentPlacements.Background,
            _ => false
        };

        if (isValid)
        {
            yield break;
        }

        var finding = context.Find(
            item,
            "I03",
            Severity.Error,
            item.Type == ContentTypes.Audio
                ? string.Format(VmResources.AudioIsNotOnBackground, item.Value)
                : Loc.T("Игра не покажет этот элемент", "The game will not show this item"),
            item.Type switch
            {
                ContentTypes.Audio => Loc.T("Игра его не проиграет", "The game will not play it"),
                ContentTypes.Text => Loc.T("Текст можно показать на экране или прочитать голосом ведущего", "A text can be shown on the screen or read by the showman"),
                ContentTypes.Image => Loc.T("Изображение можно показать только на экране", "An image can be shown only on the screen"),
                ContentTypes.Video => Loc.T("Видео можно показать только на экране", "A video can be shown only on the screen"),
                ContentTypes.Html => Loc.T("HTML можно показать только на экране", "HTML can be shown only on the screen"),
                _ => Loc.T($"Неизвестный тип содержимого: {item.Type}", $"Unknown content type: {item.Type}")
            });

        // The placement of an unknown content type cannot be corrected
        yield return CollectionNames.TryGetCollectionName(item.Type) != null || item.Type == ContentTypes.Text
            ? finding with { Fix = new FindingFix(FixKind.SetPlacement, item) }
            : finding;
    }

    /// <summary>
    /// I06: a text is marked as a file.
    /// </summary>
    private static IEnumerable<Finding> CheckTextReference(QuestionContext context, ContentItem item)
    {
        if (!IsMedia(item) && item.IsRef)
        {
            yield return context.Find(item, "I06", Severity.Warning, Loc.T("Текст отмечен как файл", "The text is marked as a file"));
        }
    }

    /// <summary>
    /// I07: empty and very long texts.
    /// </summary>
    private static IEnumerable<Finding> CheckText(QuestionContext context, ContentItem item)
    {
        if (item.Value.Length > Limits.ContentValueLength)
        {
            yield return context.Find(
                item,
                "I07",
                Severity.Warning,
                Loc.T($"Слишком длинный текст: {item.Value.Length} символов", $"The text is too long: {item.Value.Length} characters"),
                Loc.T($"Рекомендуется не больше {Limits.ContentValueLength}", $"The recommended maximum is {Limits.ContentValueLength}"));
        }

        // An empty question and an empty option have their own rules
        if (string.IsNullOrWhiteSpace(item.Value)
            && new[] { QuestionParameterNames.Question, QuestionParameterNames.Answer }
                .Select(name => QuestionSummary.GetItems(context.Question, name))
                .Any(items => items.Any(other => ReferenceEquals(other, item)) && items.Any(other => !string.IsNullOrWhiteSpace(other.Value))))
        {
            yield return context.Find(item, "I07", Severity.Warning, Loc.T("Пустой элемент", "The item is empty"));
        }
    }

    /// <summary>
    /// I08: impossible duration, long audio and video.
    /// </summary>
    private IEnumerable<Finding> CheckDuration(QuestionContext context, ContentItem item)
    {
        if (item.Duration < TimeSpan.Zero)
        {
            yield return context.Find(item, "I08", Severity.Warning, Loc.T("Отрицательная длительность", "The duration is negative"));
        }

        if (item.Duration > MaxDuration)
        {
            yield return context.Find(item, "I08", Severity.Warning, Loc.T($"Слишком большая длительность: {item.Duration.TotalHours:0} ч", $"The duration is too long: {item.Duration.TotalHours:0} h"));
        }

        if (item.Type is ContentTypes.Audio or ContentTypes.Video
            && item.Duration == TimeSpan.Zero
            && FindFile(item) is { } file
            && GetDuration(file) is { } duration
            && duration > MaxPlayTime)
        {
            yield return context.Find(
                item,
                "I08",
                Severity.Warning,
                Loc.T("Игра прервёт воспроизведение через 120 секунд", "The game will stop playing after 120 seconds"),
                Loc.T($"Длина файла {item.Value} — {duration:m\\:ss}. Укажите длительность элемента", $"The length of {item.Value} is {duration:m\\:ss}. Set the item duration"));
        }
    }

    #endregion

    #region Files

    public IEnumerable<Finding> CheckFiles(CancellationToken cancellationToken) =>
    [
        .. _snapshot.Files.SelectMany(CheckFormat),
        .. _snapshot.Files.SelectMany(CheckName),
        .. CheckUsage(),
        .. CheckCategories(),
        .. CheckLetterCase(),
        .. CheckDuplicates(cancellationToken)
    ];

    /// <summary>
    /// C12: the content of files which have been added to the opened document after saving. Other files are checked together with the archive.
    /// </summary>
    public IEnumerable<Finding> CheckNewFiles(IReadOnlySet<SnapshotFile> savedFiles)
    {
        var usage = new MediaUsage(_snapshot.Package);

        foreach (var file in _snapshot.Files.Where(file => file.Source != null && !savedFiles.Contains(file) && usage.IsUsed(file.ContentType, file.Name)))
        {
            var data = new MemoryStream();

            try
            {
                using var stream = file.Open();
                stream?.CopyTo(data);
            }
            catch (Exception exc) when (exc is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                continue; // The file is reported when the package is saved
            }

            if (MediaContent.Check(file, data.ToArray()) is { } finding)
            {
                yield return finding;
            }
        }
    }

    private static Finding Find(SnapshotFile file, string ruleId, Severity severity, string message, string? details = null) => new(ruleId, severity, message)
    {
        Details = details,
        Area = FindingArea.Media,
        Element = file.Name,
        Target = file
    };

    /// <summary>
    /// I05: size and extension.
    /// </summary>
    private IEnumerable<Finding> CheckFormat(SnapshotFile file)
    {
        if (Quality.FileExtensions.TryGetValue(file.Category, out var extensions) && Path.GetExtension(file.Name).ToLowerInvariant() is var extension && !extensions.Contains(extension))
        {
            var formats = string.Join(", ", extensions);

            // Without quality control this is only a recommendation: the game plays what the device of the player can play
            yield return Find(file, "I05", QualitySeverity, _snapshot.Package.HasQualityControl
                ? string.Format(VmResources.InvalidFileExtension, file.Name, extension, formats)
                : Loc.T($"{file.Name}: формат {extension} откроется не у всех игроков. Надёжнее: {formats}", $"{file.Name}: not all players can open {extension}. Safer formats: {formats}"));
        }

        // The size is a recommendation which can be turned off in the settings
        if ((AppSettings.Default.CheckFileSize || _snapshot.Package.HasQualityControl)
            && Quality.FileSizeMb.TryGetValue(file.Category, out var limit)
            && file.Length > limit * 1024L * 1024)
        {
            yield return Find(
                file,
                "I05",
                QualitySeverity,
                string.Format(VmResources.InvalidFileSize, file.Name, limit),
                file.Category == CollectionNames.ImagesStorageName
                    ? Loc.T("Используйте «Инструменты» → «Уменьшить размер медиа»", "Use Tools → Reduce media size")
                    : null);
        }
    }

    /// <summary>
    /// I10: names which can fail in the game or on another platform.
    /// </summary>
    private static IEnumerable<Finding> CheckName(SnapshotFile file)
    {
        var hasSafeExtension = MediaNames.HasSafeExtension(file.Name);

        if (hasSafeExtension && MediaNames.IsPortable(file.Name))
        {
            yield break;
        }

        var newName = MediaNames.TryGetPortableName(file.Name, file.Category);

        yield return Find(
            file,
            "I10",
            hasSafeExtension ? Severity.Warning : Severity.Error,
            Loc.T($"Недопустимое имя файла {file.Name}", $"Invalid file name {file.Name}"),
            newName == null
                ? hasSafeExtension ? null : Loc.T("Игра не поймёт тип файла по такому расширению", "The game will not recognize the file type by this extension")
                : Loc.T($"Новое имя: {newName}", $"New name: {newName}"))
            with { Fix = newName == null ? null : new FindingFix(FixKind.RenameFile, file, newName) };
    }

    /// <summary>
    /// I11: files which are not used.
    /// </summary>
    private IEnumerable<Finding> CheckUsage()
    {
        var usage = new MediaUsage(_snapshot.Package);

        foreach (var file in _snapshot.Files)
        {
            // A file with a wrong reference to it has been already reported
            if (!usage.IsUsed(file.ContentType, file.Name) && !usage.IsUsed(file.ContentType, file.Name.Normalize(NormalizationForm.FormC)) && !_expectedFiles.Contains(file))
            {
                yield return Find(file, "I11", Severity.Warning, string.Format(VmResources.UnusedFile, file.Name)) with { Fix = new FindingFix(FixKind.RemoveFile, file) };
            }
        }
    }

    /// <summary>
    /// I11: the same name in several categories.
    /// </summary>
    private IEnumerable<Finding> CheckCategories() => _snapshot.Files
        .GroupBy(file => file.Name)
        .Where(group => group.Select(file => file.Category).Distinct().Skip(1).Any())
        .Select(group => Find(group.First(), "I11", Severity.Warning, string.Format(VmResources.FileInMultipleCategories, group.Key)));

    /// <summary>
    /// I12: names which differ only by the letter case.
    /// </summary>
    private IEnumerable<Finding> CheckLetterCase() => _snapshot.Files
        .GroupBy(file => (file.Category, file.Name.ToUpperInvariant()))
        .Where(group => group.Select(file => file.Name).Distinct().Skip(1).Any())
        .Select(group => (First: group.First(), Second: group.First(file => file.Name != group.First().Name)))
        .Select(pair => Find(
            pair.Second,
            "I12",
            Severity.Warning,
            Loc.T($"Имена {pair.First.Name} и {pair.Second.Name} различаются только регистром", $"Names {pair.First.Name} and {pair.Second.Name} differ only by case"),
            Loc.T("При распаковке на Windows и macOS один файл заменит другой", "One file will replace another one after unpacking on Windows or macOS")));

    /// <summary>
    /// I11: files with equal content.
    /// </summary>
    private IEnumerable<Finding> CheckDuplicates(CancellationToken cancellationToken)
    {
        foreach (var group in FileComparer.FindEqual(_snapshot.Files, file => (file.Category, file.Length), file => file.Open(), cancellationToken))
        {
            foreach (var file in group.Skip(1))
            {
                yield return Find(
                    file,
                    "I11",
                    Severity.Warning,
                    Loc.T($"Файлы {group[0].Name} и {file.Name} одинаковы", $"Files {group[0].Name} and {file.Name} are identical"))
                    with { Fix = new FindingFix(FixKind.MergeFile, file, group[0]) };
            }
        }
    }

    #endregion
}
