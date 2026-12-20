using System.Buffers.Binary;
using System.Text;

namespace Homestat.Api.Tests.Harness;

// An ESP32 app image laid out as ESP-IDF's esp_app_format.h and esp_app_desc.h give it: the 24-byte image header,
// the first segment's 8-byte header, then that segment, which starts with the 256-byte app descriptor. The fields a
// test may break are parameters; the rest stay zero.
public static class FirmwareImage
{
    public const byte ImageMagic = 0xE9;
    public const ushort Esp32ChipId = 0x0000;
    public const uint DescriptorMagic = 0xABCD5432;

    /// <param name="version">Written into the descriptor's 32-byte version field, NUL-terminated when shorter.</param>
    public static byte[] Build(string version, byte imageMagic = ImageMagic, ushort chipId = Esp32ChipId, uint descriptorMagic = DescriptorMagic)
    {
        var image = new byte[24 + 8 + 256];
        image[0] = imageMagic;
        image[1] = 1; // segment count
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(12), chipId);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(24), 0x3f400020); // the segment's load address in DROM
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(28), 256); // the segment's length
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(32), descriptorMagic);
        var versionBytes = Encoding.ASCII.GetBytes(version);
        if (versionBytes.Length > 32)
            throw new ArgumentException("The app descriptor's version field holds 32 bytes.", nameof(version));
        versionBytes.CopyTo(image, 48);
        return image;
    }
}
