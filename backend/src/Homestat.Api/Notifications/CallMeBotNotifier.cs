using System.Net;

namespace Homestat.Api.Notifications;

/// <summary>Sends WhatsApp through CallMeBot's free API, which can only message the Person who owns the API key.</summary>
public sealed class CallMeBotNotifier(IHttpClientFactory http) : INotifier
{
    public const string HttpClientName = "callmebot";

    // CallMeBot publishes no rate limit; this keeps a household's bursts well apart.
    public TimeSpan Spacing => TimeSpan.FromSeconds(10);

    public async Task<SendResult> SendAsync(string phone, string apiKey, string text, CancellationToken cancellationToken)
    {
        var url = $"https://api.callmebot.com/whatsapp.php?phone={Uri.EscapeDataString(phone)}&text={Uri.EscapeDataString(text)}&apikey={Uri.EscapeDataString(apiKey)}";
        try
        {
            using var response = await http.CreateClient(HttpClientName).GetAsync(url, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            // CallMeBot documents neither its errors nor its status codes, so a page that mentions an invalid API key
            // counts as failed whatever the status.
            if (body.Contains("apikey is invalid", StringComparison.OrdinalIgnoreCase))
                return SendResult.Permanent("CallMeBot says the API key is invalid.");
            if (response.IsSuccessStatusCode)
                return SendResult.Sent;
            var error = $"CallMeBot answered {(int)response.StatusCode} {response.ReasonPhrase}.";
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
}
