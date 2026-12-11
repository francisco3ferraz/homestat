namespace Homestat.Api.Notifications;

public static class NotifierSetup
{
    /// <summary>Picks the channel Notifications go out on from Notifier:Channel: "console" (the default) or "callmebot".</summary>
    public static IHostApplicationBuilder AddNotifier(this IHostApplicationBuilder builder)
    {
        switch (builder.Configuration["Notifier:Channel"] ?? "console")
        {
            case "console":
                builder.Services.AddSingleton<INotifier, ConsoleNotifier>();
                break;
            case "callmebot":
                builder.Services.AddHttpClient(CallMeBotNotifier.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30));
                builder.Services.AddSingleton<INotifier, CallMeBotNotifier>();
                break;
            case var other:
                throw new InvalidOperationException($"Notifier:Channel is \"{other}\"; it must be \"console\" or \"callmebot\".");
        }
        return builder;
    }
}
