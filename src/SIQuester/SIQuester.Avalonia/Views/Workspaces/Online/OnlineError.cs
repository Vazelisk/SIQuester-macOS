using SIQuester.Mac.Helpers;
using System.Net.Sockets;
using System.Text.Json;

namespace SIQuester.Mac.Views.Workspaces.Online;

/// <summary>
/// Explains errors of online services. System messages are in English and do not tell what to do.
/// </summary>
internal static class OnlineError
{
    private const int MaximumMessageLength = 300;

    /// <summary>
    /// Gets a message for the user.
    /// </summary>
    /// <param name="exc">Error.</param>
    /// <param name="service">Service name.</param>
    public static string Describe(Exception exc, string service) => exc switch
    {
        HttpRequestException { StatusCode: { } code } => string.Format(
            Loc.T("Сервер {0} ответил ошибкой {1}. Попробуйте позже", "The server {0} has returned the error {1}. Try again later"),
            service,
            (int)code),
        HttpRequestException or SocketException => string.Format(
            Loc.T(
                "Нет связи с {0}. Проверьте подключение к интернету и попробуйте ещё раз. Остальные возможности программы работают без интернета",
                "{0} is not available. Check the internet connection and try again. Other features of the application work without the internet"),
            service),
        TimeoutException or OperationCanceledException => string.Format(
            Loc.T("Сервер {0} не ответил вовремя. Попробуйте позже", "The server {0} has not answered in time. Try again later"),
            service),
        { InnerException: HttpRequestException or SocketException } => Describe(exc.InnerException!, service),
        JsonException => string.Format(Loc.T("Сервер {0} прислал непонятный ответ. Попробуйте позже", "The answer of the server {0} is not clear. Try again later"), service),
        _ => $"{string.Format(Loc.T("Не удалось получить данные от {0}", "The data cannot be received from {0}"), service)}: {Shorten(exc.Message)}"
    };

    /// <summary>
    /// The services return a whole web page as an error message.
    /// </summary>
    private static string Shorten(string message)
    {
        message = message.Trim();

        return message.StartsWith('<')
            ? Loc.T("сервер вернул страницу с ошибкой", "the server has returned an error page")
            : message.Length > MaximumMessageLength ? string.Concat(message.AsSpan(0, MaximumMessageLength), "…") : message;
    }
}
