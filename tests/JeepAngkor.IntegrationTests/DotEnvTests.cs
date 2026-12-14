using JeepAngkor.Web.Infrastructure;
using MySqlConnector;

namespace JeepAngkor.IntegrationTests;

public class DotEnvTests
{
    [Fact]
    public void Parses_keys_values_quotes_comments_and_export()
    {
        var pairs = DotEnv.Parse(
        [
            "# comment", "", "ASPNETCORE_ENVIRONMENT=Production", "export DB_NAME = jeepangkor ", "DB_PASSWORD=\"p@ss=word;x\"",
            "QUOTED='single'", "no-equals-line", "=nokey", "Section__Key=a=b",
        ]).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal("Production", pairs["ASPNETCORE_ENVIRONMENT"]);
        Assert.Equal("jeepangkor", pairs["DB_NAME"]);
        Assert.Equal("p@ss=word;x", pairs["DB_PASSWORD"]);
        Assert.Equal("single", pairs["QUOTED"]);
        Assert.Equal("a=b", pairs["Section__Key"]);
        Assert.Equal(5, pairs.Count);
    }

    [Fact]
    public void Builds_a_safe_connection_string_from_db_values()
    {
        var env = new Dictionary<string, string?> { ["DB_HOST"] = "db.local", ["DB_PORT"] = "3307", ["DB_NAME"] = "jeepangkor", ["DB_USER"] = "web", ["DB_PASSWORD"] = "a;b=c" };
        var cs = new MySqlConnectionStringBuilder(DotEnv.MySqlConnectionString(k => env.GetValueOrDefault(k))!);
        Assert.Equal(("db.local", 3307u, "jeepangkor", "web", "a;b=c"), (cs.Server, cs.Port, cs.Database, cs.UserID, cs.Password));
        Assert.Null(DotEnv.MySqlConnectionString(_ => null));
    }

    [Fact]
    public void Real_environment_variables_are_not_overwritten()
    {
        var dir = Directory.CreateTempSubdirectory("jeep-env-").FullName;
        try
        {
            File.WriteAllLines(Path.Combine(dir, ".env"), ["JEEP_TEST_A=fromfile", "JEEP_TEST_B=fromfile"]);
            Environment.SetEnvironmentVariable("JEEP_TEST_A", "real");
            Assert.Equal(Path.Combine(dir, ".env"), DotEnv.Load(dir));
            Assert.Equal("real", Environment.GetEnvironmentVariable("JEEP_TEST_A"));
            Assert.Equal("fromfile", Environment.GetEnvironmentVariable("JEEP_TEST_B"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JEEP_TEST_A", null);
            Environment.SetEnvironmentVariable("JEEP_TEST_B", null);
            Directory.Delete(dir, true);
        }
    }
}
