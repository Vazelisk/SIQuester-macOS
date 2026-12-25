using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Services;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Player;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using System.Text;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Builds a read-only presentation of a question: price, parameters, texts, thumbnails, answers and unfinished parts.
/// </summary>
/// <remarks>
/// Used by cards of the largest scale and by tooltips of tiles. It is created by code because the set of rows depends on the question:
/// a card with six pictures consists of a dozen of elements instead of nested lists with their own containers.
/// </remarks>
internal static class QuestionCardContent
{
    private const double ToolTipWidth = 380;

    /// <summary>
    /// Maximum number of thumbnails in a row of pictures.
    /// </summary>
    private const int MaximumThumbnails = 9;

    private const double ThumbnailGap = 4;

    private static readonly string[] TypeClasses = ["stake", "secret", "noRisk", "forAll", "stakeAll"];

    /// <summary>
    /// Sets the class which defines the price colour.
    /// </summary>
    public static void SetTypeClass(Classes classes, string type)
    {
        var name = type switch
        {
            QuestionTypes.Stake => "stake",
            QuestionTypes.Secret or QuestionTypes.SecretPublicPrice or QuestionTypes.SecretNoQuestion => "secret",
            QuestionTypes.NoRisk => "noRisk",
            QuestionTypes.ForAll => "forAll",
            QuestionTypes.StakeAll => "stakeAll",
            _ => null
        };

        foreach (var item in TypeClasses)
        {
            classes.Set(item, item == name);
        }
    }

    /// <summary>
    /// Creates tooltip content.
    /// </summary>
    public static Control CreateToolTip(QuestionViewModel question, PackageFiles files)
    {
        var content = Create(question, files, ToolTipWidth);
        content.Width = ToolTipWidth;

        var root = new Border { Child = content };
        SetTypeClass(root.Classes, question.Model.TypeName);
        return root;
    }

    /// <summary>
    /// Creates the content for the given width.
    /// </summary>
    public static StackPanel Create(QuestionViewModel question, PackageFiles files, double width)
    {
        var model = question.Model;
        var summary = QuestionSummary.Create(question);
        var content = new StackPanel { Classes = { "cardContent" } };
        content.Children.Add(CreateHeader(question, summary.TypeName));

        if (model.Price == Question.InvalidPrice)
        {
            return content;
        }

        var hasOptions = false;

        foreach (var (key, parameter) in question.Parameters)
        {
            switch (key)
            {
                case QuestionParameterNames.AnswerType:
                case QuestionParameterNames.AnswerDeviation: // Shown with the answer
                    break;

                case QuestionParameterNames.Question:
                    AddContent(content, parameter.ContentValue, files, width);
                    break;

                case QuestionParameterNames.AnswerOptions when parameter.GroupValue != null:
                    hasOptions = true;
                    AddOptions(content, parameter.GroupValue, model.Right.FirstOrDefault(), files, width);
                    break;

                default:
                    AddParameter(content, key, parameter, files, width);
                    break;
            }
        }

        if (!hasOptions && summary.Answer.Length > 0)
        {
            content.Children.Add(new Border
            {
                Classes = { "answer" },
                Child = new TextBlock { Classes = { "answer" }, Text = summary.Answer }
            });
        }

        foreach (var issue in QuestionIssueFinder.Describe(model, files))
        {
            content.Children.Add(CreateIconLine("app_warning", "WarningBrush", "issue", issue));
        }

        return content;
    }

    private static DockPanel CreateHeader(QuestionViewModel question, string typeName)
    {
        var header = new DockPanel();

        if (typeName.Length > 0)
        {
            var type = new TextBlock { Classes = { "typeName" }, Text = typeName };
            DockPanel.SetDock(type, Dock.Right);
            header.Children.Add(type);
        }

        header.Children.Add(new TextBlock { Classes = { "price" }, Text = DocumentNodes.GetTitle(question) });
        return header;
    }

