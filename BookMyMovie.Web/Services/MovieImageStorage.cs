namespace BookMyMovie.Web.Services;

public enum MovieImageKind
{
    Poster,
    Backdrop,
}

/// <summary>
/// Stores admin-uploaded movie artwork under App_Data/uploads/{posters|backdrops}, served at /uploads/...
/// Uploads stay outside wwwroot because MapStaticAssets only serves files known at build time.
/// (The demo artwork ships in wwwroot/images/movies and is never touched by this class.)
/// </summary>
public sealed class MovieImageStorage(IWebHostEnvironment environment, ILogger<MovieImageStorage> logger)
{
    private const string WebRoot = "/uploads/";

    public static string UploadsRoot(IWebHostEnvironment environment) =>
        Path.Combine(environment.ContentRootPath, "App_Data", "uploads");

    public static long MaxBytes(MovieImageKind kind) => kind == MovieImageKind.Poster ? 2 * 1024 * 1024 : 4 * 1024 * 1024;

    private static string Folder(MovieImageKind kind) => kind == MovieImageKind.Poster ? "posters" : "backdrops";

    public async Task<(string? WebPath, string? Error)> SaveAsync(IFormFile file, MovieImageKind kind, CancellationToken cancellationToken)
    {
        var label = kind == MovieImageKind.Poster ? "poster" : "backdrop";
        if (file.Length == 0)
        {
            return (null, $"The {label} file is empty.");
        }

        if (file.Length > MaxBytes(kind))
        {
            return (null, $"The {label} must be {MaxBytes(kind) / (1024 * 1024)} MB or smaller.");
        }

        // Trust the file's first bytes, not its name or the browser-supplied content type.
        var header = new byte[12];
        await using (var stream = file.OpenReadStream())
        {
            var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
            if (read < header.Length)
            {
                return (null, $"The {label} must be a JPG, PNG or WebP image.");
            }
        }

        var extension = DetectImageExtension(header);
        if (extension is null)
        {
            return (null, $"The {label} must be a JPG, PNG or WebP image.");
        }

        var directory = Path.Combine(UploadsRoot(environment), Folder(kind));
        Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await using (var target = File.Create(Path.Combine(directory, fileName)))
        {
            await file.CopyToAsync(target, cancellationToken);
        }

        return ($"{WebRoot}{Folder(kind)}/{fileName}", null);
    }

    /// <summary>Deletes a previously uploaded file. Paths outside /uploads (such as the bundled demo artwork) are ignored.</summary>
    public void Delete(string? webPath)
    {
        if (string.IsNullOrEmpty(webPath) || !webPath.StartsWith(WebRoot, StringComparison.Ordinal))
        {
            return;
        }

        var segments = webPath[WebRoot.Length..].Split('/');
        if (segments.Length != 2 || segments[0] is not ("posters" or "backdrops"))
        {
            return;
        }

        var fullPath = Path.Combine(UploadsRoot(environment), segments[0], Path.GetFileName(segments[1]));
        try
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Could not delete uploaded image {Path}", fullPath);
        }
    }

    private static string? DetectImageExtension(ReadOnlySpan<byte> header)
    {
        if (header[..3].SequenceEqual(new byte[] { 0xFF, 0xD8, 0xFF }))
        {
            return ".jpg";
        }

        if (header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return ".png";
        }

        if (header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return ".webp";
        }

        return null;
    }
}
