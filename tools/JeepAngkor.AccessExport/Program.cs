// One-time migration tool: legacy Access (.mdb) -> MySQL (utf8mb4).
//
//   export    <path-to.mdb> <output-dir>         writes 01_schema.sql and 02_data.sql
//   reconcile <path-to.mdb>                      compares every cell with MySQL
//
// The source .mdb is never opened in place: it is copied to a temp folder first,
// so the Jet driver cannot create a lock file or change anything next to the legacy site.
// reconcile reads the MySQL connection string from the JEEPANGKOR_MIGRATION_CS environment
// variable (never from a file or the command line, so it does not end up in shell history).
using System.Data;
using System.Data.Odbc;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using JeepAngkor.AccessExport;
using MySqlConnector;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("The Access ODBC driver is only available on Windows.");
    return 2;
}

if (args.Length < 2 || args[0] is not ("export" or "reconcile") || (args[0] == "export" && args.Length < 3))
{
    Console.Error.WriteLine("usage: export <db.mdb> <outdir> | reconcile <db.mdb>");
    return 2;
}

var copy = AccessSource.CopyToTemp(args[1]);
try
{
    using var access = AccessSource.Open(copy);
    var tables = AccessSource.ReadTables(access);

    if (args[0] == "export")
    {
        Directory.CreateDirectory(args[2]);
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(Path.Combine(args[2], "01_schema.sql"), SqlWriter.Schema(tables), utf8);
        await using (var w = new StreamWriter(Path.Combine(args[2], "02_data.sql"), false, utf8))
            SqlWriter.Data(access, tables, w);
        foreach (var t in tables) Console.WriteLine($"{t.Name,-36} {t.RowCount,6} rows");
        Console.WriteLine($"OK: {tables.Count} tables exported to {args[2]}");
        return 0;
    }

    var cs = Environment.GetEnvironmentVariable("JEEPANGKOR_MIGRATION_CS");
    if (string.IsNullOrWhiteSpace(cs))
    {
        Console.Error.WriteLine("Set JEEPANGKOR_MIGRATION_CS to the MySQL connection string first.");
        return 2;
    }
    await using var mysql = new MySqlConnection(cs);
    await mysql.OpenAsync();
    var result = await Reconciler.RunAsync(access, mysql, tables);
    Console.WriteLine($"Tables: {result.Tables}, rows: {result.Rows}, cells: {result.Cells}, differences: {result.Differences}");
    return result.Differences == 0 ? 0 : 1;
}
finally
{
    AccessSource.DeleteTemp(copy);
}

namespace JeepAngkor.AccessExport
{
    public sealed record ColumnInfo(string Name, Type Type, int Size, bool IsLong, bool IsKey, bool IsAuto, bool Nullable);
    public sealed record TableInfo(string Name, IReadOnlyList<ColumnInfo> Columns, int RowCount)
    {
        public ColumnInfo? Key => Columns.Count(c => c.IsKey) == 1 ? Columns.Single(c => c.IsKey) : null;
    }

    [SupportedOSPlatform("windows")]
    public static class AccessSource
    {
        public static string CopyToTemp(string source)
        {
            if (!File.Exists(source)) throw new FileNotFoundException("Access file not found", source);
            var dir = Path.Combine(Path.GetTempPath(), "jeepangkor-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, "source.mdb");
            File.Copy(source, dest);
            return dest;
        }

        public static void DeleteTemp(string copy)
        {
            OdbcConnection.ReleaseObjectPool();
            try { Directory.Delete(Path.GetDirectoryName(copy)!, recursive: true); } catch (IOException) { }
        }

        public static OdbcConnection Open(string mdb)
        {
            var cn = new OdbcConnection($"Driver={{Microsoft Access Driver (*.mdb, *.accdb)}};Dbq={mdb};ReadOnly=1;");
            cn.Open();
            return cn;
        }

        public static List<TableInfo> ReadTables(OdbcConnection cn)
        {
            var names = cn.GetSchema("Tables").Rows.Cast<DataRow>()
                .Where(r => (string)r["TABLE_TYPE"] == "TABLE")
                .Select(r => (string)r["TABLE_NAME"])
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var list = new List<TableInfo>();
            foreach (var name in names)
            {
                using var cmd = cn.CreateCommand();
                cmd.CommandText = $"SELECT * FROM [{name}] WHERE 1=0";
                List<ColumnInfo> cols;
                using (var r = cmd.ExecuteReader(CommandBehavior.KeyInfo))
                {
                    cols = r.GetSchemaTable()!.Rows.Cast<DataRow>().Select(c => new ColumnInfo(
                        (string)c["ColumnName"], (Type)c["DataType"], (int)c["ColumnSize"],
                        c["IsLong"] is true, c["IsKey"] is true, c["IsAutoIncrement"] is true,
                        c["AllowDBNull"] is true)).ToList();
                }
                cmd.CommandText = $"SELECT COUNT(*) FROM [{name}]";
                list.Add(new TableInfo(name, cols, Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture)));
            }
            return list;
        }

