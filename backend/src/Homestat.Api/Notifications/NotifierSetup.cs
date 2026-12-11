namespace Homestat.Api.Notifications;

public static class NotifierSetup
{
    /// <summary>Picks the channel Notifications go out on from Notifier:Channel: "console" (the default) or "callmebot".
    /// Notifier:CallMeBotUrl points the CallMeBot channel somewhere other than CallMeBot itself, such as a stand-in.</summary>
    public static IHostApplicationBuilder AddNotifier(this IHostApplicationBuilder builder)
    {
        switch (builder.Configuration["Notifier:Channel"] ?? "console")
        {
            case "console":
                builder.Services.AddSingleton<INotifier, ConsoleNotifier>();
                break;
            case "callmebot":
                var url = new Uri(builder.Configuration["Notifier:CallMeBotUrl"] ?? CallMeBotNotifier.DefaultUrl);
                builder.Services.AddSingleton<INotifier>(_ => new CallMeBotNotifier(url));
                break;
            case var other:
                throw new InvalidOperationException($"Notifier:Channel is \"{other}\"; it must be \"console\" or \"callmebot\".");
        }
        return builder;
    }
}