    private static void AddParameter(StackPanel content, string key, StepParameterViewModel parameter, PackageFiles files, double width)
    {
        var name = OptionLists.GetName(OptionLists.ParameterNames, key);

        if (parameter.ContentValue != null)
        {
            content.Children.Add(new TextBlock { Classes = { "caption" }, Text = name });
            AddContent(content, parameter.ContentValue, files, width);
            return;
        }

        if (parameter.GroupValue != null)
        {
            foreach (var (childKey, child) in parameter.GroupValue)
            {
                AddParameter(content, childKey, child, files, width);
            }

            return;
        }

        var value = parameter.Model.NumberSetValue is { } numbers
            ? PlayTimeline.GetPriceText(numbers)
            : key == QuestionParameterNames.SelectionMode
                ? OptionLists.GetName(OptionLists.SelectionModes, parameter.Model.SimpleValue)
                : parameter.Model.SimpleValue;

        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var row = new DockPanel();
        var caption = new TextBlock { Classes = { "caption", "inline" }, Text = name };
        DockPanel.SetDock(caption, Dock.Left);
        row.Children.Add(caption);
        row.Children.Add(new TextBlock { Classes = { "text" }, Text = value });
        content.Children.Add(row);
    }

    private static void AddOptions(StackPanel content, StepParametersViewModel options, string? right, PackageFiles files, double width)
    {
        const double labelWidth = 22;

        foreach (var (key, option) in options)
        {
            var value = new StackPanel { Classes = { "cardContent" } };
            AddContent(value, option.ContentValue, files, width - labelWidth);

            var label = new TextBlock { Classes = { "optionLabel" }, Text = key, Width = labelWidth };
            DockPanel.SetDock(label, Dock.Left);

            var row = new Border { Classes = { "option" }, Child = new DockPanel { Children = { label, value } } };
            row.Classes.Set("right", key == right);
            content.Children.Add(row);
        }
    }

