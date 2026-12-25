using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts.Host;
using SIQuester.ViewModel.Helpers;
using System.Collections;
using System.Text.Json;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Operations with package nodes which do not exist in the shared view models. Every operation is a single undo step.
/// </summary>
internal static class NodeCommands
{
    /// <summary>
    /// Number of questions in a new theme when they are created automatically.
    /// </summary>
    private const int DefaultQuestionCount = 5;

    /// <summary>
    /// Format of copied nodes, see <see cref="QDocument.Copy" />.
    /// </summary>
    private const string ClipboardFormat = "siqdata";

    /// <summary>
    /// Gets nested nodes: rounds of a package, themes of a round, questions of a theme. Questions have none.
    /// </summary>
    public static IList? GetChildren(IItemViewModel node) => node switch
    {
        PackageViewModel package => package.Rounds,
        RoundViewModel round => round.Themes,
        ThemeViewModel theme => theme.Questions,
        _ => null
    };

    /// <summary>
    /// Gets a short text which identifies the node: a name, or a price with an answer.
    /// </summary>
    public static string GetTitle(IItemViewModel node) => node switch
    {
        PackageViewModel package => $"{Loc.T("Пакет", "Package")} {package.Model.Name}",
        RoundViewModel round => $"{Resources.Round} {round.Model.Name}",
        ThemeViewModel theme => $"{Resources.Theme} {theme.Model.Name}",
        QuestionViewModel { Model.Price: Question.InvalidPrice } => Loc.T("Пустой вопрос", "Empty question"),
        QuestionViewModel question => $"{SIQuester.Properties.Resources.Question} {question.Model.Price}"
            + (question.Right.FirstOrDefault() is { Length: > 0 } answer ? $" — {answer}" : ""),
        _ => ""
    };

    /// <summary>
    /// Gets a caption of the command which adds a nested node. Questions have no nested nodes.
    /// </summary>
    public static string GetAddHeader(IItemViewModel node) => node switch
    {
        PackageViewModel package => package.AddHeader,
        RoundViewModel round => round.AddHeader,
        ThemeViewModel theme => theme.AddHeader,
        _ => ""
    };

    /// <summary>
    /// Expands owners of the node and activates it.
    /// </summary>
    /// <remarks>
    /// <see cref="QDocument.Navigate" /> activates a hidden node only after a delay. Another node can be activated during this time.
    /// </remarks>
    public static void Show(QDocument document, IItemViewModel node)
    {
        ExpandOwners(node);
        document.ActiveItem = null;
        EditScope.SelectNode(document, node);
    }

    /// <summary>
    /// Expands all owners of the node: it becomes visible in the tree.
    /// </summary>
    public static void ExpandOwners(IItemViewModel node)
    {
        for (var owner = node.Owner; owner != null; owner = owner.Owner)
        {
            owner.IsExpanded = true;
        }
    }

    /// <summary>
    /// Expands or collapses the node.
    /// </summary>
    /// <param name="node">Node to change.</param>
    /// <param name="isExpanded">New state.</param>
    /// <param name="includeNested">Change all nested nodes too.</param>
    public static void SetExpanded(IItemViewModel node, bool isExpanded, bool includeNested = false)
    {
        if (includeNested && GetChildren(node) is { } children)
        {
            // Nested nodes are processed first: their rows are created or removed once, together with the node
            if (!isExpanded)
            {
                node.IsExpanded = false;
            }

            foreach (IItemViewModel child in children)
            {
                SetExpanded(child, isExpanded, true);
            }
        }

        node.IsExpanded = isExpanded;
    }

    /// <summary>
    /// Collapses all nested nodes. The node itself stays expanded.
    /// </summary>
    public static void CollapseNested(IItemViewModel node)
    {
        foreach (IItemViewModel child in GetChildren(node) ?? Array.Empty<IItemViewModel>())
        {
            SetExpanded(child, false, true);
        }
    }