        public static string SelectAll(TableInfo t) =>
            $"SELECT {string.Join(", ", t.Columns.Select(c => $"[{c.Name}]"))} FROM [{t.Name}]" +
            (t.Key is { } k ? $" ORDER BY [{k.Name}]" : "");
    }

    public static class SqlWriter
    {
        public static string MySqlType(ColumnInfo c)
        {
            if (c.Type == typeof(string))
                return c.IsLong || c.Size > 255 ? "MEDIUMTEXT" : $"VARCHAR({c.Size})";
            if (c.Type == typeof(int)) return "INT";
            if (c.Type == typeof(short)) return "SMALLINT";
            if (c.Type == typeof(byte)) return "TINYINT UNSIGNED";
            if (c.Type == typeof(bool)) return "TINYINT(1)";
            if (c.Type == typeof(DateTime)) return "DATETIME";
            if (c.Type == typeof(double)) return "DOUBLE";
            if (c.Type == typeof(float)) return "FLOAT";
            if (c.Type == typeof(decimal)) return "DECIMAL(19,4)";
            if (c.Type == typeof(Guid)) return "CHAR(38)";
            throw new NotSupportedException($"Column {c.Name}: Access type {c.Type} has no mapping");
        }

        public static string Schema(IEnumerable<TableInfo> tables)
        {
            var sb = new StringBuilder();
            sb.AppendLine("-- Generated by JeepAngkor.AccessExport from the legacy ASPNetDB.mdb. Table and column names are kept as in Access.");
            sb.AppendLine("SET NAMES utf8mb4;");
            foreach (var t in tables)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"DROP TABLE IF EXISTS `{t.Name}`;");
                sb.AppendLine(CultureInfo.InvariantCulture, $"CREATE TABLE `{t.Name}` (");
                var lines = t.Columns.Select(c =>
                    $"  `{c.Name}` {MySqlType(c)}{(c.Nullable && !c.IsKey ? " NULL" : " NOT NULL")}{(c.IsAuto ? " AUTO_INCREMENT" : "")}").ToList();
                var keys = t.Columns.Where(c => c.IsKey).Select(c => $"`{c.Name}`").ToList();
                if (keys.Count > 0) lines.Add($"  PRIMARY KEY ({string.Join(", ", keys)})");
                sb.AppendLine(string.Join(",\n", lines));
                sb.AppendLine(") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        [SupportedOSPlatform("windows")]
        public static void Data(OdbcConnection cn, IEnumerable<TableInfo> tables, TextWriter w)
        {
            w.WriteLine("-- Generated by JeepAngkor.AccessExport. Every row of every table, values unchanged.");
            w.WriteLine("SET NAMES utf8mb4;");
            w.WriteLine("SET FOREIGN_KEY_CHECKS=0;");
            foreach (var t in tables)
            {
                using var cmd = cn.CreateCommand();
                cmd.CommandText = AccessSource.SelectAll(t);
                using var r = cmd.ExecuteReader();
                var cols = string.Join(", ", t.Columns.Select(c => $"`{c.Name}`"));
                while (r.Read())
                {
                    var values = new string[r.FieldCount];
                    for (int i = 0; i < r.FieldCount; i++) values[i] = Literal(r.IsDBNull(i) ? null : r.GetValue(i));
                    w.WriteLine($"INSERT INTO `{t.Name}` ({cols}) VALUES ({string.Join(", ", values)});");
                }
            }
            w.WriteLine("SET FOREIGN_KEY_CHECKS=1;");
        }

        /// <summary>MySQL literal for a value. Strings are escaped so CR/LF and quotes survive byte for byte.</summary>
        public static string Literal(object? v) => v switch
        {
            null => "NULL",
            string s => "'" + Escape(s) + "'",
            bool b => b ? "1" : "0",
            DateTime d => "'" + d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "'",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => "'" + Escape(v.ToString() ?? "") + "'",
        };

        public static string Escape(string s)
        {
            var sb = new StringBuilder(s.Length + 16);
            foreach (var ch in s)
            {
                sb.Append(ch switch
                {
                    '\\' => "\\\\",
                    '\'' => "\\'",
                    '\0' => "\\0",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\x1a' => "\\Z",
                    _ => ch.ToString(),
                });
            }
            return sb.ToString();
        }
    }

