using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using System.Text;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Creates texts for results of the package check.
/// </summary>
internal static class ReportText
{
    public static string GetTitle(Severity severity) => severity switch
    {
        Severity.Error => Loc.T("Ошибки", "Errors"),
        Severity.Warning => Loc.T("Предупреждения", "Warnings"),
        _ => Loc.T("Сведения", "Information")
    };

    /// <summary>
    /// Gets a title of the package part to which the finding belongs.
    /// </summary>
    public static string GetGroup(Finding finding) => finding.Area switch
    {
        FindingArea.File => Loc.T("Файл пакета", "Package file"),
        FindingArea.Media => Loc.T("Медиафайлы", "Media files"),
        FindingArea.Spelling => Loc.T("Правописание", "Spelling"),
        _ => finding.Group
    };

    /// <summary>
    /// Explains what the automatic correction does.
    /// </summary>
    public static string GetFixHint(FindingFix fix)
    {
        var name = (fix.Target as SnapshotFile)?.Name;

        return fix.Kind switch
        {
            FixKind.CorrectReference => Loc.T($"Записать в ссылку имя {fix.Argument}", $"Write name {fix.Argument} to the reference"),
            FixKind.RemoveFile => Loc.T($"Удалить {name} из пакета", $"Remove {name} from the package"),
            FixKind.MergeFile => Loc.T(
                $"Использовать везде {(fix.Argument as SnapshotFile)?.Name}, а {name} удалить",
                $"Use {(fix.Argument as SnapshotFile)?.Name} everywhere and remove {name}"),
            FixKind.RenameFile => Loc.T($"Переименовать в {fix.Argument} и поправить ссылки", $"Rename to {fix.Argument} and update references"),
            FixKind.SetPlacement => Loc.T("Указать размещение, которое поддерживает игра", "Set the placement supported by the game"),
            FixKind.SortOptions => Loc.T("Расположить варианты по порядку букв", "Put options into the order of their labels"),
            FixKind.RemoveEmptyAnswers => Loc.T("Удалить пустые ответы", "Remove empty answers"),
            FixKind.RemoveComplexAnswer => Loc.T("Удалить пустой сложный ответ", "Remove the empty complex answer"),
            _ => Loc.T("Создать идентификатор", "Create an identifier")
        };
    }

    /// <summary>
    /// Gets a short conclusion.
    /// </summary>
    public static string GetConclusion(IReadOnlyCollection<Finding> findings)
    {
        var errors = findings.Count(finding => finding.Severity == Severity.Error);
        var warnings = findings.Count(finding => finding.Severity == Severity.Warning);

        if (errors > 0)
        {
            return Loc.T(
                $"{Loc.Plural(errors, "Найдена", "Найдено", "Найдено")} {errors} {Loc.Plural(errors, "ошибка", "ошибки", "ошибок")}: исправьте {Loc.Plural(errors, "её", "их", "их")} перед игрой",
                $"{errors} {(errors == 1 ? "error is" : "errors are")} found: correct them before the game");
        }

        if (warnings > 0)
        {
            return Loc.T(
                $"Ошибок нет. Посмотрите {warnings} {Loc.Plural(warnings, "предупреждение", "предупреждения", "предупреждений")}",
                $"There are no errors. Look at {warnings} {(warnings == 1 ? "warning" : "warnings")}");
        }

        if (findings.Any(finding => finding.IsFixedBySaving))
        {
            return Loc.T("Ошибок нет. Сохраните пакет, и он будет готов к игре", "There are no errors. Save the package, and it will be ready to play");
        }

        return findings.Count > 0
            ? Loc.T("Ошибок и предупреждений нет: пакет готов к игре", "There are no errors and warnings: the package is ready to play")
            : Loc.T("Замечаний нет: пакет готов к игре", "There are no remarks: the package is ready to play");
    }

    /// <summary>
    /// Formats time: "1 ч 13 мин", "5 мин", "40 с".
    /// </summary>
    public static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.FromMinutes(1))
        {
            return Loc.T($"{time.TotalSeconds:0} с", $"{time.TotalSeconds:0} s");
        }

        var minutes = (int)Math.Round(time.TotalMinutes);
        var (hours, rest) = (minutes / 60, minutes % 60);

        return hours == 0
            ? Loc.T($"{rest} мин", $"{rest} min")
            : rest == 0
                ? Loc.T($"{hours} ч", $"{hours} h")
                : Loc.T($"{hours} ч {rest} мин", $"{hours} h {rest} min");
    }

    /// <summary>
    /// Creates a text of the whole report.
    /// </summary>
    public static string Create(ValidationReport report)
    {
        var result = new StringBuilder();
        result.AppendLine($"{Loc.T("Проверка пакета", "Package check")}: {report.PackageName}");
        result.AppendLine(GetConclusion(report.Findings));

        if (report.Totals is { } totals)
        {
            result.AppendLine();
            result.AppendLine($"{Loc.T("Раундов", "Rounds")}: {totals.Rounds}");
            result.AppendLine($"{Loc.T("Тем", "Themes")}: {totals.Themes}");
            result.AppendLine($"{Loc.T("Вопросов", "Questions")}: {totals.Questions}");
            result.AppendLine($"{Loc.T("Примерное время игры", "Approximate play time")}: {FormatTime(totals.PlayTime)}");
            result.AppendLine($"{Loc.T("Медиафайлы", "Media files")}: {totals.FileCount}, {FileSize.Format(totals.MediaSize)} {Loc.T("из", "of")} {FileSize.Format(totals.SizeLimit)}");
        }

        foreach (var severity in Enum.GetValues<Severity>())
        {
            var findings = report.Findings.Where(finding => finding.Severity == severity).ToArray();

            if (findings.Length == 0)
            {
                continue;
            }

            result.AppendLine();
            result.AppendLine($"{GetTitle(severity)} ({findings.Length})");

            foreach (var finding in findings)
            {
                var place = finding.Place.Length > 0 ? finding.Place : GetGroup(finding);
                result.AppendLine($"[{finding.RuleId}] {place}: {finding.Message}{(finding.Details == null ? "" : $" ({finding.Details})")}");
            }
        }

        return result.ToString();
    }
}
