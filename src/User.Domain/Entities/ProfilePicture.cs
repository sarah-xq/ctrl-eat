using System.Buffers.Binary;
using System.Text;

namespace User.Domain.Entities;

public enum ProfilePictureFormat
{
    Jpeg,
    Png,
    WebP
}

public sealed record ProfilePictureReference(
    string StorageKey,
    ProfilePictureFormat Format,
    long SizeBytes);

public sealed record ProfilePictureUpload(
    string ContentType,
    byte[] Content);

public interface IProfilePictureStorage
{
    Task<ProfilePictureReference> StoreAsync(
        string accountKey,
        ProfilePictureUpload upload,
        CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(
        ProfilePictureReference picture,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        ProfilePictureReference picture,
        CancellationToken cancellationToken);
}

public static class ProfilePictureRules
{
    public const long MaximumSizeBytes = 5 * 1024 * 1024;

    private const byte JpegStartOfImage = 0xD8;
    private const byte JpegEndOfImage = 0xD9;
    private const byte JpegStartOfScan = 0xDA;

    public static ProfilePictureFormat Validate(ProfilePictureUpload upload)
    {
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(upload.Content);

        if (upload.Content.Length == 0 || upload.Content.LongLength > MaximumSizeBytes)
        {
            throw new ArgumentException(
                $"Profile pictures must contain 1-{MaximumSizeBytes} bytes.",
                nameof(upload));
        }

        var format = UploadFormat(upload.ContentType);
        if (!IsCompleteImage(upload.Content, format))
        {
            throw new ArgumentException(
                "The content is not a complete, supported profile image.",
                nameof(upload));
        }

        return format;
    }

    public static void ValidateReference(ProfilePictureReference picture)
    {
        ArgumentNullException.ThrowIfNull(picture);

        if (string.IsNullOrWhiteSpace(picture.StorageKey))
        {
            throw new ArgumentException("A profile-picture storage key is required.", nameof(picture));
        }

        if (picture.SizeBytes is <= 0 or > MaximumSizeBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(picture),
                $"Profile picture size must be 1-{MaximumSizeBytes} bytes.");
        }

        if (!Enum.IsDefined(picture.Format))
        {
            throw new ArgumentOutOfRangeException(
                nameof(picture),
                "Unsupported profile-picture format.");
        }
    }

    public static ProfilePictureFormat UploadFormat(string contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("An image content type is required.", nameof(contentType));
        }

