namespace Homestat.Api.Tests.Harness;

public static class Eventually
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <param name="lastSeen">What the probe last found, for the timeout's message, so a failure says how far things got.</param>
    public static async Task<T> Get<T>(Func<Task<T?>> probe, string what, Func<string>? lastSeen = null) where T : class
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            if (await probe() is { } result)
                return result;
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException(
                    $"Gave up waiting for {what} after {Timeout.TotalSeconds}s." + (lastSeen is null ? "" : $" Last seen: {lastSeen()}"));
            await Task.Delay(50);
        }
    }
}
