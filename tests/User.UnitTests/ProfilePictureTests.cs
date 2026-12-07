using User.Domain.Entities;
using User.TestSupport;

namespace User.UnitTests;

public class ProfilePictureTests
{
    [Fact]
    public void CompleteJpegPngAndWebPImagesProduceDocumentedFormats()
    {
        Assert.Equal(
            ProfilePictureFormat.Jpeg,
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/jpeg", TestImages.Jpeg())));
        Assert.Equal(
            ProfilePictureFormat.Png,
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/png", TestImages.Png())));
        Assert.Equal(
            ProfilePictureFormat.WebP,
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/webp", TestImages.WebP())));
    }

    [Fact]
    public void OnePixelExtendedWebPIsAccepted()
    {
        var image = Convert.FromBase64String("UklGRjgAAABXRUJQVlA4WAoAAAAAAAAAAAAAAAAAVlA4IBoAAAAwAQCdASoBAAEAAUAmJaQAA3AA/v89WAAAAA==");
        Assert.Equal(ProfilePictureFormat.WebP,
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/webp", image)));
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("text/plain")]
    [InlineData("")]
    public void UnsupportedContentTypesAreRejected(string contentType)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            ProfilePictureRules.Validate(new ProfilePictureUpload(contentType, TestImages.Jpeg())));
    }

    [Fact]
    public void HeadersWithoutImageDataAreRejected()
    {
        // Start/end markers with no frame or scan.
        Assert.False(ProfilePictureRules.IsCompleteImage(
            [0xFF, 0xD8, 0xFF, 0xD9],
            ProfilePictureFormat.Jpeg));

        // PNG signature plus an IEND marker is not a PNG image.
        Assert.False(ProfilePictureRules.IsCompleteImage(
            [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 0, 73, 69, 78, 68],
            ProfilePictureFormat.Png));

        // RIFF/WEBP container header without a complete chunk.
        Assert.False(ProfilePictureRules.IsCompleteImage(
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 4, 0, 0, 0,
             (byte)'W', (byte)'E', (byte)'B', (byte)'P'],
            ProfilePictureFormat.WebP));
    }

    [Fact]
    public void TruncatedAndTrailingDataAreRejected()
    {
        var jpeg = TestImages.Jpeg();
        Assert.False(ProfilePictureRules.IsCompleteImage(jpeg[..^2], ProfilePictureFormat.Jpeg));
        Assert.False(ProfilePictureRules.IsCompleteImage(
            [.. jpeg, 0x00],
            ProfilePictureFormat.Jpeg));

        var png = TestImages.Png();
        Assert.False(ProfilePictureRules.IsCompleteImage(png[..^12], ProfilePictureFormat.Png));

        var webp = TestImages.WebP();
        Assert.False(ProfilePictureRules.IsCompleteImage(webp[..^4], ProfilePictureFormat.WebP));
    }

    [Fact]
    public void CorruptedPngChunkDataIsRejected()
    {
        var png = TestImages.Png();
        var corrupted = (byte[])png.Clone();
        corrupted[20] ^= 0xFF; // Flip compressed image data without updating the CRC.
        Assert.False(ProfilePictureRules.IsCompleteImage(corrupted, ProfilePictureFormat.Png));
    }

    [Fact]
    public void ContentMustMatchItsDeclaredFormat()
    {
        Assert.False(ProfilePictureRules.IsCompleteImage(
            TestImages.Png(),
            ProfilePictureFormat.Jpeg));
        Assert.False(ProfilePictureRules.IsCompleteImage(
            TestImages.Jpeg(),
            ProfilePictureFormat.WebP));
    }

    [Fact]
    public void SpoofedContentIsRejectedWithoutChangingProfile()
    {
        var profile = new UserProfile("https://issuer.test", "person-a");
        var previous = new ProfilePictureReference(
            "profiles/person-a/current.png",
            ProfilePictureFormat.Png,
            100);
        profile.SetProfilePicture(previous);

        var gif = "GIF89a"u8.ToArray();
        Assert.ThrowsAny<ArgumentException>(() =>
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/jpeg", gif)));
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
    public void PaddedImageAtTheDocumentedLimitIsComplete()
    {
        var image = TestImages.JpegOfSize((int)ProfilePictureRules.MaximumSizeBytes);

        Assert.Equal(ProfilePictureRules.MaximumSizeBytes, image.Length);
        Assert.Equal(
            ProfilePictureFormat.Jpeg,
            ProfilePictureRules.Validate(new ProfilePictureUpload("image/jpeg", image)));
    }
}
