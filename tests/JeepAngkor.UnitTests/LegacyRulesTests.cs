using JeepAngkor.AccessExport;
using JeepAngkor.Core.Layout;
using JeepAngkor.Core.Text;

namespace JeepAngkor.UnitTests;

public class LegacySlugTests
{
    [Theory]
    [InlineData("1 Day Tours", "1-day-tours")]
    [InlineData("Bike & Jeep", "bike-&-jeep")]   // menu rule does not touch "&"
    [InlineData(null, "")]                       // VB LCase(Nothing) = ""
    [InlineData("", "")]
    public void Menu_slug_matches_MasterPage_Display_tourmenu(string? title, string expected) =>
        Assert.Equal(expected, LegacySlug.ForMenu(title));

    [Theory]
    [InlineData("Angkor Complex & Sunrise", "angkor-complex-sunrise")] // "---" -> first "--" deleted -> "-"
    [InlineData("Angkor Complex  Sunrise", "angkor-complexsunrise")]   // "--" is deleted, not collapsed (legacy)
    [InlineData("A - B", "a-b")]
    [InlineData(null, "")]
    public void Package_slug_matches_legacy_replace_chain(string? text, string expected) =>
        Assert.Equal(expected, LegacySlug.ForPackage(text));
}

public class PhoneTests
{
    [Theory]
    [InlineData("+855 11 91 5555/12752368", "85511915555/12752368")] // legacy keeps the slash
    [InlineData(null, "")]
    public void Phone_dial_removes_spaces_and_plus_only(string? phone, string expected) =>
        Assert.Equal(expected, SiteLayoutService.PhoneDial(phone));
}

public class SqlLiteralTests
{
    [Theory]
    [InlineData("it's", @"'it\'s'")]
    [InlineData("a\r\nb", @"'a\r\nb'")]
    [InlineData(@"c:\x", @"'c:\\x'")]
    [InlineData("ក្រុង", "'ក្រុង'")]     // Khmer passes through unchanged (utf8mb4)
    public void Strings_are_escaped_losslessly(string value, string expected) =>
        Assert.Equal(expected, SqlWriter.Literal(value));

    [Fact]
    public void Null_bool_numbers_and_dates_use_invariant_format()
    {
        Assert.Equal("NULL", SqlWriter.Literal(null));
        Assert.Equal("1", SqlWriter.Literal(true));
        Assert.Equal("1.5", SqlWriter.Literal(1.5));
        Assert.Equal("'2024-12-29 08:05:00'", SqlWriter.Literal(new DateTime(2024, 12, 29, 8, 5, 0, DateTimeKind.Unspecified)));
    }
}
