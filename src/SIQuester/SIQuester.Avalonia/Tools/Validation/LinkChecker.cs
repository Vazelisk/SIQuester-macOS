using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.Helpers;
using System.Net;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Checks that external media files are available.
/// </summary>
internal static class LinkChecker
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// <summary>
    /// Requests the file without downloading it.
    /// </summary>
    /// <returns>Error text or null if the file is available.</returns>
    public static async Task<string?> CheckAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendAsync(HttpMethod.Head, uri, cancellationToken);

            if (response.StatusCode is not (HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented))
            {
                return GetError(response);
            }

            // Some servers answer only to usual requests
            using var fullResponse = await SendAsync(HttpMethod.Get, uri, cancellationToken);
            return GetError(fullResponse);
        }
        catch (Exception exc) when (!cancellationToken.IsCancellationRequested)
        {
            return exc.GetDescription();
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, uri);
        return await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private static string? GetError(HttpResponseMessage response) => response.StatusCode switch
    {
        _ when response.IsSuccessStatusCode => null,
        HttpStatusCode.NotFound or HttpStatusCode.Gone => Loc.T("Файл удалён или перемещён", "The file has been removed or moved"),
        HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => Loc.T("Сайт не разрешает открывать файл из других программ", "The site does not allow other programs to open the file"),
        _ => Loc.T($"Ошибка сервера {(int)response.StatusCode}", $"Server error {(int)response.StatusCode}")
    };
}
