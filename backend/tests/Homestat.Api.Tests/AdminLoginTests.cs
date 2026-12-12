using System.Net;
using System.Net.Http.Json;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class AdminLoginTests(SharedApp shared) : IClassFixture<SharedApp>
{
    private HomestatApp App => shared.App;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET", "/api/devices")]
    [InlineData("GET", "/api/rooms")]
    [InlineData("POST", "/api/rooms")]
    [InlineData("GET", "/api/persons")]
    [InlineData("GET", "/api/metrics")]
    [InlineData("GET", "/api/readings/latest")]
    [InlineData("GET", "/api/alert-rules")]
    [InlineData("GET", "/api/alerts")]
    [InlineData("GET", "/api/notifications")]
    [InlineData("GET", "/api/events")]
    public async Task Nothing_in_the_api_answers_without_logging_in(string method, string path)
    {
        using var client = App.NewClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { name = "Attic" }) },
            HttpCompletionOption.ResponseHeadersRead, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logging_in_opens_the_api_and_the_event_stream()
    {
        using var client = App.NewClient();

        var login = await HomestatApp.LogInAsync(client, HomestatApp.AdminUsername, HomestatApp.AdminPassword);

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

        var login = await HomestatApp.LogInAsync(client, HomestatApp.AdminUsername, HomestatApp.AdminPassword);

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
        await HomestatApp.LogInAsync(client, HomestatApp.AdminUsername, HomestatApp.AdminPassword);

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
