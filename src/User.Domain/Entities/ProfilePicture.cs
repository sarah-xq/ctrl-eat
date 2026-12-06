using SkiaSharp;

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
    public const int MaximumDimension = 4096;
    public const long MaximumPixelCount = 16_777_216;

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
        using var encoded = SKData.CreateCopy(upload.Content);
        using var codec = SKCodec.Create(encoded);
        if (codec is null)
        {
            throw new ArgumentException("The content is not a supported image.", nameof(upload));
        }

        if (codec.FrameCount > 1)
        {
            throw new ArgumentException(
                "Animated profile pictures are not supported.",
                nameof(upload));
        }

        var decodedFormat = codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Jpeg => ProfilePictureFormat.Jpeg,
            SKEncodedImageFormat.Png => ProfilePictureFormat.Png,
            SKEncodedImageFormat.Webp => ProfilePictureFormat.WebP,
            _ => (ProfilePictureFormat?)null
        };
        if (decodedFormat != format)
        {
            throw new ArgumentException("The image content does not match its declared format.", nameof(upload));
        }

        var info = codec.Info;
        if (info.Width is <= 0 or > MaximumDimension
            || info.Height is <= 0 or > MaximumDimension
            || (long)info.Width * info.Height > MaximumPixelCount)
        {
            throw new ArgumentException("The image dimensions, frame count, or structure are not supported.", nameof(upload));
        }

        using var decoded = new SKBitmap(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            throw new ArgumentException("The image data could not be completely decoded.", nameof(upload));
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

}
