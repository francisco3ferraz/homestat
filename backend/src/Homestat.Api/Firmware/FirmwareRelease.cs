using System.Text.Json.Serialization;

namespace Homestat.Api.Firmware;

/// <param name="Current">Whether it is the Current Release: the one whose Rollout passed most recently.</param>
/// <param name="Rollout">Its latest Rollout, if it has had one.</param>
public sealed record FirmwareRelease(
    Guid Id, string Version, string Sha256, DateTimeOffset UploadedAt, FirmwareReleaseState State, bool Current, Rollout? Rollout);

/// <param name="StartedAt">When the Test Device was sent the update command.</param>
/// <param name="OnReleaseSince">
/// Since when the Test Device has been online running the Release; null while it isn't, which is waiting for the Test
/// Device. The Rollout passes once this has lasted the pass duration.
/// </param>
public sealed record Rollout(string TestDeviceId, DateTimeOffset StartedAt, DateTimeOffset? OnReleaseSince, DateTimeOffset? PassedAt);

[JsonConverter(typeof(JsonStringEnumConverter<FirmwareReleaseState>))]
public enum FirmwareReleaseState
{
    [JsonStringEnumMemberName("never-rolled-out")] NeverRolledOut,
    [JsonStringEnumMemberName("rollout-in-progress")] RolloutInProgress,
    /// <summary>Its latest Rollout passed.</summary>
    [JsonStringEnumMemberName("passed")] Passed,
}
