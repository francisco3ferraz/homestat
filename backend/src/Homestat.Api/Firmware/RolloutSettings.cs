using System.Globalization;

namespace Homestat.Api.Firmware;

/// <param name="DownloadBaseUrl">The backend's address as Devices see it, which update commands point them at.</param>
/// <param name="PassAfter">How long a Test Device must stay online on the Release for its Rollout to pass.</param>
/// <param name="FailAfter">How long after its update command a Rollout that hasn't passed fails.</param>
public sealed record RolloutSettings(Uri DownloadBaseUrl, TimeSpan PassAfter, TimeSpan FailAfter)
{
    // The backend has no default for any of them: the right address depends on the home's network, and the durations
    // decide when a Release is trusted, so whoever runs it says so.
    public static RolloutSettings Read(IConfiguration config) => new(
        new Uri(Required(config, "Firmware:DownloadBaseUrl",
            "the backend's address as Devices see it, such as http://192.168.1.10:8080, which update commands point them at")),
        Duration(Required(config, "Firmware:RolloutPassAfter",
            "how long a Test Device must stay online on a Firmware Release for its Rollout to pass, such as 00:10:00")),
        Duration(Required(config, "Firmware:RolloutFailAfter",
            "how long after its update command a Rollout that hasn't passed fails, such as 00:20:00")));

    private static string Required(IConfiguration config, string key, string what) =>
        config[key] is { Length: > 0 } value ? value : throw new InvalidOperationException($"{key} is not set: {what}.");

    private static TimeSpan Duration(string value) => TimeSpan.Parse(value, CultureInfo.InvariantCulture);
}
