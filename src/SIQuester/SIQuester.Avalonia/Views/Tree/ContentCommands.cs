using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.PlatformSpecific;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Adds media to questions which are not opened for editing and to themes.
/// </summary>
/// <remarks>
/// A question gets everything to the end of its content. A theme gets a separate question for every file, its blank questions are filled first.
/// Every operation is a single undo step and activates the changed question.
/// </remarks>
internal static class ContentCommands
{
    /// <summary>
    /// Number of problems listed in a message.
    /// </summary>
    private const int MaxProblems = 10;

    /// <summary>
    /// Can media be added to the node. A question which is empty on purpose becomes a usual one.
    /// </summary>
    public static bool CanContainMedia(IItemViewModel? node) =>
        node is ThemeViewModel || (node is QuestionViewModel question && (IsEmpty(question) || NodeCommands.GetBody(question) != null));

    private static bool IsEmpty(QuestionViewModel question) => question.Model.Price == Question.InvalidPrice;

    /// <summary>
    /// Adds files and folders from disk to the question or to the theme. Everything that cannot be added is reported in a single message.
    /// </summary>
    public static void Import(IReadOnlyList<string> files, IItemViewModel target)
    {
        if (PackageItemMover.GetDocument(target) is not { } document)
        {
            return;
        }

        var problems = new List<string>();
        QuestionViewModel? changed = null;

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            foreach (var file in MediaFiles.Collect(files))
            {
                if (MediaFiles.GetStorageName(file) is not { } storageName)
                {
                    problems.Add($"{Loc.T("Файл не поддерживается", "Unsupported file")}: {Path.GetFileName(file)}");
                    continue;
                }

                try
                {
                    var question = AddReference(target, MediaFiles.Add(document.GetCollection(storageName), file));

                    if (AppSettings.Default.SetRightAnswerFromFileName)
                    {
                        question.TryAddRightAnswerFromFileName(Path.GetFileName(file));
                    }

                    changed ??= question;
                }
                catch (Exception exc)
                {
                    problems.Add(exc.GetDescription());
                }
            }

            if (changed != null)
            {
                change.Commit();
            }
        }

        if (changed != null)
        {
            NodeCommands.Show(document, changed);
        }

        if (problems.Count > 0)
        {
            var hidden = problems.Count - MaxProblems;

            PlatformManager.Instance.ShowExclamationMessage(
                string.Join(Environment.NewLine, problems.Take(MaxProblems))
                + (hidden > 0 ? $"{Environment.NewLine}{Loc.T("и ещё", "and more:")} {hidden}" : ""));
        }
    }

    /// <summary>
    /// Adds a file of this or another package to the question or to the theme.
    /// </summary>
    public static void Add(MediaItemViewModel media, IItemViewModel target)
    {
        if (PackageItemMover.GetDocument(target) is { } document)
        {
            QuestionViewModel? question = null;
            UseFile(document, media, file => question = AddReference(target, file));
            NodeCommands.Show(document, question!);
        }
    }

    /// <summary>
    /// Executes the action with a file of the package as a single undo step. A file of another package is copied to this one, but not twice.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist any more.</exception>
    public static void UseFile(QDocument document, MediaItemViewModel file, Action<MediaItemViewModel> action)
    {
        var storage = document.GetCollection(file.Type);
        IMedia? source = null;

        if (!storage.Files.Contains(file))
        {
            // The file can be not unpacked yet. It must be waited for before the undo group is opened
            source = SyncRunner.Run(() => file.LoadMediaAsync().AsTask());

            if (source == null || !File.Exists(source.Uri))
            {
                throw new FileNotFoundException(string.Format(VmResources.ObjectNotFound, file.Name), file.Name);
            }
        }

        using var change = document.OperationsManager.BeginComplexChange();

        if (source != null)
        {
            file = storage.Files.FirstOrDefault(item => item.Name == file.Name && storage.GetLength(item.Name) == source.StreamLength)
                ?? storage.AddFile(source.Uri, file.Name);
        }

        action(file);
        change.Commit();
    }

    /// <summary>
    /// Adds the file to the end of the question, or to a blank question of the theme. When there is none, a question is created.
    /// </summary>
    private static QuestionViewModel AddReference(IItemViewModel target, MediaItemViewModel file)
    {
        var question = target as QuestionViewModel ?? GetBlankQuestion((ThemeViewModel)target);
        var body = GetUsualBody(question);
        ContentOperations.AddPackageFiles(body, body.Count, [file]);
        return question;
    }

    private static ContentItemsViewModel GetUsualBody(QuestionViewModel question)
    {
        if (IsEmpty(question))
        {
            question.SwitchEmpty.Execute(null);
        }

        return NodeCommands.GetBody(question) ?? throw new InvalidOperationException("The question cannot contain media");
    }

    private static QuestionViewModel GetBlankQuestion(ThemeViewModel theme)
    {
        var question = theme.Questions.FirstOrDefault(item => NodeCommands.GetBody(item) is { Count: 1 } body && ContentOperations.IsBlank(body[0]));

        if (question == null)
        {
            question = new QuestionViewModel(PackageItemsHelper.CreateQuestion(theme.DetectNextQuestionPrice(theme.OwnerRound!)));
            theme.Questions.Add(question);
        }

        return question;
    }

    /// <summary>
    /// Moves or copies content items of this or another package to the end of the question.
    /// </summary>
    public static void Transfer(IReadOnlyList<ContentItemViewModel> items, QuestionViewModel question, bool isCopy)
    {
        if (PackageItemMover.GetDocument(question) is not { } document)
        {
            return;
        }

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            var body = GetUsualBody(question);
            ContentOperations.Transfer(items, body, body.Count, isCopy);
            change.Commit();
        }

        NodeCommands.Show(document, question);
    }
}