    public sealed record ReconcileResult(int Tables, int Rows, long Cells, int Differences);

    [SupportedOSPlatform("windows")]
    public static class Reconciler
    {
        public static async Task<ReconcileResult> RunAsync(OdbcConnection access, MySqlConnection mysql, IReadOnlyList<TableInfo> tables)
        {
            int rows = 0, diffs = 0; long cells = 0;
            foreach (var t in tables)
            {
                var src = ReadAccess(access, t);
                var dst = await ReadMySqlAsync(mysql, t);
                if (src.Count != dst.Count)
                {
                    Console.WriteLine($"DIFF {t.Name}: row count Access={src.Count} MySQL={dst.Count}");
                    diffs++;
                }
                // Tables without a single key column are compared as sorted row signatures.
                if (t.Key is null)
                {
                    src = src.OrderBy(Signature, StringComparer.Ordinal).ToList();
                    dst = dst.OrderBy(Signature, StringComparer.Ordinal).ToList();
                }
                for (int i = 0; i < Math.Min(src.Count, dst.Count); i++)
                {
                    rows++;
                    for (int c = 0; c < t.Columns.Count; c++)
                    {
                        cells++;
                        if (!Same(src[i][c], dst[i][c]))
                        {
                            diffs++;
                            if (diffs <= 50) Console.WriteLine($"DIFF {t.Name} row {i + 1} column {t.Columns[c].Name}");
                        }
                    }
                }
            }
            return new ReconcileResult(tables.Count, rows, cells, diffs);
        }

        static string Signature(object?[] row) => string.Join("\u001f", row.Select(Normalize));

        static List<object?[]> ReadAccess(OdbcConnection cn, TableInfo t)
        {
            using var cmd = cn.CreateCommand();
            cmd.CommandText = AccessSource.SelectAll(t);
            return ReadAll(cmd.ExecuteReader());
        }

        static async Task<List<object?[]>> ReadMySqlAsync(MySqlConnection cn, TableInfo t)
        {
            await using var cmd = cn.CreateCommand();
            cmd.CommandText = $"SELECT {string.Join(", ", t.Columns.Select(c => $"`{c.Name}`"))} FROM `{t.Name}`" +
                              (t.Key is { } k ? $" ORDER BY `{k.Name}`" : "");
            await using var r = await cmd.ExecuteReaderAsync();
            return ReadAll(r);
        }

        static List<object?[]> ReadAll(IDataReader r)
        {
            using (r)
            {
                var list = new List<object?[]>();
                while (r.Read())
                {
                    var row = new object?[r.FieldCount];
                    for (int i = 0; i < r.FieldCount; i++) row[i] = r.IsDBNull(i) ? null : r.GetValue(i);
                    list.Add(row);
                }
                return list;
            }
        }

        public static string? Normalize(object? v) => v switch
        {
            null => null,
            bool b => b ? "1" : "0",
            sbyte or byte or short or ushort or int or uint or long or ulong => Convert.ToInt64(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => v.ToString(),
        };

        public static bool Same(object? a, object? b) => string.Equals(Normalize(a), Normalize(b), StringComparison.Ordinal);
    }
}
