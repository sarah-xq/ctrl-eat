using User.Data;
using User.Domain.Entities;

namespace User.UnitTests;

public sealed class ProfilePictureStorageTests : IDisposable
{
    private static readonly byte[] FirstJpeg = [0xFF, 0xD8, 0x01, 0x02, 0xFF, 0xD9];
    private static readonly byte[] SecondJpeg = [0xFF, 0xD8, 0x03, 0x04, 0xFF, 0xD9];

    private readonly string directory = Path.Combine(
        Path.GetTempPath(),
        $"ctrleat-storage-{Guid.NewGuid():N}");

    private LocalProfilePictureStorage CreateStorage() => new(directory);

    [Fact]
    public async Task ReplacingSameFormatKeepsPreviousObjectReadable()
    {
        var storage = CreateStorage();
        const string accountKey = "https://issuer.test\nperson-a";

        var first = await storage.StoreAsync(
            accountKey,
            new ProfilePictureUpload("image/jpeg", FirstJpeg),
            CancellationToken.None);
        var second = await storage.StoreAsync(
            accountKey,
            new ProfilePictureUpload("image/jpeg", SecondJpeg),
            CancellationToken.None);

        Assert.NotEqual(first.StorageKey, second.StorageKey);
        Assert.Equal(FirstJpeg, await ReadAllAsync(storage, first));
        Assert.Equal(SecondJpeg, await ReadAllAsync(storage, second));

        // Deleting the replacement must not remove the image the profile still references.
        await storage.DeleteAsync(second, CancellationToken.None);
        Assert.Equal(FirstJpeg, await ReadAllAsync(storage, first));
    }

    [Fact]
    public async Task UnsafeStorageKeysAreRejected()
    {
        var storage = CreateStorage();
        foreach (var key in new[]
        {
            "../escape.jpg",
            "not-a-hash.jpg",
            new string('a', 64) + ".gif",
            new string('a', 63) + ".jpg",
            new string('A', 64) + ".jpg",
            new string('a', 64) + "-short.jpg"
        })
        {
            var reference = new ProfilePictureReference(key, ProfilePictureFormat.Jpeg, 6);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => storage.OpenReadAsync(reference, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => storage.DeleteAsync(reference, CancellationToken.None));
        }
    }

    private static async Task<byte[]> ReadAllAsync(
        IProfilePictureStorage storage,
        ProfilePictureReference reference)
    {
        await using var stream = await storage.OpenReadAsync(reference, CancellationToken.None);
        Assert.NotNull(stream);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