        var normalized = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        return normalized switch
        {
            "image/jpeg" => ProfilePictureFormat.Jpeg,
            "image/png" => ProfilePictureFormat.Png,
            "image/webp" => ProfilePictureFormat.WebP,
            _ => throw new ArgumentException(
                "Only JPEG, PNG, and WebP profile pictures are supported.",
                nameof(contentType))
        };
    }

    /// <summary>
    /// Walks the container structure of the declared format. A matching leading
    /// signature or file extension is not treated as an image on its own: the
    /// complete structure must be present and consistent.
    /// </summary>
    public static bool IsCompleteImage(ReadOnlySpan<byte> content, ProfilePictureFormat format) =>
        format switch
        {
            ProfilePictureFormat.Jpeg => IsCompleteJpeg(content),
            ProfilePictureFormat.Png => IsCompletePng(content),
            ProfilePictureFormat.WebP => IsCompleteWebP(content),
            _ => false
        };

    private static bool IsCompleteJpeg(ReadOnlySpan<byte> content)
    {
        if (content.Length < 4 || content[0] != 0xFF || content[1] != JpegStartOfImage)
        {
            return false;
        }

        var index = 2;
        var foundFrame = false;
        var foundScan = false;

        while (index < content.Length)
        {
            if (content[index] != 0xFF)
            {
                return false;
            }

            while (index < content.Length && content[index] == 0xFF)
            {
                index++;
            }

            if (index >= content.Length)
            {
                return false;
            }

            var marker = content[index++];

            if (marker == JpegEndOfImage)
            {
                // The image is only complete when the end marker closes the file.
                return foundFrame && foundScan && index == content.Length;
            }

            if (marker == 0x00)
            {
                return false;
            }

            // TEM and RST0-RST7 and SOI markers have no length field.
            if (marker == 0x01 || marker is >= 0xD0 and <= JpegStartOfImage)
            {
                continue;
            }

            if (index + 2 > content.Length)
            {
                return false;
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(content[index..]);
            if (segmentLength < 2 || (long)index + segmentLength > content.Length)
            {
                return false;
            }

            if (IsStartOfFrame(marker))
            {
                var precision = content[index + 2];
                var height = BinaryPrimitives.ReadUInt16BigEndian(content[(index + 3)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(content[(index + 5)..]);
                var components = content[index + 7];
                if (segmentLength < 8
                    || precision == 0
                    || width == 0
                    || height == 0
                    || components is 0 or > 4)
                {
                    return false;
                }

                foundFrame = true;
                index += segmentLength;
                continue;
            }

            index += segmentLength;

            if (marker == JpegStartOfScan)
            {
                if (!foundFrame)
                {
                    return false;
                }

                foundScan = true;
                while (index < content.Length - 1)
                {
                    if (content[index] != 0xFF)
                    {
                        index++;
                        continue;
                    }

                    var next = content[index + 1];
                    if (next == 0x00 || next is >= 0xD0 and <= 0xD7)
                    {
                        // Stuffed byte or restart marker inside the entropy data.
                        index += 2;
                        continue;
                    }

                    if (next == 0xFF)
                    {
                        index++;
                        continue;
                    }

                    break;
                }

                if (index >= content.Length)
                {
                    return false;
                }
            }
        }

        return false;
    }

    private static bool IsCompletePng(ReadOnlySpan<byte> content)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (content.Length < 8 + 25 + 12 || !content[..8].SequenceEqual(signature))
        {
            return false;
        }

        var index = 8;
        var foundHeader = false;
        var foundData = false;

        while (index + 12 <= content.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(content[index..]);
            if ((long)index + 12 + length > content.Length)
            {
                return false;
            }

            var type = content.Slice(index + 4, 4);
            if (!IsAsciiLetters(type))
            {
                return false;
            }

            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(content[(index + 8 + (int)length)..]);
            if (ComputeCrc32(content.Slice(index + 4, (int)length + 4)) != expectedCrc)
            {
                return false;
            }

            if (!foundHeader)
            {
                if (length != 13 || !type.SequenceEqual("IHDR"u8))
                {
                    return false;
                }

                var width = BinaryPrimitives.ReadUInt32BigEndian(content[(index + 8)..]);
                var height = BinaryPrimitives.ReadUInt32BigEndian(content[(index + 12)..]);
                var bitDepth = content[index + 16];
                var colorType = content[index + 17];
                if (width == 0
                    || height == 0
                    || bitDepth is not (1 or 2 or 4 or 8 or 16)
                    || colorType is not (0 or 2 or 3 or 4 or 6))
                {
                    return false;
                }

                foundHeader = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                foundData = true;
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                return length == 0 && foundData && index + 12 == content.Length;
            }

            index += 12 + (int)length;
        }

        return false;
    }

    private static bool IsCompleteWebP(ReadOnlySpan<byte> content)
    {
        if (content.Length < 20
            || !content[..4].SequenceEqual("RIFF"u8)
            || !content.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return false;
        }

        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(content[4..]);
        if (riffSize != (uint)(content.Length - 8))
        {
            return false;
        }

        var chunkType = content.Slice(12, 4);
        var chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(content[16..]);
        if (chunkSize == 0 || 20L + chunkSize > content.Length)
        {
            return false;
        }

        var payload = content.Slice(20, (int)chunkSize);

        if (chunkType.SequenceEqual("VP8L"u8))
        {
            return payload.Length >= 5 && payload[0] == 0x2F;
        }

        if (chunkType.SequenceEqual("VP8 "u8))
        {
            return payload.Length >= 10
                && payload[3] == 0x9D
                && payload[4] == 0x01
                && payload[5] == 0x2A;
        }

        if (chunkType.SequenceEqual("VP8X"u8))
        {
            if (payload.Length != 10)
            {
                return false;
            }

            // VP8X encodes each canvas dimension minus one.
            var width = 1L + (payload[4] | (payload[5] << 8) | (payload[6] << 16));
            var height = 1L + (payload[7] | (payload[8] << 8) | (payload[9] << 16));
            return width * height <= uint.MaxValue && content.Length > 20 + payload.Length;
        }

        return false;
    }

    private static bool IsStartOfFrame(byte marker) =>
        marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;

    private static bool IsAsciiLetters(ReadOnlySpan<byte> value)
    {
        foreach (var character in value)
        {
            if (character is not (>= (byte)'A' and <= (byte)'Z')
                and not (>= (byte)'a' and <= (byte)'z'))
            {
                return false;
            }
        }

        return true;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
