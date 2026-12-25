using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Performs safe automatic corrections of the package.
/// </summary>
/// <remarks>
/// The document could be changed after the check, so every correction makes sure that the problem still exists.
/// </remarks>
internal static class PackageFixer
{
    /// <summary>
    /// Corrects the problems. The whole operation is a single undo step.
    /// </summary>
    /// <param name="document">Checked document.</param>
    /// <param name="snapshot">Package copy which has been checked.</param>
    /// <param name="findings">Problems to correct. Those without a correction are ignored.</param>
    /// <returns>Number of corrected problems.</returns>
    public static int Fix(QDocument document, PackageSnapshot snapshot, IEnumerable<Finding> findings)
    {
        var fixes = findings.Select(finding => finding.Fix).OfType<FindingFix>().Distinct().OrderBy(fix => fix.Kind).ToArray();
        var count = 0;

        using var change = document.OperationsManager.BeginComplexChange();

        foreach (var fix in fixes)
        {
            if (Fix(document, snapshot, fix))
            {
                count++;
            }
        }

        change.Commit();
        return count;
    }

    private static bool Fix(QDocument document, PackageSnapshot snapshot, FindingFix fix)
    {
        return (fix.Kind, snapshot.GetSource(fix.Target)) switch
        {
            (FixKind.CorrectReference, ContentItemViewModel item) => fix is { Target: ContentItem checkedItem, Argument: string name } && CorrectReference(item, checkedItem.Value, name),
            (FixKind.RemoveFile, MediaFile file) => RemoveFile(document, file),
            (FixKind.MergeFile, MediaFile file) => snapshot.GetSource(fix.Argument) is MediaFile original && MergeFile(document, file, original),
            (FixKind.RenameFile, MediaFile file) => fix.Argument is string name && RenameFile(file, name),
            (FixKind.SetPlacement, ContentItemViewModel item) => SetPlacement(item),
            (FixKind.SortOptions, QuestionViewModel question) => SortOptions(question),
            (FixKind.RemoveEmptyAnswers, QuestionViewModel question) => RemoveEmptyAnswers(question),
            (FixKind.RemoveComplexAnswer, QuestionViewModel question) => RemoveComplexAnswer(question),
            (FixKind.CreateId, PackageViewModel package) => CreateId(package),
            _ => false
        };
    }

    /// <summary>
    /// Is the file still in the document and has the same name.
    /// </summary>
    private static bool IsActual(MediaFile file) => file.Storage.Files.Contains(file.Item) && file.Item.Name == file.Name;

    private static bool CorrectReference(ContentItemViewModel item, string oldName, string name)
    {
        if (item.Owner == null || item.Model.Value != oldName)
        {
            return false;
        }

        item.Model.Value = name;
        return true;
    }

    private static bool RemoveFile(QDocument document, MediaFile file)
    {
        if (!IsActual(file) || new MediaUsage(document.Document.Package).IsUsed(file.ContentType, file.Name))
        {
            return false;
        }

        file.Storage.DeleteItem.Execute(file.Item);
        return true;
    }

    private static bool MergeFile(QDocument document, MediaFile duplicate, MediaFile original)
    {
        if (!IsActual(duplicate) || !IsActual(original) || new MediaUsage(document.Document.Package).IsPinned(duplicate.ContentType, duplicate.Name))
        {
            return false;
        }

        MediaEditor.Merge(document, duplicate.Storage, duplicate.Item, original.Item);
        return true;
    }

    private static bool RenameFile(MediaFile file, string newName)
    {
        if (!IsActual(file))
        {
            return false;
        }

        MediaEditor.Rename(file.Storage, file.Item, newName);
        return true;
    }

    private static bool SetPlacement(ContentItemViewModel item)
    {
        var placement = item.Model.Type == ContentTypes.Audio ? ContentPlacements.Background : ContentPlacements.Screen;

        if (item.Owner == null || item.Model.Placement == placement)
        {
            return false;
        }

        item.Model.Placement = placement;
        return true;
    }

    /// <summary>
    /// Every option keeps its label, so the right answer is not changed.
    /// </summary>
    private static bool SortOptions(QuestionViewModel question)
    {
        if (question.AnswerOptions?.GroupValue is not { } options)
        {
            return false;
        }

        var sorted = QuestionRules.SortLabels(options.Select(option => option.Key)).Select(label => options.First(option => option.Key == label)).ToArray();
        var isChanged = false;

        for (var i = 0; i < sorted.Length; i++)
        {
            if (options[i] != sorted[i])
            {
                options[i] = sorted[i];
                isChanged = true;
            }
        }

        return isChanged;
    }

    private static bool RemoveEmptyAnswers(QuestionViewModel question)
    {
        var isChanged = false;

        for (var i = question.Right.Count - 1; i >= 0 && question.Right.Count > 1; i--)
        {
            if (string.IsNullOrWhiteSpace(question.Right[i]))
            {
                question.Right.RemoveAt(i);
                isChanged = true;
            }
        }

        return isChanged;
    }

    private static bool RemoveComplexAnswer(QuestionViewModel question)
    {
        if (!question.Parameters.TryGetValue(QuestionParameterNames.Answer, out var answer)
            || answer.ContentValue?.Any(item => item.Model.Type != ContentTypes.Text || !string.IsNullOrWhiteSpace(item.Model.Value)) == true)
        {
            return false; // It has been filled since the check
        }

        question.Parameters.RemoveAnswer();
        return true;
    }

    private static bool CreateId(PackageViewModel package)
    {
        if (!string.IsNullOrWhiteSpace(package.Model.ID))
        {
            return false;
        }

        var (oldId, newId) = (package.Model.ID, Guid.NewGuid().ToString());
        package.Model.ID = newId;

        // The property does not notify the document about changes
        package.Document.OperationsManager.AddChange(new CustomChange(() => package.Model.ID = oldId, () => package.Model.ID = newId));
        return true;
    }
}
