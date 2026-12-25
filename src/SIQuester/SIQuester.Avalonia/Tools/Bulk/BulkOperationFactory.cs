using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Replace;
using System.Globalization;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Creates operations by options selected by the user.
/// </summary>
/// <param name="options">Selected operations and their parameters.</param>
internal sealed class BulkOperationFactory(BulkEditOptions options)
{
    private readonly List<BulkOperation> _operations = [];
    private string? _error;

    /// <summary>
    /// Creates selected operations.
    /// </summary>
    /// <param name="options">Options.</param>
    /// <param name="error">Explains which parameter is wrong or null if everything is correct.</param>
    public static IReadOnlyList<BulkOperation> Create(BulkEditOptions options, out string? error)
    {
        var factory = new BulkOperationFactory(options);
        factory.AddQuestionOperations();
        factory.AddAnswerOperations();
        factory.AddContentOperations();
        factory.AddInfoOperations();
        factory.AddNameOperations();
        factory.AddCleanup();

        error = factory._error;
        return factory._operations;
    }

    private void AddQuestionOperations()
    {
        if (options.IsOrderEnabled)
        {
            _operations.Add(options.IsShuffle ? new ShuffleQuestions(options.Seed) : new SortQuestions());
        }

        if (options.IsPriceEnabled)
        {
            _operations.Add(options.PriceMode switch
            {
                0 => new PriceProgression(options.FirstPrice, options.PriceStep, options.MultiplyByRound),
                1 => new PriceFormula(GetFactor(options.PriceFactor), options.PriceAddend),
                _ => new PriceValue(options.Price)
            });
        }

        if (options.IsQuestionTypeEnabled)
        {
            _operations.Add(new QuestionTypeOperation(options.QuestionType));
        }
    }

    private void AddAnswerOperations()
    {
        if (options.IsAnswerTypeEnabled)
        {
            _operations.Add(new AnswerTypeOperation(options.AnswerType));
        }

        if (options.IsOptionsEnabled)
        {
            _operations.Add(new AnswerOptionsOperation(options.IsOptionsShuffle, options.Seed));
        }

        if (options.IsVariantsEnabled)
        {
            var variants = (options.SeparateAnswers ? AnswerVariants.Separated : 0)
                | (options.AnswersWithoutYear ? AnswerVariants.WithoutYear : 0)
                | (options.AnswersWithoutSubtitle ? AnswerVariants.WithoutSubtitle : 0)
                | (options.AnswersWithoutYo ? AnswerVariants.WithoutYo : 0);

            if (variants == AnswerVariants.None)
            {
                _error ??= Loc.T("Отметьте, какие ответы добавить", "Select the answers to add");
            }

            _operations.Add(new AnswerVariantsOperation(variants));
        }

        if (options.IsAnswerTimeEnabled)
        {
            _operations.Add(new AnswerTimeOperation(options.HasAnswerTime ? options.AnswerTime : null));
        }
    }

    private void AddContentOperations()
    {
        var kinds = (options.HasImages ? ContentKinds.Image : 0)
            | (options.HasTexts ? ContentKinds.Text : 0)
            | (options.HasAudio ? ContentKinds.Audio : 0)
            | (options.HasVideo ? ContentKinds.Video : 0)
            | (options.HasHtml ? ContentKinds.Html : 0);

        var scope = new ContentScope(kinds, options.IncludeAnswer);

        if (options.IsContentEnabled && kinds == ContentKinds.None)
        {
            _error ??= Loc.T("Отметьте, к какому содержимому применять операции", "Select the content to change");
        }

        if (options.IsDurationEnabled)
        {
            _operations.Add(options.DurationMode switch
            {
                0 => new DurationValue(scope, options.Duration),
                1 => new DurationTotal(scope, options.TotalDuration),
                2 => new DurationFactor(scope, GetFactor(options.DurationMultiplier)),
                _ => new DurationValue(scope, 0)
            });
        }

        if (options.IsWaitEnabled)
        {
            _operations.Add(new WaitOperation(scope, options.WaitMode == 0));
        }

        if (options.IsPlacementEnabled)
        {
            _operations.Add(options.PlacementMode == 2
                ? new PlacementOperation(new ContentScope(ContentKinds.Audio, options.IncludeAnswer), ContentPlacements.Screen)
                : new PlacementOperation(new ContentScope(ContentKinds.Text, options.IncludeAnswer), options.PlacementMode == 0 ? ContentPlacements.Screen : ContentPlacements.Replic));
        }
    }

    private void AddInfoOperations()
    {
        foreach (var field in options.InfoFields.Where(field => field.IsEnabled))
        {
            if (field.HasText && string.IsNullOrWhiteSpace(field.Text))
            {
                _error ??= Loc.T($"Заполните поле «{field.Title}»", $"Fill in the \"{field.Title}\" field");
            }

            _operations.Add(new InfoOperation(field.Field, (InfoAction)field.Action, (InfoTarget)options.InfoTarget, PackageText.RemoveInvalidCharacters(field.Text.Trim())));
        }
    }

    private void AddNameOperations()
    {
        if (options.IsThemeNamesEnabled && string.IsNullOrWhiteSpace(options.ThemeTemplate) || options.IsRoundNamesEnabled && string.IsNullOrWhiteSpace(options.RoundTemplate))
        {
            _error ??= Loc.T("Введите шаблон названия", "Enter a name template");
        }

        if (options.IsThemeNamesEnabled)
        {
            _operations.Add(new ThemeNames(PackageText.RemoveInvalidCharacters(options.ThemeTemplate), options.RestartThemes, options.ThemeStart));
        }

        if (options.IsRoundNamesEnabled)
        {
            _operations.Add(new RoundNames(PackageText.RemoveInvalidCharacters(options.RoundTemplate), options.SkipFinal, options.RoundStart));
        }

        if (options.IsRoundTypeEnabled)
        {
            _operations.Add(new RoundTypeOperation(options.RoundType));
        }
    }

    private void AddCleanup()
    {
        if (!options.IsCleanupEnabled)
        {
            return;
        }

        var kinds = (options.CleanNames ? PackageTextKinds.Names : 0)
            | (options.CleanQuestions ? PackageTextKinds.Questions : 0)
            | (options.CleanAnswers ? PackageTextKinds.Answers : 0)
            | (options.CleanComments ? PackageTextKinds.Comments : 0);

        var corrections = (options.FixSpaces ? TextCorrections.Trim | TextCorrections.CollapseSpaces : 0)
            | (options.FixTypography ? TextCorrections.Typography : 0)
            | (options.RemoveFinalDot ? TextCorrections.RemoveFinalDot : 0)
            | (options.CapitalLetter ? TextCorrections.CapitalLetter : 0);

        if (kinds == PackageTextKinds.None || corrections == TextCorrections.None)
        {
            _error ??= Loc.T("Отметьте, какие тексты и как исправлять", "Select texts to clean and corrections");
        }

        _operations.Add(new TextCleanupOperation(corrections, kinds));
    }

    /// <summary>
    /// Reads a multiplier. Both a comma and a dot are accepted.
    /// </summary>
    private double GetFactor(string text)
    {
        if (double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var factor) && factor is > 0 and <= 1000)
        {
            return factor;
        }

        _error ??= Loc.T("Множитель должен быть числом больше нуля, например 1,5", "The multiplier must be a number greater than zero, for example 1.5");
        return 1;
    }
}
