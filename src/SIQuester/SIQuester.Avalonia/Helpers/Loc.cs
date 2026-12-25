using Avalonia.Markup.Xaml;
using System.Globalization;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Provides strings that do not exist in the resources of the original application.
/// Original strings must be taken from SIQuester.Properties.Resources and SIQuester.ViewModel.Properties.Resources.
/// </summary>
public static class Loc
{
    /// <summary>
    /// Is the interface language Russian. Russian is the default language.
    /// </summary>
    public static bool IsRussian => !CultureInfo.CurrentUICulture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Selects a string by the interface language.
    /// </summary>
    public static string T(string ru, string en) => IsRussian ? ru : en;

    /// <summary>
    /// Selects the Russian plural form: 1 вопрос, 2 вопроса, 5 вопросов.
    /// </summary>
    public static string Plural(int count, string one, string few, string many)
    {
        var lastTwo = Math.Abs(count) % 100;
        var last = lastTwo % 10;

        return lastTwo is >= 11 and <= 14 ? many : last switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many
        };
    }
}

/// <summary>
/// Markup extension for <see cref="Loc.T" />: {h:Loc Ru='Проверка пакета', En='Package check'}.
/// </summary>
public sealed class LocExtension : MarkupExtension
{
    public string Ru { get; set; } = "";

    public string En { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Ru, En);
}
