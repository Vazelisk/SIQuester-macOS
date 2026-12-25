using SIPackages;
using SIPackages.Exceptions;
using SIQuester.Mac.Helpers;
using System.Xml;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.Loading;

/// <summary>
/// Reason why a package cannot be opened.
/// </summary>
/// <param name="Text">Explanation and advice for the user.</param>
/// <param name="HasDetails">Does the original message contain something new: the place of an error or an unknown problem.</param>
internal sealed record LoadingProblem(string Text, bool HasDetails = false)
{
    /// <summary>
    /// Problem of a package from an online library. The original message explains what is wrong with the connection.
    /// </summary>
    public static LoadingProblem Download { get; } = new(Loc.T("Пакет не удалось загрузить", "The package cannot be downloaded"), true);

    /// <summary>
    /// Reads the file again and explains the problem.
    /// </summary>
    public static LoadingProblem Find(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);

            if (stream.Length == 0)
            {
                return new(Loc.T("Файл пуст. Возможно, он не был до конца скачан или скопирован", "The file is empty. Perhaps it has not been completely downloaded or copied"));
            }

            using var document = SIDocument.Load(stream);

            return new(Loc.T("Сейчас файл читается без ошибок. Попробуйте открыть его ещё раз", "The file can be read now. Try to open it again"), true);
        }
        catch (Exception exc)
        {
            return Create(exc);
        }
    }

    private static LoadingProblem Create(Exception exc) => exc switch
    {
        FileNotFoundException or DirectoryNotFoundException => new(Loc.T(
            "Файл не найден. Возможно, он перемещён, переименован или удалён, или отключён диск, на котором он хранился",
            "The file is not found. Perhaps it has been moved, renamed or deleted, or its disk is not connected")),
        UnauthorizedAccessException => new(Loc.T(
            "Нет доступа к файлу. Проверьте права на файл, а также разрешения программы: Системные настройки → Конфиденциальность и безопасность → Файлы и папки",
            "Access to the file is denied. Check permissions of the file and of the application: System Settings → Privacy & Security → Files and Folders")),
        UnsupportedPackageVersionException version => new(string.Format(Resources.UnsupportedVersion, version.ActualVersion, version.MaximumSupportedVersion)),
        InvalidDataException => new(Loc.T(
            "Это не пакет вопросов, или файл повреждён. Если пакет был скачан, попробуйте скачать его ещё раз",
            "This is not a question package, or the file is damaged. If the package was downloaded, try to download it again")),
        XmlException => new(
            Loc.T(
                "Текст пакета повреждён: файл content.xml внутри него нельзя прочитать. Остальные файлы можно извлечь архиватором, открыв пакет как ZIP-архив",
                "The package text is damaged: content.xml inside it cannot be read. Other files can be extracted by opening the package as a ZIP archive"),
            true),
        IOException => new(
            Loc.T(
                "Файл нельзя прочитать: он занят другой программой, или диск недоступен",
                "The file cannot be read: it is used by another application, or the disk is not available"),
            true),
        _ => new(Loc.T("Пакет не удалось прочитать", "The package cannot be read"), true),
    };
}
