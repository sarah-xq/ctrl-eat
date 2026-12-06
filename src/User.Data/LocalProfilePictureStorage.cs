using System.Security.Cryptography;
using System.Text;
using User.Domain.Entities;

namespace User.Data;

public sealed class LocalProfilePictureStorage : IProfilePictureStorage
{
    private const int AccountHashLength = 64;
    private const int ObjectSuffixLength = 32;

    private readonly string rootPath;

    public LocalProfilePictureStorage(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("Profile picture storage path is required.", nameof(rootPath));
        }

        this.rootPath = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(this.rootPath);
    }

    public async Task<ProfilePictureReference> StoreAsync(
        string accountKey,
        ProfilePictureUpload upload,
        CancellationToken cancellationToken)
    {
        var format = ProfilePictureRules.Validate(upload);
        var extension = format switch
        {
            ProfilePictureFormat.Jpeg => "jpg",
            ProfilePictureFormat.Png => "png",
            ProfilePictureFormat.WebP => "webp",
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        var accountHash = Hash(accountKey);

        // Every store gets its own object name. A replacement therefore never
        // overwrites the object that the saved profile still references.
        var objectName = $"{accountHash}-{Guid.NewGuid():N}.{extension}";
        var filePath = Path.Combine(rootPath, objectName);
        var temporaryPath = Path.Combine(rootPath, $".{objectName}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous))
            {
                await stream.WriteAsync(upload.Content, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            // Publish only complete bytes so a reader never observes a partial image.
            File.Move(temporaryPath, filePath, overwrite: false);
        }
        catch
        {
            DeleteIfPresent(temporaryPath);
            throw;
        }

        return new ProfilePictureReference(objectName, format, upload.Content.LongLength);
    }

    public Task<Stream?> OpenReadAsync(
        ProfilePictureReference picture,
        CancellationToken cancellationToken)
    {
        ProfilePictureRules.ValidateReference(picture);
        var filePath = ResolveObjectPath(picture.StorageKey);

        Stream? stream = File.Exists(filePath)
            ? new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
            : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(
        ProfilePictureReference picture,
        CancellationToken cancellationToken)
    {
        ProfilePictureRules.ValidateReference(picture);
        var filePath = ResolveObjectPath(picture.StorageKey);
        DeleteIfPresent(filePath);
        return Task.CompletedTask;
    }

    private string ResolveObjectPath(string storageKey)
    {
        if (!IsSafeObjectName(storageKey))
        {
            throw new InvalidOperationException("Invalid profile picture storage key.");
        }

        return Path.Combine(rootPath, storageKey);
    }

    private static bool IsSafeObjectName(string storageKey)
    {
        var extensionStart = storageKey.LastIndexOf('.');
        if (extensionStart <= 0)
        {
            return false;
        }

        var extension = storageKey[(extensionStart + 1)..];
        if (extension is not ("jpg" or "png" or "webp"))
        {
            return false;
        }

        var name = storageKey[..extensionStart];
        var suffixStart = name.IndexOf('-');
        var accountPart = suffixStart < 0 ? name : name[..suffixStart];
        if (accountPart.Length != AccountHashLength || !IsLowerHex(accountPart))
        {
            return false;
        }

        if (suffixStart < 0)
        {
            // Keys written before unique object names are still readable.
            return true;
        }

        var objectPart = name[(suffixStart + 1)..];
        return objectPart.Length == ObjectSuffixLength && IsLowerHex(objectPart);
    }

    private static bool IsLowerHex(string value) =>
        value.All(char.IsAsciiHexDigitLower);

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static void DeleteIfPresent(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Cleanup is best effort; the caller reports the primary failure.
        }
        catch (UnauthorizedAccessException)
        {
            // Cleanup is best effort; the caller reports the primary failure.
        }
    }
}
