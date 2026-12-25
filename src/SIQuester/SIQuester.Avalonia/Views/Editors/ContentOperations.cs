using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.PlatformSpecific;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Changes content of questions: adds files, moves and copies items, sets durations. Every operation is a single undo step.
/// </summary>
/// <remarks>
/// Items are never removed before their copies are inserted: a file which is not used any more is deleted from the package.
/// </remarks>
internal static class ContentOperations
{
    /// <summary>
    /// Is it a picture, sound, video or an HTML page.
    /// </summary>
    public static bool IsMedia(string contentType) => CollectionNames.TryGetCollectionName(contentType) != null;

    /// <summary>
    /// Is it an empty text which only holds the place for a content.
    /// </summary>
    public static bool IsBlank(ContentItemViewModel item) => item.Model.Type == ContentTypes.Text && string.IsNullOrWhiteSpace(item.Model.Value);

    /// <summary>
    /// Can the list contain items of this type: answer options consist of a text or a picture only.
    /// </summary>
    public static bool CanContain(ContentItemsViewModel list, string contentType) =>
        list.IsTopLevel || contentType is ContentTypes.Text or ContentTypes.Image;

    /// <summary>
    /// Gets placements of items which are played by the game, the usual one is the first. Items with other placements are silently skipped.
    /// </summary>
    public static IReadOnlyList<string> GetPlacements(string contentType) => contentType switch
    {
        ContentTypes.Text => [ContentPlacements.Screen, ContentPlacements.Replic],
        ContentTypes.Audio => [ContentPlacements.Background],
        ContentTypes.Image or ContentTypes.Video or ContentTypes.Html => [ContentPlacements.Screen],
        _ => []
    };

    /// <summary>
    /// Gets a package file the item refers to. Null when the file is missing.
    /// </summary>
    public static MediaItemViewModel? FindFile(QDocument document, ContentItem item) =>
        document.TryGetCollectionByMediaType(item.Type)?.Files.FirstOrDefault(file => file.Model.Name == item.Value);

    /// <summary>
    /// Gets an object which loads media of the item: a file of the package or the item itself for external links. Null for texts and missing files.
    /// </summary>
    public static MediaOwnerViewModel? FindMedia(ContentItemViewModel item)
    {
        if (!IsMedia(item.Model.Type) || item.Owner?.OwnerDocument is not { } document)
        {
            return null;
        }

        return item.Model.IsRef ? FindFile(document, item.Model) : item;
    }

    #region Adding

    /// <summary>
    /// Adds files from disk to the package and to the list. Files are ordered by name.
    /// </summary>
    /// <param name="list">Content which receives the files.</param>
    /// <param name="index">Position of the first added item.</param>
    /// <param name="files">Files and folders.</param>
    /// <param name="defaultType">
    /// Type of files with unknown extensions: the user can select them deliberately. By default such files are not added.
    /// </param>
    /// <returns>Added items. Files which cannot be added are reported to the user.</returns>
    public static IReadOnlyList<ContentItemViewModel> AddFiles(ContentItemsViewModel list, int index, IEnumerable<string> files, string? defaultType = null)
    {
        if (list.OwnerDocument is not { } document)
        {
            return [];
        }

        var problems = new List<string>();
        IReadOnlyList<ContentItemViewModel> added;

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            var models = new List<ContentItem>();

            foreach (var file in MediaFiles.Collect(files))
            {
                if ((MediaFiles.GetContentType(file) ?? defaultType) is not { } contentType || !CanContain(list, contentType))
                {
                    problems.Add($"{Loc.T("Файл не поддерживается", "Unsupported file")}: {Path.GetFileName(file)}");
                    continue;
                }

                try
                {
                    var media = MediaFiles.Add(document.GetCollectionByMediaType(contentType), file);
                    models.Add(CreateReference(list, index, contentType, media));
                }
                catch (Exception exc)
                {
                    problems.Add(exc.GetDescription());
                    continue;
                }

                if (!list.IsTopLevel)
                {
                    break;
                }
            }

            added = InsertCore(list, index, models);

            if (added.Count > 0)
            {
                AddRightAnswers(list, added);
                change.Commit();
            }
        }

        if (problems.Count > 0)
        {
            PlatformManager.Instance.ShowExclamationMessage(string.Join(Environment.NewLine, problems));
        }

