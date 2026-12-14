using MySqlConnector;

namespace JeepAngkor.Web.Infrastructure;

/// <summary>
/// Reads a <c>.env</c> file (requested 2026-12-14) into environment variables before the host starts, so it can set
/// <c>ASPNETCORE_ENVIRONMENT</c> and any setting (<c>Section__Key=value</c>). A variable that is already set in the real
/// environment (IIS, the app pool, the shell) is never overwritten. No library is needed.
/// Format: <c>KEY=value</c> per line; blank lines and lines starting with <c>#</c> are skipped; an optional
/// <c>export </c> prefix and matching single or double quotes around the value are removed.
/// </summary>
public static class DotEnv
{
    public const string FileName = ".env";

    /// <summary>Loads the first .env found in <paramref name="folders"/>. Returns its path, or null when there is none.</summary>
    public static string? Load(params string[] folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.Combine(folder, FileName);
            if (!File.Exists(path))
            {
                continue;
            }
            foreach (var (key, value) in Parse(File.ReadAllLines(path)))
            {
                if (Environment.GetEnvironmentVariable(key) is null)
                {
                    Environment.SetEnvironmentVariable(key, value);
                }
            }
            return path;
        }
        return null;
    }

    public static IEnumerable<(string Key, string Value)> Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }
            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line[7..].TrimStart();
            }
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
            {
                value = value[1..^1];
            }
            yield return (key, value);
        }
    }

    /// <summary>
    /// Builds the MySQL connection string from DB_HOST, DB_PORT, DB_NAME, DB_USER and DB_PASSWORD when
    /// ConnectionStrings:JeepAngkor is not set. Null when DB_NAME is missing.
    /// </summary>
    public static string? MySqlConnectionString(Func<string, string?> get)
    {
        ArgumentNullException.ThrowIfNull(get);
        var name = get("DB_NAME");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }
        var b = new MySqlConnectionStringBuilder
        {
            Server = string.IsNullOrWhiteSpace(get("DB_HOST")) ? "127.0.0.1" : get("DB_HOST"),
            Port = uint.TryParse(get("DB_PORT"), out var port) ? port : 3306,
            Database = name,
            UserID = get("DB_USER") ?? "",
            Password = get("DB_PASSWORD") ?? "",
            CharacterSet = "utf8mb4",
        };
        return b.ConnectionString;
    }
}
