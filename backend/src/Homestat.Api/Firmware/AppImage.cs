using System.Buffers.Binary;
using System.Text;

namespace Homestat.Api.Firmware;

// ESP-IDF's app image format (esp_app_format.h, esp_app_desc.h): a 24-byte image header, then the first segment's
// 8-byte header, then that segment, which starts with the app descriptor. The descriptor holds the version
// `git describe` gave at build time, in a 32-byte NUL-terminated field.
public static class AppImage
{
    private const byte ImageMagic = 0xE9;
    private const ushort Esp32ChipId = 0x0000;
    private const int ChipIdOffset = 12;
    private const int DescriptorOffset = 24 + 8;
    private const uint DescriptorMagic = 0xABCD5432;
    private const int VersionOffset = DescriptorOffset + 16;
    private const int VersionSize = 32;

    /// <returns>The version in an ESP32 app image's descriptor, or null when the bytes aren't one or hold no version.</returns>
    public static string? ReadVersion(ReadOnlySpan<byte> image)
    {
        if (image.Length < VersionOffset + VersionSize
            || image[0] != ImageMagic
            || BinaryPrimitives.ReadUInt16LittleEndian(image[ChipIdOffset..]) != Esp32ChipId
            || BinaryPrimitives.ReadUInt32LittleEndian(image[DescriptorOffset..]) != DescriptorMagic)
            return null;
        var field = image.Slice(VersionOffset, VersionSize);
        var length = field.IndexOf((byte)0);
        return length > 0 ? Encoding.UTF8.GetString(field[..length]) : null;
    }
}