    private static void AddContent(StackPanel content, ContentItemsViewModel? items, PackageFiles files, double width)
    {
        if (items == null)
        {
            return;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Model.Type == ContentTypes.Image)
            {
                var pictures = items.Skip(i).TakeWhile(item => item.Model.Type == ContentTypes.Image).ToArray();
                AddPictures(content, pictures, files, width);
                i += pictures.Length - 1;
                continue;
            }

            AddItem(content, items[i].Model, files);
        }
    }

    private static void AddItem(StackPanel content, ContentItem item, PackageFiles files)
    {
        if (item.Type == ContentTypes.Text)
        {
            if (string.IsNullOrWhiteSpace(item.Value))
            {
                return;
            }

            content.Children.Add(item.Placement == ContentPlacements.Replic
                ? CreateIconLine("app_message", "IconBrush", "text", item.Value)
                : new TextBlock { Classes = { "text" }, Text = item.Value });

            return;
        }

        var icon = item.Type switch
        {
            ContentTypes.Audio => "app_audio",
            ContentTypes.Video => "app_video",
            ContentTypes.Html => "app_html",
            _ => "app_new"
        };

        var (brush, textClass) = files.IsMissing(item) ? ("ErrorBrush", "missing") : ("IconBrush", "file");
        var duration = item.Duration > TimeSpan.Zero ? $" · {DurationText.FormatWithUnits(item.Duration)}" : "";
        content.Children.Add(CreateIconLine(icon, brush, textClass, item.Value + duration));
    }

    /// <summary>
    /// Shows neighbour pictures as a grid. The size of cells does not depend on pictures, so the card does not jump while they are loaded.
    /// </summary>
    private static void AddPictures(StackPanel content, ContentItemViewModel[] pictures, PackageFiles files, double width)
    {
        var columnCount = pictures.Length switch
        {
            1 => 1,
            2 or 4 => 2,
            _ => 3
        };

        var cellWidth = Math.Floor((width - (columnCount - 1) * ThumbnailGap) / columnCount);
        var cellHeight = Math.Round(columnCount == 1 ? Math.Min(120, cellWidth * 0.5) : cellWidth * 0.6);

        var panel = new WrapPanel { ItemSpacing = ThumbnailGap, LineSpacing = ThumbnailGap };
        var visibleCount = pictures.Length > MaximumThumbnails ? MaximumThumbnails - 1 : pictures.Length;

        foreach (var picture in pictures.Take(visibleCount))
        {
            panel.Children.Add(CreatePicture(picture, files, cellWidth, cellHeight));
        }

        if (pictures.Length > visibleCount)
        {
            panel.Children.Add(new Border
            {
                Classes = { "thumbnail" },
                Width = cellWidth,
                Height = cellHeight,
                Child = new TextBlock { Classes = { "more" }, Text = $"+{pictures.Length - visibleCount}" }
            });
        }

        content.Children.Add(panel);

        if (GetSequenceText([.. pictures.Select(picture => picture.Model.Duration)]) is { } duration)
        {
            content.Children.Add(new TextBlock { Classes = { "duration" }, Text = duration });
        }
    }

    /// <summary>
    /// Describes durations of neighbour pictures: "6 × 5 с" when they are equal or the total time.
    /// </summary>
    internal static string? GetSequenceText(IReadOnlyList<TimeSpan> durations)
    {
        var total = TimeSpan.FromTicks(durations.Sum(duration => duration.Ticks));

        if (total == TimeSpan.Zero)
        {
            return null;
        }

        return durations.Count > 1 && durations.All(duration => duration == durations[0])
            ? $"{durations.Count} × {DurationText.FormatWithUnits(durations[0])} = {DurationText.FormatWithUnits(total)}"
            : DurationText.FormatWithUnits(total);
    }

    private static Border CreatePicture(ContentItemViewModel picture, PackageFiles files, double width, double height)
    {
        var result = new Border { Classes = { "thumbnail" }, Width = width, Height = height };

        if (files.IsMissing(picture.Model))
        {
            result.Classes.Add("missing");
            result.Child = EditorUi.CreateIcon("app_image", 16, "ErrorBrush");
            return result;
        }

        var image = new MediaImage { DecodeWidth = (int)width };
        image.Bind(MediaImage.MediaProperty, CompiledBinding.Create<ContentItemViewModel, IMedia?>(item => item.MediaSource, picture));

        // Formats which cannot be decoded are shown as an icon
        var icon = EditorUi.CreateIcon("app_image", 16);
        icon.Bind(Visual.IsVisibleProperty, image.GetObservable(MediaImage.HasErrorProperty));

        result.Child = new Panel { Children = { icon, image } };
        return result;
    }

    private static DockPanel CreateIconLine(string iconKey, string brush, string textClass, string text)
    {
        var icon = EditorUi.CreateIcon(iconKey, 13, brush);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 5, 0);
        DockPanel.SetDock(icon, Dock.Left);

        return new DockPanel { Children = { icon, new TextBlock { Classes = { textClass }, Text = text } } };
    }

    /// <summary>
    /// Builds a string which changes together with anything shown in a card. Allows to update only changed cards.
    /// </summary>
    public static string GetSignature(QuestionViewModel question, PackageFiles files)
    {
        const char separator = '\u001F';

        var result = new StringBuilder();
        var model = question.Model;

        result.Append(model.Price).Append(separator).Append(model.TypeName).Append(separator);
        AppendParameters(result, model.Parameters, files);

        foreach (var answer in model.Right)
        {
            result.Append(answer).Append(separator);
        }

        return result.ToString();

        static void AppendParameters(StringBuilder result, StepParameters parameters, PackageFiles files)
        {
            foreach (var (key, parameter) in parameters)
            {
                result.Append(key).Append(separator).Append(parameter.SimpleValue).Append(separator).Append(parameter.NumberSetValue).Append(separator);

                foreach (var item in parameter.ContentValue ?? [])
                {
                    result
                        .Append(item.Type).Append(separator)
                        .Append(item.Value).Append(separator)
                        .Append(item.Placement).Append(separator)
                        .Append(item.Duration.Ticks).Append(separator)
                        .Append(files.IsMissing(item) ? '!' : separator);
                }

                if (parameter.GroupValue != null)
                {
                    AppendParameters(result, parameter.GroupValue, files);
                }
            }
        }
    }
}
