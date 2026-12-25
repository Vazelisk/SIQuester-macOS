using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Defines kinds of content items.
/// </summary>
[Flags]
internal enum ContentKinds
{
    None = 0,
    Image = 1,
    Text = 2,
    Audio = 4,
    Video = 8,
    Html = 16
}

/// <summary>
/// Defines content items changed by an operation.
/// </summary>
/// <param name="Kinds">Kinds of items.</param>
/// <param name="IncludeAnswer">Change the complex answer too, not only the question body.</param>
internal sealed record ContentScope(ContentKinds Kinds, bool IncludeAnswer = false)
{
    /// <summary>
    /// Does the item belong to the scope. Items of unknown types are never changed.
    /// </summary>
    public bool Contains(ContentItem item) => GetKind(item.Type) is { } kind && Kinds.HasFlag(kind);

    private static ContentKinds? GetKind(string contentType) => contentType switch
    {
        ContentTypes.Image => ContentKinds.Image,
        ContentTypes.Text => ContentKinds.Text,
        ContentTypes.Audio => ContentKinds.Audio,
        ContentTypes.Video => ContentKinds.Video,
        ContentTypes.Html => ContentKinds.Html,
        _ => null
    };

    /// <summary>
    /// Gets content lists of the question.
    /// </summary>
    public IEnumerable<ContentItemsViewModel> GetLists(QuestionViewModel question)
    {
        foreach (var (key, parameter) in question.Parameters)
        {
            if (parameter.ContentValue != null && (key == QuestionParameterNames.Question || IncludeAnswer && key == QuestionParameterNames.Answer))
            {
                yield return parameter.ContentValue;
            }
        }
    }
}

/// <summary>
/// Changes content items of questions.
/// </summary>
internal abstract record ContentOperation(ContentScope Scope) : BulkOperation
{
    public override BulkStage Stage => BulkStage.Content;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            foreach (var list in Scope.GetLists(question))
            {
                Apply(question, list, notes);
            }
        }
    }

    /// <summary>
    /// Changes a list of items.
    /// </summary>
    protected abstract void Apply(QuestionViewModel question, ContentItemsViewModel items, BulkNotes notes);
}

/// <summary>
/// Sets the same duration for all items.
/// </summary>
/// <param name="Scope">Changed items.</param>
/// <param name="Seconds">Duration in seconds. 0 means that the game selects the duration itself.</param>
internal sealed record DurationValue(ContentScope Scope, int Seconds) : ContentOperation(Scope)
{
    protected override void Apply(QuestionViewModel question, ContentItemsViewModel items, BulkNotes notes)
    {
        foreach (var item in items.Where(item => Scope.Contains(item.Model)))
        {
            item.Model.Duration = TimeSpan.FromSeconds(Seconds);
        }
    }
}

/// <summary>
/// Multiplies durations. Items without a duration are not changed.
/// </summary>
internal sealed record DurationFactor(ContentScope Scope, double Factor) : ContentOperation(Scope)
{
    protected override void Apply(QuestionViewModel question, ContentItemsViewModel items, BulkNotes notes)
    {
        foreach (var item in items.Where(item => Scope.Contains(item.Model)))
        {
            if (item.Model.Duration > TimeSpan.Zero)
            {
                // Editors work with whole seconds. Zero is not allowed: it means an automatic duration
                var seconds = Math.Round(item.Model.Duration.TotalSeconds * Factor, MidpointRounding.AwayFromZero);
                item.Model.Duration = TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 24 * 60 * 60));
            }
            else
            {
                notes.Skip(question, Loc.T("Есть элементы без длительности, они не изменены", "Items without a duration are not changed"));
            }
        }
    }
}

/// <summary>
/// Distributes the total time over frames of the question body.
/// </summary>
/// <remarks>
/// Items which are shown together (<see cref="ContentItem.WaitForFinish" /> is false) are a single frame.
/// The time is divided in whole seconds, the remainder goes to the first frames: they are usually the most difficult ones.
/// The game adds up times of joined items which have the same placement, so they share the time of their frame.
/// </remarks>
internal sealed record DurationTotal(ContentScope Scope, int Seconds) : ContentOperation(Scope with { IncludeAnswer = false })
{
    protected override void Apply(QuestionViewModel question, ContentItemsViewModel items, BulkNotes notes)
    {
        var frames = GetFrames(items);

        if (frames.Count == 0)
        {
            return;
        }

        if (Seconds < frames.Count)
        {
            notes.Skip(question, Loc.T("Кадров больше, чем секунд", "There are more frames than seconds"));
            return;
        }

        for (var i = 0; i < frames.Count; i++)
        {
            // The game counts time in tenths of a second
            var tenths = 10 * (Seconds / frames.Count + (i < Seconds % frames.Count ? 1 : 0));

            foreach (var group in frames[i].GroupBy(item => item.Placement).Select(group => group.ToArray()))
            {
                foreach (var (index, item) in group.Index())
                {
                    item.Duration = TimeSpan.FromMilliseconds(100 * Math.Max(1, tenths / group.Length + (index < tenths % group.Length ? 1 : 0)));
                }
            }
        }
    }

    /// <summary>
    /// Gets items of the scope grouped by frames.
    /// </summary>
    private List<ContentItem[]> GetFrames(ContentItemsViewModel items)
    {
        var frames = new List<ContentItem[]>();
        var frame = new List<ContentItem>();

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i].Model;

            if (Scope.Contains(item))
            {
                frame.Add(item);
            }

            if ((item.WaitForFinish || i == items.Count - 1) && frame.Count > 0)
            {
                frames.Add([.. frame]);
                frame.Clear();
            }
        }

        return frames;
    }
}

/// <summary>
/// Changes the way content items are shown. Only combinations supported by the game are created.
/// </summary>
/// <param name="Scope">Changed items. Pictures, video and HTML can be shown only on the screen, so they are never changed.</param>
/// <param name="TextPlacement">Placement of texts: <see cref="ContentPlacements.Screen" /> or <see cref="ContentPlacements.Replic" />.</param>
internal sealed record PlacementOperation(ContentScope Scope, string TextPlacement) : ContentOperation(Scope)
{
    protected override void Apply(QuestionViewModel question, ContentItemsViewModel items, BulkNotes notes)
    {
        foreach (var item in items.Where(item => Scope.Contains(item.Model)))
        {
            var placement = item.Model.Type switch
            {
                ContentTypes.Text => TextPlacement,
                ContentTypes.Audio => ContentPlacements.Background,
                _ => item.Model.Placement
            };

            if (item.Model.Placement != placement)
            {
                item.Model.Placement = placement;
            }
        }
    }
}

/// <summary>
/// Defines whether the game waits for the end of the item or shows the next one at the same time.
/// </summary>
internal sealed record WaitOperation(ContentScope Scope, bool WaitForFinish) : ContentOperation(Scope)
{
    protected override void Apply(QuestionViewModel question, ContentItemsViewModel items, BulkNotes notes)
    {
        // The last item has nothing to be joined with
        foreach (var item in items.Take(WaitForFinish ? items.Count : items.Count - 1).Where(item => Scope.Contains(item.Model)))
        {
            item.Model.WaitForFinish = WaitForFinish;
        }
    }
}
