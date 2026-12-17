using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class AdminLoginTests(SharedApp shared) : IClassFixture<SharedApp>
{
    private HomestatApp App => shared.App;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Every operation the API documents, so an endpoint added later is covered without a row of its own here. Logging
    // in is open too, but answers 401 to a request without the credential, so logging out is the one that shows. A
    // Device downloads a Firmware Release with no login, by the one-time token in its update command. Anything else
    // answering without a login was opened by mistake.
    [Fact]
    public async Task Only_logging_out_and_downloading_a_release_answer_without_logging_in()
    {
        using var document = JsonDocument.Parse(await App.Api.GetStringAsync("/openapi/v1.json", Cancel));
        using var client = App.NewClient();
        List<string> open = [];

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
            foreach (var operation in path.Value.EnumerateObject())
            {
                var url = Regex.Replace(path.Name, "{[^}]+}", Guid.NewGuid().ToString());
                using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(operation.Name), url),
                    HttpCompletionOption.ResponseHeadersRead, Cancel);
                if (response.StatusCode != HttpStatusCode.Unauthorized)
                    open.Add($"{operation.Name.ToUpperInvariant()} {path.Name}");
            }

        Assert.Equal(["GET /api/firmware/download/{deviceId}/{token}", "POST /api/logout"], open.Order());
    }

    [Fact]
    public async Task Logging_in_opens_the_api_and_the_event_stream()
    {
        using var client = App.NewClient();

        var login = await HomestatApp.LogInAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/rooms", Cancel)).StatusCode);
        Assert.Equal(new SessionView(HomestatApp.AdminUsername), await client.GetFromJsonAsync<SessionView>("/api/session", Cancel));
        await using var events = await EventStream.OpenAsync(client);
        await events.WaitForAsync("resync");
    }

    [Fact]
    public async Task The_session_cookie_is_secure_and_hidden_from_scripts()
    {
        using var client = App.NewClient();

        var login = await HomestatApp.LogInAsync(client);

        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(HomestatApp.AdminUsername, "wrong password")]
    [InlineData("someone", HomestatApp.AdminPassword)]
    [InlineData("", "")]
    public async Task A_wrong_credential_is_refused(string username, string password)
    {
        using var client = App.NewClient();

        var login = await HomestatApp.LogInAsync(client, username, password);

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/rooms", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Logging_out_closes_the_api_again()
    {
        using var client = App.NewClient();
        await HomestatApp.LogInAsync(client);

        var logout = await client.PostAsync("/api/logout", null, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/rooms", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/session", Cancel)).StatusCode);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/")]
    [InlineData("/login")]
    public async Task The_health_check_and_the_dashboard_page_stay_open(string path)
    {
        using var client = App.NewClient();

        var response = await client.GetAsync(path, Cancel);

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