        return added;
    }

    /// <summary>
    /// Adds file names to the right answers when it is required by the settings.
    /// </summary>
    private static void AddRightAnswers(ContentItemsViewModel list, IEnumerable<ContentItemViewModel> items)
    {
        if (!AppSettings.Default.SetRightAnswerFromFileName)
        {
            return;
        }

        foreach (var name in items.Select(item => item.Model.Value))
        {
            // Pictures pasted from the clipboard have generated names
            if (!Guid.TryParse(Path.GetFileNameWithoutExtension(name), out _))
            {
                list.Owner.TryAddRightAnswerFromFileName(name);
            }
        }
    }

    /// <summary>
    /// Adds references to files of the package.
    /// </summary>
    public static IReadOnlyList<ContentItemViewModel> AddPackageFiles(ContentItemsViewModel list, int index, IEnumerable<MediaItemViewModel> files) =>
        Insert(
            list,
            index,
            [
                .. files
                    .Select(file => (file, type: CollectionNames.TryGetContentType(file.Type)))
                    .Where(item => item.type != null && CanContain(list, item.type))
                    .Select(item => CreateReference(list, index, item.type!, item.file))
            ]);

    private static ContentItem CreateReference(ContentItemsViewModel list, int index, string contentType, MediaItemViewModel file) => new()
    {
        Type = contentType,
        Value = file.Model.Name,
        IsRef = true,
        Placement = GetPlacements(contentType)[0],
        Duration = contentType == ContentTypes.Image ? GetImageDuration(list, index) : TimeSpan.Zero
    };

    /// <summary>
    /// Frames of a question are shown for the same time, so a new one takes the duration of its neighbour.
    /// </summary>
    private static TimeSpan GetImageDuration(ContentItemsViewModel list, int index)
    {
        static bool isTimedImage(ContentItemViewModel item) => item.Model.Type == ContentTypes.Image && item.Model.Duration > TimeSpan.Zero;

        var neighbour = list.Take(index).LastOrDefault(isTimedImage) ?? list.Skip(index).FirstOrDefault(isTimedImage);

        if (neighbour != null)
        {
            return neighbour.Model.Duration;
        }

        return AppSettings.Default.UseImageDuration ? TimeSpan.FromSeconds(AppSettings.Default.ImageDurationSeconds) : TimeSpan.Zero;
    }

    /// <summary>
    /// Adds items to the list.
    /// </summary>
    /// <returns>Added items.</returns>
    public static IReadOnlyList<ContentItemViewModel> Insert(ContentItemsViewModel list, int index, IReadOnlyList<ContentItem> models)
    {
        if (models.Count == 0 || list.OwnerDocument is not { } document)
        {
            return [];
        }

        using var change = document.OperationsManager.BeginComplexChange();
        var added = InsertCore(list, index, models);
        change.Commit();
        return added;
    }

    private static List<ContentItemViewModel> InsertCore(ContentItemsViewModel list, int index, IReadOnlyList<ContentItem> models)
    {
        var added = new List<ContentItemViewModel>();

        if (models.Count == 0)
        {
            return added;
        }

        if (!list.IsTopLevel)
        {
            // An answer option consists of a single item: the new one replaces the previous one
            added.Add(new ContentItemViewModel(models[0]));
            list.Insert(0, added[0]);

            while (list.Count > 1)
            {
                list.RemoveAt(list.Count - 1);
            }

            return added;
        }

        index = Math.Clamp(index, 0, list.Count);

        if (index > 0 && IsBlank(list[index - 1]))
        {
            list.RemoveAt(--index);
        }
        else if (index < list.Count && IsBlank(list[index]))
        {
            list.RemoveAt(index);
        }

        foreach (var model in models)
        {
            var item = new ContentItemViewModel(model);
            list.Insert(index++, item);
            added.Add(item);
        }

        return added;
    }

    #endregion

    #region Moving, copying, removing

    /// <summary>
    /// Moves or copies items to a place in the same or in another list. The lists can belong to different packages.
    /// </summary>
    /// <param name="items">Items of a single list.</param>
    /// <param name="target">Target list.</param>
    /// <param name="index">Position in the target list before the items are removed from their old places.</param>
    /// <param name="copy">Keep the original items.</param>
    /// <returns>Items in the target list.</returns>
    public static IReadOnlyList<ContentItemViewModel> Transfer(IReadOnlyList<ContentItemViewModel> items, ContentItemsViewModel target, int index, bool copy)
    {
        if (items.Count == 0 || items[0].Owner is not { OwnerDocument: { } sourceDocument } source || target.OwnerDocument is not { } document)
        {
            return [];
        }

        if (source == target && !copy)
        {
            var order = source.Except(items).ToList();
            order.InsertRange(Math.Clamp(index, 0, source.Count) - source.Take(index).Count(items.Contains), items);
            Arrange(source, order);
            return items;
        }

        IReadOnlyList<ContentItemViewModel> added;

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            added = sourceDocument == document
                ? InsertCore(target, index, [.. items.Select(item => Clone(item.Model))])
                : InsertCore(target, index, Import(document, CreateData(sourceDocument, items)));

            if (!copy && sourceDocument == document)
            {
                RemoveCore(source, items);
            }

            change.Commit();
        }

        if (!copy && sourceDocument != document)
        {
            // The original is removed only when its copy is safe in the other document
            Remove(source, items);
        }

        return added;
    }

    /// <summary>
    /// Changes the order of items. The items stay the same objects, so their editors are kept.
    /// </summary>
    /// <param name="list">List to change.</param>
    /// <param name="order">All items of the list in the new order.</param>
    public static void Arrange(ContentItemsViewModel list, IReadOnlyList<ContentItemViewModel> order)
    {
        if (list.OwnerDocument is not { } document || list.SequenceEqual(order))
        {
            return;
        }

        using (var change = document.OperationsManager.BeginComplexChange())
        {
            for (var i = 0; i < order.Count; i++)
            {
                if (list[i] != order[i])
                {
                    list[i] = order[i];
                }
            }

            change.Commit();
        }

        // The current item has got another position
        if (list.CurrentItem is { } current)
        {
            list.CurrentPosition = list.IndexOf(current);
            list.UpdateCommands();
        }
    }

    /// <summary>
    /// Moves items one place back or forward.
    /// </summary>
    public static void Shift(ContentItemsViewModel list, IReadOnlyList<ContentItemViewModel> items, bool forward)
    {
        if (items.Count == 0)
        {
            return;
        }

        var positions = items.Select(list.IndexOf).ToArray();
        var index = forward ? positions.Max() + 2 : positions.Min() - 1;

        if (index >= 0 && index <= list.Count)
        {
            Transfer(items, list, index, false);
        }
    }

    /// <summary>
    /// Removes items. A question always has something to edit, so an empty text is left instead of the last item.
    /// </summary>
    public static void Remove(ContentItemsViewModel list, IReadOnlyList<ContentItemViewModel> items)
    {
        if (items.Count == 0 || list.OwnerDocument is not { } document || (list.Count == 1 && IsBlank(list[0])))
        {
            return;
        }

        using var change = document.OperationsManager.BeginComplexChange();
        RemoveCore(list, items);
        change.Commit();
    }

    private static void RemoveCore(ContentItemsViewModel list, IReadOnlyList<ContentItemViewModel> items)
    {
        foreach (var item in items)
        {
            list.Remove(item);
        }

        if (list.Count == 0)
        {
            list.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Text, Placement = ContentPlacements.Screen }));
        }
    }

    /// <summary>
    /// Creates data which can be passed to another document or to the clipboard.
    /// </summary>
    public static InfoOwnerData CreateData(QDocument document, IEnumerable<ContentItemViewModel> items)
    {
        // Documents exchange whole questions, so the items are wrapped into a temporary one
        var question = new Question();

        question.Parameters[QuestionParameterNames.Question] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [.. items.Select(item => Clone(item.Model))]
        };

        return new InfoOwnerData(document, new QuestionViewModel(question));
    }

    /// <summary>
    /// Adds files of the copied items to the document and returns the items. Must be called inside an undo group.
    /// </summary>
    public static IReadOnlyList<ContentItem> Import(QDocument document, InfoOwnerData data) =>
        document.ImportItem(data) is Question question && question.Parameters.TryGetValue(QuestionParameterNames.Question, out var content)
            ? content.ContentValue ?? []
            : [];

    private static ContentItem Clone(ContentItem item) => new()
    {
        Type = item.Type,
        Value = item.Value,
        IsRef = item.IsRef,
        Placement = item.Placement,
        Duration = item.Duration,
        WaitForFinish = item.WaitForFinish
    };

    #endregion

    #region Properties

    /// <summary>
    /// Sets the same duration for all items.
    /// </summary>
    public static void SetDuration(IReadOnlyList<ContentItemViewModel> items, TimeSpan duration) =>
        Change(items, item => item.Model.Duration = duration);

    /// <summary>
    /// Is the item played together with the next one. Several items are joined when they are played together with each other.
    /// </summary>
    public static bool IsJoined(IReadOnlyList<ContentItemViewModel> items) => GetJoinedItems(items).All(item => !item.Model.WaitForFinish);

    /// <summary>
    /// Makes items play together or one after another.
    /// </summary>
    public static void ToggleJoined(IReadOnlyList<ContentItemViewModel> items)
    {
        if (IsJoined(items))
        {
            Change(items, item => item.Model.WaitForFinish = true);
        }
        else
        {
            Change(GetJoinedItems(items), item => item.Model.WaitForFinish = false);
        }
    }

    /// <summary>
    /// The last of several items is not joined with the ones outside of them.
    /// </summary>
    private static IReadOnlyList<ContentItemViewModel> GetJoinedItems(IReadOnlyList<ContentItemViewModel> items) =>
        items.Count > 1 ? [.. items.SkipLast(1)] : items;

    /// <summary>
    /// Changes texts from shown ones to those said by the showman and back.
    /// </summary>
    public static void ToggleOral(IReadOnlyList<ContentItemViewModel> items)
    {
        ContentItemViewModel[] texts = [.. items.Where(item => item.Model.Type == ContentTypes.Text)];

        if (texts.Length > 0)
        {
            SetPlacement(texts, texts[0].Model.Placement == ContentPlacements.Replic ? ContentPlacements.Screen : ContentPlacements.Replic);
        }
    }

    /// <summary>
    /// Sets where items are shown: on the screen, in the background, as a showman phrase.
    /// </summary>
    public static void SetPlacement(IReadOnlyList<ContentItemViewModel> items, string placement) =>
        Change(items, item => item.Model.Placement = placement);

    /// <summary>
    /// Shows media as pictures or as names only. It is a state of the editor, the package is not changed.
    /// </summary>
    public static void Expand(IEnumerable<ContentItemViewModel> items, bool isExpanded)
    {
        foreach (var item in items.Where(item => IsMedia(item.Model.Type)))
        {
            item.IsExpanded = isExpanded;
        }
    }

    private static void Change(IReadOnlyList<ContentItemViewModel> items, Action<ContentItemViewModel> action)
    {
        if (items.Count == 0 || items[0].Owner?.OwnerDocument is not { } document)
        {
            return;
        }

        document.OperationsManager.RecordComplexChange(() =>
        {
            foreach (var item in items)
            {
                action(item);
            }
        });
    }

    #endregion

    #region Replacing

    /// <summary>
    /// Replaces the file of the item and keeps everything else: position, duration, joining.
    /// </summary>
    /// <param name="item">Item to change.</param>
    /// <param name="path">New file.</param>
    /// <returns>New item or null if the file cannot be used.</returns>
    public static ContentItemViewModel? ReplaceFile(ContentItemViewModel item, string path)
    {
        if (item.Owner is not { OwnerDocument: { } document } list)
        {
            return null;
        }

        if (MediaFiles.GetContentType(path) is not { } contentType || !CanContain(list, contentType))
        {
            PlatformManager.Instance.ShowExclamationMessage($"{Loc.T("Файл не поддерживается", "Unsupported file")}: {Path.GetFileName(path)}");
            return null;
        }

        using var change = document.OperationsManager.BeginComplexChange();

        var model = Clone(item.Model);
        var file = MediaFiles.Add(document.GetCollectionByMediaType(contentType), path);

        if (model.Type != contentType)
        {
            model.Type = contentType;
            model.Placement = GetPlacements(contentType)[0];
        }

        model.IsRef = true;
        model.Value = file.Model.Name;

        var index = list.IndexOf(item);
        var newItem = new ContentItemViewModel(model);

        list.Insert(index, newItem);
        list.RemoveAt(index + 1);

        change.Commit();
        return newItem;
    }

    #endregion
}
