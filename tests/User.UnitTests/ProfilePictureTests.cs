using SkiaSharp;
using User.Domain.Entities;

namespace User.UnitTests;

public class ProfilePictureTests
{
    [Theory]
    [InlineData("image/gif")]
    [InlineData("text/plain")]
    [InlineData("image/jpeg")]
    public void UnsupportedAndSpoofedContentAreRejected(string contentType)
    {
        var content = contentType == "image/jpeg"
            ? new byte[] { 0xFF, 0xD8, 0x00, 0xD9 }
            : "GIF89a".Select(character => (byte)character).ToArray();
        var profile = new UserProfile("https://issuer.test", "person-a");
        var previous = new ProfilePictureReference(
            "profiles/person-a/current.png",
            ProfilePictureFormat.Png,
            100);
        profile.SetProfilePicture(previous);

        Assert.ThrowsAny<ArgumentException>(() =>
            ProfilePictureRules.Validate(new ProfilePictureUpload(contentType, content)));
        Assert.Same(previous, profile.ProfilePicture);
    }

    [Fact]
    public void OversizedContentIsRejectedWithoutChangingProfile()
    {
        var profile = new UserProfile("https://issuer.test", "person-a");
        var previous = new ProfilePictureReference(
            "profiles/person-a/current.webp",
            ProfilePictureFormat.WebP,
            100);
        profile.SetProfilePicture(previous);
        var content = new byte[ProfilePictureRules.MaximumSizeBytes + 1];

        Assert.Throws<ArgumentException>(() =>
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/webp", content)));
        Assert.Same(previous, profile.ProfilePicture);
    }

    [Fact]
    public void ValidDecodedImagesProduceDocumentedFormats()
    {
        Assert.Equal(
            ProfilePictureFormat.Jpeg,
            ProfilePictureRules.Validate(new ProfilePictureUpload(
                "image/jpeg",
                CreateImage("image/jpeg"))));

        Assert.Equal(
            ProfilePictureFormat.Png,
            ProfilePictureRules.Validate(new ProfilePictureUpload(
                "image/png",
                CreateImage("image/png"))));

        Assert.Equal(
            ProfilePictureFormat.WebP,
            ProfilePictureRules.Validate(new ProfilePictureUpload(
                "image/webp",
                CreateImage("image/webp"))));
    }

    [Fact]
    public void CorruptOrOversizedDimensionsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => ProfilePictureRules.Validate(
            new ProfilePictureUpload("image/jpeg", [0xFF, 0xD8, 0xFF, 0xD9])));

        Assert.Throws<ArgumentException>(() => ProfilePictureRules.Validate(
            new ProfilePictureUpload("image/png", CreateImage("image/png", ProfilePictureRules.MaximumDimension + 1, 1))));

        var animatedGif = CreateAnimatedGif();
        using var encoded = SKData.CreateCopy(animatedGif);
        using var codec = SKCodec.Create(encoded);
        Assert.NotNull(codec);
        Assert.Equal(2, codec.FrameCount);
        Assert.Throws<ArgumentException>(() => ProfilePictureRules.Validate(
            new ProfilePictureUpload("image/jpeg", animatedGif)));

    }

    private static byte[] CreateImage(string contentType, int width = 8, int height = 8)
    {
        var format = contentType switch
        {
            "image/jpeg" => SKEncodedImageFormat.Jpeg,
            "image/png" => SKEncodedImageFormat.Png,
            "image/webp" => SKEncodedImageFormat.Webp,
            _ => throw new ArgumentOutOfRangeException(nameof(contentType))
        };
        using var bitmap = new SKBitmap(width, height);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 100);
        return data.ToArray();
    }

    private static byte[] CreateAnimatedGif()
    {
        var singleFrame = Convert.FromBase64String("R0lGODlhAQABAAD/ACwAAAAAAQABAAACADs=");
        var firstFrameLength = singleFrame.Length - 1;
        var frameStart = 13;
        var frameLength = firstFrameLength - frameStart;
        var animated = new byte[firstFrameLength + frameLength + 1];
        singleFrame.AsSpan(0, firstFrameLength).CopyTo(animated);
        singleFrame.AsSpan(frameStart, frameLength).CopyTo(animated.AsSpan(firstFrameLength));
        animated[^1] = 0x3B;
        return animated;
    }
}
