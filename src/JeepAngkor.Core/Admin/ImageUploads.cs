using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace JeepAngkor.Core.Admin;

/// <summary>
/// Rules for admin image uploads. Legacy: extension .gif/.jpg/.png only (taken from the visitor's file name),
/// original file name kept, upload refused when a file of that name existed, no size or content check.
/// New: same extensions, the first bytes must really be GIF/JPEG/PNG, a size limit, and a generated name
/// (short readable stem + random part) so names never collide and never contain paths or odd characters.
/// </summary>
public static class ImageUploadRules
{
    public const string NoFile = "Please first select a file image to upload...";   // legacy text
    public const string WrongType = "Only image files are allowed";                  // legacy text
    public const string NotAnImage = "The file is not a valid GIF, JPG or PNG image.";

    public static string TooLarge(long maxBytes) =>
        string.Create(CultureInfo.InvariantCulture, $"The image is too large ({maxBytes / (1024 * 1024)} MB at most).");

    static readonly Dictionary<string, string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".gif"] = ".gif",
        [".jpg"] = ".jpg",
        [".png"] = ".png",
    };

    /// <summary>Returns the normalized extension, or an error message.</summary>
    public static (string? Extension, string? Error) Check(string? fileName, long length, ReadOnlySpan<byte> head, long maxBytes)
    {
        if (string.IsNullOrWhiteSpace(fileName) || length <= 0)
        {
            return (null, NoFile);
        }
        if (!Extensions.TryGetValue(Path.GetExtension(fileName), out var ext))
        {
            return (null, WrongType);
        }
        if (length > maxBytes)
        {
            return (null, TooLarge(maxBytes));
        }
        var kind = Sniff(head);
        // A .jpg must contain a JPEG, and so on: a renamed HTML or script file is refused.
        if (kind is null || kind != ext)
        {
            return (null, NotAnImage);
        }
        return (ext, null);
    }

    /// <summary>".gif", ".jpg" or ".png" from the file's first bytes, or null.</summary>
    public static string? Sniff(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return ".png";
        }
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return ".jpg";
        }
        if (head.Length >= 6 && (head[..6].SequenceEqual("GIF87a"u8) || head[..6].SequenceEqual("GIF89a"u8)))
        {
            return ".gif";
        }
        return null;
    }

    /// <summary>
    /// "My Photo (1).JPG" → "my-photo-1-3f9a2c1d.jpg". At most 20 characters of stem plus 9 random characters,
    /// so the name fits the legacy 50-character columns (Db_slideshow.FileImage, Db_Tourlist.Tourstart).
    /// </summary>
    public static string GenerateName(string? originalName, string extension)
    {
        var stem = new StringBuilder();
        foreach (var c in Path.GetFileNameWithoutExtension(originalName ?? "").ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                stem.Append(c);
            }
            else if (stem.Length > 0 && stem[^1] != '-')
            {
                stem.Append('-');
            }
            if (stem.Length >= 20)
            {
                break;
            }
        }
        var s = stem.ToString().Trim('-');
        if (s.Length == 0)
        {
            s = "image";
        }
        return $"{s}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}{extension}";
    }
}
