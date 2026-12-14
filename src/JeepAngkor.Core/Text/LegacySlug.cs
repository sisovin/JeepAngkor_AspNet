namespace JeepAngkor.Core.Text;

/// <summary>
/// URL "title" slugs exactly as the legacy VB code built them. The legacy site used two different rules,
/// and both are kept so existing links and search results stay identical.
/// </summary>
public static class LegacySlug
{
    /// <summary>
    /// Menu and home tour links (MasterPage.Display_tourmenu, Default.Display_tours):
    /// <c>LCase(title).Replace(" ", "-")</c>. VB's LCase(Nothing) returns "", so null gives "".
    /// </summary>
    public static string ForMenu(string? title) =>
        (title ?? string.Empty).ToLowerInvariant().Replace(" ", "-", StringComparison.Ordinal);

    /// <summary>
    /// Package links (tour/tour-detail/booking):
    /// <c>LCase(s).Replace(" ", "-").Replace("&amp;", "-").Replace("--", "")</c>.
    /// Note the last step removes a double hyphen entirely instead of collapsing it; that is legacy behavior.
    /// </summary>
    public static string ForPackage(string? text) =>
        (text ?? string.Empty).ToLowerInvariant()
            .Replace(" ", "-", StringComparison.Ordinal)
            .Replace("&", "-", StringComparison.Ordinal)
            .Replace("--", "", StringComparison.Ordinal);
}
