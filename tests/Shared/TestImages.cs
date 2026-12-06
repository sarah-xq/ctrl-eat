namespace User.TestSupport;

/// <summary>
/// Deterministic, minimal but structurally complete image fixtures. They are
/// small enough to keep in source and are shared by the unit and integration
/// test projects.
/// </summary>
public static class TestImages
{
    private const string JpegBase64 =
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0a" +
        "HBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAABAAEBAREA/8QAFAABAAAAAAAA" +
        "AAAAAAAAAAAACf/EABQQAQAAAAAAAAAAAAAAAAAAAAD/2gAIAQEAAD8AVN//2Q==";

    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    private const string WebPBase64 =
        "UklGRiYAAABXRUJQVlA4IBoAAAAwAQCdASoBAAEAAUAmJaQAA3AA/v89WAAAAA==";

    /// <summary>A complete 1x1 JPEG image.</summary>
    public static byte[] Jpeg() => Convert.FromBase64String(JpegBase64);

    /// <summary>A complete 1x1 PNG image.</summary>
    public static byte[] Png() => Convert.FromBase64String(PngBase64);

    /// <summary>A complete 1x1 lossy WebP image.</summary>
    public static byte[] WebP() => Convert.FromBase64String(WebPBase64);

    /// <summary>
    /// A structurally complete JPEG of exactly <paramref name="size"/> bytes.
    /// Comment segments pad the header before the real image data.
    /// </summary>
    public static byte[] JpegOfSize(int size)
    {
        var image = Jpeg();
        var body = image.AsSpan(2).ToArray();
        var padding = size - 2 - body.Length;
        if (padding < 4)
        {
            throw new ArgumentOutOfRangeException(
                nameof(size),
                "The requested size must fit the JPEG body and at least one comment segment.");
        }

        using var buffer = new MemoryStream(size);
        buffer.WriteByte(0xFF);
        buffer.WriteByte(0xD8);

        var remaining = padding;
        while (remaining > 0)
        {
            // 0xFF 0xFE, a two-byte length field, then up to 65533 payload bytes.
            var segmentBytes = Math.Min(remaining, 65537);
            if (remaining - segmentBytes is > 0 and < 4)
            {
                segmentBytes -= 4 - (remaining - segmentBytes);
            }

            var lengthField = segmentBytes - 2;
            buffer.WriteByte(0xFF);
            buffer.WriteByte(0xFE);
            buffer.WriteByte((byte)(lengthField >> 8));
            buffer.WriteByte((byte)(lengthField & 0xFF));
            for (var index = 4; index < segmentBytes; index++)
            {
                buffer.WriteByte(0x00);
            }

            remaining -= segmentBytes;
        }

        buffer.Write(body);
        return buffer.ToArray();
    }
}
