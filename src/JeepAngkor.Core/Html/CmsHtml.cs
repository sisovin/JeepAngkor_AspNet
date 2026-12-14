using AngleSharp.Dom;
using Ganss.Xss;

namespace JeepAngkor.Core.Html;

/// <summary>
/// Allowlist sanitizer for the admin-edited HTML blocks (Db_Home, tour descriptions, itineraries).
/// The legacy site wrote these blocks raw. They legitimately contain YouTube / Google Maps iframes
/// and the TripAdvisor widget scripts, so those hosts are allowed; any other script or iframe,
/// inline script, event-handler attribute or javascript: URL is removed.
/// </summary>
public interface ICmsHtmlSanitizer
{
    string Sanitize(string? html);
}

public sealed class CmsHtmlSanitizer : ICmsHtmlSanitizer
{
    static readonly string[] FrameHosts =
    [
        "www.youtube.com", "youtube.com", "www.youtube-nocookie.com",
        "www.google.com", "maps.google.com",
        "www.facebook.com",
        "www.tripadvisor.com",
    ];

    static readonly string[] ScriptHosts = ["www.tripadvisor.com", "www.jscache.com"];

    readonly HtmlSanitizer _sanitizer;

    public CmsHtmlSanitizer()
    {
        var options = new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(HtmlSanitizerDefaults.AllowedTags, StringComparer.OrdinalIgnoreCase) { "iframe", "script" },
            AllowedAttributes = new HashSet<string>(HtmlSanitizerDefaults.AllowedAttributes, StringComparer.OrdinalIgnoreCase)
            {
                "class", "id", "style", "target", "allowfullscreen", "frameborder", "allow", "referrerpolicy",
                "loading", "async", "data-src", "scrolling", "marginheight", "marginwidth",
            },
            AllowedCssProperties = new HashSet<string>(HtmlSanitizerDefaults.AllowedCssProperties, StringComparer.OrdinalIgnoreCase),
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto", "tel" },
            UriAttributes = new HashSet<string>(HtmlSanitizerDefaults.UriAttributes, StringComparer.OrdinalIgnoreCase),
        };
        _sanitizer = new HtmlSanitizer(options) { AllowDataAttributes = true };
        _sanitizer.PostProcessNode += (_, e) =>
        {
            if (e.Node is not IElement el) return;
            switch (el.LocalName)
            {
                case "iframe" when !HostAllowed(el.GetAttribute("src"), FrameHosts):
                    el.Remove();
                    break;
                case "script" when el.TextContent.Trim().Length > 0 || !HostAllowed(el.GetAttribute("src"), ScriptHosts):
                    el.Remove();
                    break;
            }
        };
    }

    public string Sanitize(string? html) =>
        string.IsNullOrEmpty(html) ? string.Empty : _sanitizer.Sanitize(html);

    static bool HostAllowed(string? src, string[] hosts) =>
        Uri.TryCreate(src, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);
}
