using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Changes question prices.
/// </summary>
internal abstract record PriceOperation : BulkOperation
{
    public override BulkStage Stage => BulkStage.Price;

    /// <summary>
    /// Must questions of final rounds stay as is: their price does not matter and is usually equal to zero.
    /// </summary>
    protected virtual bool SkipFinal => true;

    /// <summary>
    /// Calculates a new price.
    /// </summary>
    protected abstract double GetPrice(QuestionViewModel question);

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            if (SkipFinal && IsFinal(question))
            {
                notes.Skip(question, Loc.T("Вопросы финала пропущены: их стоимость не важна", "Final questions are skipped: their price does not matter"));
                continue;
            }

            // A negative price means an empty question, so it is not allowed here
            var price = Math.Round(GetPrice(question), MidpointRounding.AwayFromZero);
            question.Model.Price = (int)Math.Clamp(price, 0, int.MaxValue);
        }
    }
}

/// <summary>
/// Sets prices by an arithmetic progression inside each theme.
/// </summary>
/// <param name="First">Price of the first question of the theme.</param>
/// <param name="Step">Difference between neighbour questions.</param>
/// <param name="MultiplyByRound">Multiply prices of the second round by 2, of the third round by 3 etc.</param>
internal sealed record PriceProgression(int First, int Step, bool MultiplyByRound) : PriceOperation
{
    protected override double GetPrice(QuestionViewModel question)
    {
        // The position in the whole theme is used, so questions which are not selected keep their places in the progression
        var price = First + (double)Step * question.OwnerTheme!.Questions.IndexOf(question);

        return MultiplyByRound && question.OwnerTheme.OwnerRound is { OwnerPackage: { } package } round
            ? price * (package.Rounds.IndexOf(round) + 1)
            : price;
    }
}

/// <summary>
/// Multiplies prices and then adds a number to them.
/// </summary>
internal sealed record PriceFormula(double Factor, int Addend) : PriceOperation
{
    protected override double GetPrice(QuestionViewModel question) => question.Model.Price * Factor + Addend;
}

/// <summary>
/// Sets the same price for all questions.
/// </summary>
internal sealed record PriceValue(int Price) : PriceOperation
{
    protected override bool SkipFinal => false;

    protected override double GetPrice(QuestionViewModel question) => Price;
}
