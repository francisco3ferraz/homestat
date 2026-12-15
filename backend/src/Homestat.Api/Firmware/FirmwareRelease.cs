using System.Text.Json.Serialization;

namespace Homestat.Api.Firmware;

public sealed record FirmwareRelease(Guid Id, string Version, string Sha256, DateTimeOffset UploadedAt, FirmwareReleaseState State);

[JsonConverter(typeof(JsonStringEnumConverter<FirmwareReleaseState>))]
public enum FirmwareReleaseState
{
    [JsonStringEnumMemberName("never-rolled-out")] NeverRolledOut,
}
