using System.Net;
using System.Text.RegularExpressions;

namespace Homestat.Api.Notifications;

/// <summary>Sends WhatsApp through CallMeBot's free API, which can only message the Person who owns the API key.</summary>
/// <param name="url">CallMeBot's WhatsApp endpoint, or a stand-in for it.</param>
public sealed partial class CallMeBotNotifier(Uri url) : INotifier, IDisposable
{
    public const string DefaultUrl = "https://api.callmebot.com/whatsapp.php";

    // The answer's text is the Notification's last error, so it is kept short enough to read in the log.
    private const int MaxErrorLength = 300;

    // CallMeBot publishes no rate limit; this keeps a household's bursts well apart.
    public TimeSpan Spacing => TimeSpan.FromSeconds(10);

    // Its own client rather than one from IHttpClientFactory, whose defaults add a resilience handler: the queue already
    // retries and spaces sends, and a retry inside one send would break its spacing.
    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
    {
        BaseAddress = url,
        Timeout = TimeSpan.FromSeconds(30),
    };

    public async Task<SendResult> SendAsync(string phone, string apiKey, string text, CancellationToken cancellationToken)
    {
        var query = $"?phone={Uri.EscapeDataString(phone)}&text={Uri.EscapeDataString(text)}&apikey={Uri.EscapeDataString(apiKey)}";
        try
        {
            using var response = await _http.GetAsync(query, cancellationToken);
            var answer = PlainText(await response.Content.ReadAsStringAsync(cancellationToken));
            // CallMeBot documents none of its answers, and it answers 200 to sends it refuses, such as one with a wrong
            // API key. Only its words saying it took the message count as sent.
            if (response.IsSuccessStatusCode && Accepted().IsMatch(answer))
                return SendResult.Sent;
            var error = answer.Length == 0
                ? $"CallMeBot answered {(int)response.StatusCode}."
                : $"CallMeBot answered {(int)response.StatusCode}: {Shorten(answer)}";
            return response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout || (int)response.StatusCode >= 500
                ? SendResult.Transient(error)
                : SendResult.Permanent(error);
        }
        catch (HttpRequestException ex)
        {
            return SendResult.Transient($"Couldn't reach CallMeBot: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SendResult.Transient("CallMeBot didn't answer in time.");
        }
    }

    public void Dispose() => _http.Dispose();

    private static string PlainText(string html) => Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ").Trim();

    private static string Shorten(string answer) => answer.Length <= MaxErrorLength ? answer : answer[..MaxErrorLength] + "…";

    [GeneratedRegex(@"\bmessage (queued|sent)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Accepted();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
