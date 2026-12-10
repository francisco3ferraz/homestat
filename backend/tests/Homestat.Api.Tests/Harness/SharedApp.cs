namespace Homestat.Api.Tests.Harness;

// One app for a whole test class, for classes with many small cases.
public sealed class SharedApp(Infrastructure infra) : IAsyncLifetime
{
    public HomestatApp App { get; private set; } = null!;

    public async ValueTask InitializeAsync() => App = await HomestatApp.StartAsync(infra);

    public ValueTask DisposeAsync() => App.DisposeAsync();
}
