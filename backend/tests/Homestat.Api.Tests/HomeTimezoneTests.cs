using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class HomeTimezoneTests(Infrastructure infra)
{
    [Fact]
    public async Task The_backend_refuses_to_start_without_the_home_timezone()
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => HomestatApp.StartAsync(infra, unset: "Home:Timezone"));

        Assert.Equal("Home:Timezone is not set: the IANA name of the home's timezone, such as Europe/Lisbon.", refused.Message);
    }

    [Theory]
    [InlineData("Lisbon")]
    [InlineData("GMT Standard Time")]
    [InlineData("../../etc/passwd")]
    public async Task The_backend_refuses_to_start_with_a_home_timezone_that_isnt_a_known_iana_name(string timezone)
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => HomestatApp.StartAsync(infra, timezone: timezone));

        Assert.Equal($"Home:Timezone is \"{timezone}\", which isn't a known IANA timezone name, such as Europe/Lisbon.", refused.Message);
    }
}