    /// <summary>
    /// Is the node placed inside the other one at any level.
    /// </summary>
    public static bool IsInside(IItemViewModel? node, IItemViewModel owner)
    {
        for (node = node?.Owner; node != null; node = node.Owner)
        {
            if (node == owner)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the list which contains the node.
    /// </summary>
    private static IList? GetSiblings(IItemViewModel node) => node.Owner is { } owner ? GetChildren(owner) : null;

    /// <summary>
    /// Can the node be moved by the given number of positions inside its owner.
    /// </summary>
    public static bool CanMoveBy(IItemViewModel node, int offset) =>
        GetSiblings(node) is { } siblings && siblings.IndexOf(node) + offset is var index && index >= 0 && index < siblings.Count;

    /// <summary>
    /// Moves the node up or down among its siblings.
    /// </summary>
    public static void MoveBy(IItemViewModel node, int offset)
    {
        if (CanMoveBy(node, offset))
        {
            // The position is counted before the node is removed from its old place
            MoveTo(node, node.Owner!, GetSiblings(node)!.IndexOf(node) + offset + (offset > 0 ? 1 : 0), false);
        }
    }

    /// <summary>
    /// Moves or copies the node to the new place keeping its nested nodes expanded.
    /// </summary>
    public static void MoveTo(IItemViewModel node, IItemViewModel owner, int index, bool isCopy)
    {
        if (PackageItemMover.Move(node, owner, index, isCopy) is { } inserted)
        {
            CopyState(node, inserted);
        }
    }

    /// <summary>
    /// The moved node is a copy, so it does not know what was expanded.
    /// </summary>
    private static void CopyState(IItemViewModel source, IItemViewModel target)
    {
        target.IsExpanded = source.IsExpanded;

        if (GetChildren(source) is { } sourceChildren && GetChildren(target) is { } targetChildren)
        {
            for (var i = 0; i < Math.Min(sourceChildren.Count, targetChildren.Count); i++)
            {
                CopyState((IItemViewModel)sourceChildren[i]!, (IItemViewModel)targetChildren[i]!);
            }
        }
    }

    /// <summary>
    /// Inserts a copy of the node right after it.
    /// </summary>
    public static void Duplicate(IItemViewModel node)
    {
        if (GetSiblings(node) is { } siblings)
        {
            MoveTo(node, node.Owner!, siblings.IndexOf(node) + 1, true);
        }
    }

    /// <summary>
    /// Inserts a new node of the same kind before or after the given one and starts editing it.
    /// </summary>
    public static void InsertSibling(IItemViewModel node, bool isAfter)
    {
        if (PackageItemMover.GetDocument(node) is not { } document || GetSiblings(node) is not { } siblings)
        {
            return;
        }

        var index = siblings.IndexOf(node) + (isAfter ? 1 : 0);
        IItemViewModel inserted;

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            inserted = node switch
            {
                RoundViewModel { OwnerPackage: { } package } => InsertRound(package, index),
                ThemeViewModel { OwnerRound: { } round } => InsertTheme(round, index),
                QuestionViewModel { OwnerTheme: { } theme } => InsertQuestion(theme, index),
                _ => throw new InvalidOperationException("The node has no siblings")
            };

            change.Commit();
        }

        QDocument.ActivatedObject = inserted is QuestionViewModel question ? GetBody(question)?.FirstOrDefault() : inserted;
        Show(document, inserted);
    }

    private static RoundViewModel InsertRound(PackageViewModel package, int index)
    {
        var round = new RoundViewModel(new Round { Name = (package.Rounds.Count + 1).ToString(), Type = RoundTypes.Standart });
        package.Rounds.Insert(index, round);
        return round;
    }

    private static ThemeViewModel InsertTheme(RoundViewModel round, int index)
    {
        var theme = new ThemeViewModel(new Theme { Name = "" });
        round.Themes.Insert(index, theme);

        if (AppSettings.Default.CreateQuestionsWithTheme)
        {
            for (var i = 1; i <= DefaultQuestionCount; i++)
            {
                theme.Questions.Add(new QuestionViewModel(PackageItemsHelper.CreateQuestion(i * AppSettings.Default.QuestionBase)));
            }
        }

        return theme;
    }

    /// <summary>
    /// Prices are attached to places, so the new question takes the price of its place and the last question continues the progression.
    /// When the recalculation is turned off, the new question gets the next price.
    /// </summary>
    private static QuestionViewModel InsertQuestion(ThemeViewModel theme, int index)
    {
        var prices = QuestionPrices.Capture(theme);
        var question = new QuestionViewModel(PackageItemsHelper.CreateQuestion(theme.DetectNextQuestionPrice(theme.OwnerRound!)));
        theme.Questions.Insert(index, question);

        if (AppSettings.Default.ChangePriceOnMove)
        {
            QuestionPrices.Restore(theme, prices);
        }

        return question;
    }

    /// <summary>
    /// Gets content of the question body. Empty questions have none.
    /// </summary>
    public static ContentItemsViewModel? GetBody(QuestionViewModel question) =>
        question.Parameters.TryGetValue(QuestionParameterNames.Question, out var body) ? body.ContentValue : null;

    /// <summary>
    /// Copies the active node and removes it. Nothing is removed when copying has failed.
    /// </summary>
    public static void Cut(QDocument document)
    {
        if (document.ActiveNode?.Remove == null)
        {
            return;
        }

        var isFailed = false;
        void onError(Exception exc, string? message) => isFailed = true;

        document.Error += onError;

        try
        {
            document.Copy.Execute(null);
        }
        finally
        {
            document.Error -= onError;
        }

        if (!isFailed)
        {
            document.Delete.Execute(null);
        }
    }

    /// <summary>
    /// Does the clipboard contain a node which can be inserted into the target or next to it.
    /// </summary>
    public static bool CanPaste(IClipboardService clipboard, IItemViewModel target)
    {
        if (clipboard.GetData(ClipboardFormat) is not string text)
        {
            return false;
        }

        try
        {
            return (JsonSerializer.Deserialize<InfoOwnerData>(text)?.ItemLevel, target) switch
            {
                (InfoOwnerData.Level.Round, PackageViewModel or RoundViewModel) => true,
                (InfoOwnerData.Level.Theme, RoundViewModel or ThemeViewModel) => true,
                (InfoOwnerData.Level.Question, ThemeViewModel or QuestionViewModel) => true,
                _ => false
            };
        }
        catch (JsonException)
        {
            return false; // Data of another program or of an incompatible version
        }
    }

    /// <summary>
    /// Pastes a copied node into the active one or after it and activates the result. Prices belong to places, as they do when questions are dragged.
    /// </summary>
    public static void Paste(QDocument document)
    {
        // The node is inserted either into the active one or next to it
        var lists = new[] { document.ActiveNode, document.ActiveNode?.Owner }
            .OfType<IItemViewModel>()
            .Select(GetChildren)
            .OfType<IList>()
            .ToArray();

        var known = lists.SelectMany(list => list.Cast<IItemViewModel>()).ToHashSet();
        var theme = document.ActiveNode as ThemeViewModel ?? (document.ActiveNode as QuestionViewModel)?.OwnerTheme;
        var prices = theme == null ? [] : QuestionPrices.Capture(theme);

        document.OperationsManager.RecordComplexChange(() =>
        {
            document.Paste.Execute(null);

            if (AppSettings.Default.ChangePriceOnMove && theme?.Questions.Any(question => !known.Contains(question)) == true)
            {
                QuestionPrices.Restore(theme, prices);
            }
        });

        if (lists.SelectMany(list => list.Cast<IItemViewModel>()).FirstOrDefault(node => !known.Contains(node)) is { } inserted)
        {
            Show(document, inserted);
        }
    }

    /// <summary>
    /// Finds the node which contains the object that must be edited, see <see cref="QDocument.ActivatedObject" />.
    /// </summary>
    public static IItemViewModel? FindOwner(QDocument document, object item) => item switch
    {
        IItemViewModel node => node,
        ContentItemViewModel contentItem => contentItem.Owner?.Owner,
        ContentItemsViewModel content => content.Owner,
        AnswersViewModel answers => answers.Owner,
        LinksViewModel links => links.Owner.Owner,

        // Comments do not know their owner, but they are always added to the active node
        CommentsViewModel or ShowmanCommentsViewModel => document.ActiveNode is { } active && (active.Info.Comments == item || active.Info.ShowmanComments == item)
            ? active
            : null,

        _ => null
    };
}
