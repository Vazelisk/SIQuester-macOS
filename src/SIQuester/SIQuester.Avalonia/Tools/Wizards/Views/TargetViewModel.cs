using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Collections.Specialized;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Place where questions will be added.
/// </summary>
/// <param name="Title">Description for the user.</param>
/// <param name="Placement">Place in the current document. Null for a new package.</param>
/// <param name="Round">Target round.</param>
internal sealed record TargetOption(string Title, DraftPlacement? Placement = null, RoundViewModel? Round = null)
{
    public override string ToString() => Title;
}

/// <summary>
/// Place of the result: a new package or the document which was active when the wizard was opened.
/// </summary>
internal sealed class TargetViewModel : WizardOptions
{
    private static readonly TargetOption NewPackage = new(Loc.T("Новый пакет", "New package"));

    private readonly bool _canReplace;
    private TargetOption _selected = NewPackage;

    /// <summary>
    /// Document which was active when the wizard was opened.
    /// </summary>
    public QDocument? Document { get; private set; }

    /// <summary>
    /// Available places.
    /// </summary>
    public IReadOnlyList<TargetOption> Options { get; private set; }

    /// <summary>
    /// Is there anything to choose from.
    /// </summary>
    public bool HasOptions => Options.Count > 1;

    public TargetOption Selected
    {
        get => _selected;
        set
        {
            if (value != null && Set(ref _selected, value))
            {
                ExistingLength = GetExistingLength();
                OnPropertyChanged(nameof(IsNew));
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Will a new package be created.
    /// </summary>
    public bool IsNew => _selected.Placement == null;

    /// <summary>
    /// Size of media files which will stay in the package together with the new ones.
    /// </summary>
    public long ExistingLength { get; private set; }

    /// <param name="document">Active document.</param>
    /// <param name="canReplace">Can all questions of the document be replaced.</param>
    public TargetViewModel(QDocument? document, bool canReplace)
    {
        (Document, _canReplace) = (document, canReplace);
        Options = CreateOptions();

        if (document != null)
        {
            document.Package.Rounds.CollectionChanged += Rounds_CollectionChanged;
        }
    }

    private List<TargetOption> CreateOptions()
    {
        var result = new List<TargetOption> { NewPackage };

        if (Document == null)
        {
            return result;
        }

        var name = Document.FileName;
        result.Add(new TargetOption(Loc.T($"Добавить раунды в «{name}»", $"Add rounds to \"{name}\""), DraftPlacement.NewRounds));

        foreach (var (index, round) in Document.Package.Rounds.Index())
        {
            var roundName = string.IsNullOrWhiteSpace(round.Model.Name) ? $"{Loc.T("раунд", "round")} {index + 1}" : round.Model.Name;

            result.Add(new TargetOption(
                Loc.T($"Добавить темы в «{name}», {roundName}", $"Add themes to \"{name}\", {roundName}"),
                DraftPlacement.ExistingRound,
                round));
        }

        if (_canReplace)
        {
            result.Add(new TargetOption(Loc.T($"Заменить все раунды в «{name}»", $"Replace all rounds in \"{name}\""), DraftPlacement.Replace));
        }

        return result;
    }

    /// <summary>
    /// The document can be edited while the wizard is opened.
    /// </summary>
    private void Rounds_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateOptions();

    private void UpdateOptions()
    {
        Options = CreateOptions();
        OnPropertyChanged(nameof(Options));
        OnPropertyChanged(nameof(HasOptions));
        Selected = Options.FirstOrDefault(option => option.Placement == Selected.Placement && option.Round == Selected.Round, NewPackage);
        OnPropertyChanged(nameof(Selected)); // The list loses its selection when it gets new items
    }

    /// <summary>
    /// Forgets the document because it has been closed.
    /// </summary>
    public void RemoveDocument()
    {
        if (Document != null)
        {
            Document.Package.Rounds.CollectionChanged -= Rounds_CollectionChanged;
            Document = null;
            UpdateOptions();
        }
    }

    private long GetExistingLength()
    {
        if (Document == null || Selected.Placement is not (DraftPlacement.NewRounds or DraftPlacement.ExistingRound))
        {
            return 0;
        }

        return new[] { Document.Images, Document.Audio, Document.Video, Document.Html }
            .Sum(storage => storage.Files.Sum(file => Math.Max(0, storage.GetLength(file.Model.Name))));
    }

    /// <summary>
    /// Continues numbering of the target document. Themes added to an existing round are shown in this round.
    /// </summary>
    public StructureOptions Adjust(StructureOptions options)
    {
        if (Document == null || Selected.Placement is not (DraftPlacement.NewRounds or DraftPlacement.ExistingRound))
        {
            return options;
        }

        var rounds = Document.Package.Rounds;

        return options with
        {
            FirstRoundNumber = Selected.Round != null ? rounds.IndexOf(Selected.Round) + 1 : DraftInstaller.GetNewRoundIndex(Document.Package) + 1,
            FirstThemeNumber = rounds.Sum(round => round.Themes.Count) + 1,
            RoundTemplate = Selected.Round?.Model.Name ?? options.RoundTemplate,
        };
    }
}
