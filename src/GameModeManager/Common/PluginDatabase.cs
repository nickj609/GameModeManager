// Included libraries
using System.Text.Json;
using MySqlConnector;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // Another plugin's database, for the web panel's Moderation page. GameModeManager never has database settings of its
    // own: it reads the connection from that plugin's own config (or its API), so only plugins that are installed light up,
    // and the panel never sees a password. Every query is a fixed, parameterized SELECT from the plugin's integration file,
    // run inside a READ ONLY transaction with short timeouts, and a request's reads share one budget (Budget). Writes go
    // through the plugins' own console commands, so their in-memory caches stay right. The exceptions are WriteAsync, for
    // WeaponPaints' skins, which have no such command, and ExecuteAsync, for GameModeManager's own table of paid missions.
    public sealed class PluginDatabase
    {
        // Define class properties
        public string ConnectionString { get; }

        // Panel.DatabaseTls: no encryption, no connection (a plugin's own stricter setting is always kept)
        public static bool RequireTls { get; set; }

        private PluginDatabase(string connectionString)
        {
            ConnectionString = connectionString;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Written, JsonElement Root)> Configs = new();

        // Define class methods
        // The counterstrikesharp folder (plugins/, configs/ ...)
        public static string CssRoot => new FileInfo(typeof(CounterStrikeSharp.API.Core.BasePlugin).Assembly.Location).Directory!.Parent!.FullName;

        // A plugin's config file under configs/plugins/<folder>/, or null
        public static JsonElement? ReadConfig(params string[] relativePaths)
        {
            foreach (string relative in relativePaths)
            {
                string path = Path.Combine(CssRoot, "configs", relative);
                if (!File.Exists(path))
                    continue;
                try
                {
                    // Asked for every minute, on the game thread: read again only when it was written. One written just now isn't
                    // kept, as a second save in the same moment would look the same
                    DateTime written = File.GetLastWriteTimeUtc(path);
                    if (Configs.TryGetValue(path, out var kept) && kept.Written == written)
                        return kept.Root;
                    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    JsonElement root = document.RootElement.Clone();
                    if (DateTime.UtcNow - written > TimeSpan.FromSeconds(2))
                        Configs[path] = (written, root);
                    return root;
                }
                catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
                {
                    return null;
                }
            }
            return null;
        }

        // Plugins name their database settings differently (DatabaseHost, Host; DatabaseUser, User, Username ...) and put them
        // at the top or in a block (DatabaseConfig, DatabaseSettings, Connection, Database). Found, or why not.
        public static (PluginDatabase? Database, string? Problem) FromConfig(JsonElement? config, string plugin, string file)
        {
            if (config is not { ValueKind: JsonValueKind.Object } root)
                return (null, $"{plugin}'s config ({file}) wasn't found or isn't valid JSON.");

            foreach (JsonElement block in Blocks(root))
            {
                string? type = Text(block, "DatabaseType", "Type", "Driver");
                if (type != null && !type.Contains("mysql", StringComparison.OrdinalIgnoreCase) && !type.Contains("maria", StringComparison.OrdinalIgnoreCase))
                    return (null, $"{plugin} uses a {type} database: the panel reads MySQL and MariaDB only.");
                string? host = Text(block, "DatabaseHost", "Host", "Server");
                string? name = Text(block, "DatabaseName", "Database", "Name");
                string? user = Text(block, "DatabaseUser", "DatabaseUsername", "User", "Username");
                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(user))
                    continue;
                string password = Text(block, "DatabasePassword", "Password") ?? "";
                uint port = uint.TryParse(Text(block, "DatabasePort", "Port"), out uint p) && p > 0 ? p : 3306;
                return (FromParts(host, port, name, user, password), null);
            }
            return (null, $"{plugin}'s config ({file}) has no database settings.");
        }

        public static PluginDatabase FromParts(string host, uint port, string database, string user, string password)
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = host,
                Port = port,
                Database = database,
                UserID = user,
                Password = password,
                SslMode = MySqlSslMode.Preferred
            };
            return FromConnectionString(builder.ConnectionString)!;
        }

        // A connection string a plugin's API gave, with GameModeManager's own limits on top
        public static PluginDatabase? FromConnectionString(string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                return null;
            try
            {
                var builder = new MySqlConnectionStringBuilder(connectionString)
                {
                    ConnectionTimeout = 5,
                    DefaultCommandTimeout = 8,
                    Pooling = true,
                    MaximumPoolSize = 3,
                    AllowUserVariables = false,
                    AllowLoadLocalInfile = false
                };
                if (RequireTls && builder.SslMode is MySqlSslMode.None or MySqlSslMode.Preferred)
                    builder.SslMode = MySqlSslMode.Required;
                return new PluginDatabase(builder.ConnectionString);
            }
            catch (ArgumentException)
            {
                return null;   // Not a MySQL connection string (SQLite ...)
            }
        }

        // The most a request waits for the database, connecting and every page included: the panel stops waiting for an answer
        // after 15 s, and the pool has only 3 connections, so a slow read mustn't hold one for longer
        public static readonly TimeSpan Budget = TimeSpan.FromSeconds(12);

        // Off the game thread. The reads of one request, all within the budget: past it they're cancelled and a TimeoutException
        // says so. A page read on its own has the same budget
        public static async Task<T> WithinBudgetAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken stop) =>
            await WithinAsync(read, Budget, stop);

        internal static async Task<T> WithinAsync<T>(Func<CancellationToken, Task<T>> read, TimeSpan budget, CancellationToken stop)
        {
            using CancellationTokenSource within = CancellationTokenSource.CreateLinkedTokenSource(stop);
            within.CancelAfter(budget);
            try
            {
                return await read(within.Token);
            }
            // MySqlConnector stops a query it cancels on the server, which answers with an error
            catch (Exception error) when (within.IsCancellationRequested && !stop.IsCancellationRequested && error is OperationCanceledException or MySqlException)
            {
                throw new TimeoutException($"The database didn't answer within {budget.TotalSeconds:0} seconds.", error);
            }
        }

        // Off the game thread. One page and the total, from a SELECT for the rows (ending in "LIMIT @limit OFFSET @offset")
        // and a SELECT COUNT(*) with the same filters. Without a count (null, where nothing shows the total) it isn't read,
        // and the total is -1.
        public Task<(List<Dictionary<string, string?>> Rows, int Total)> PageAsync(string select, string? count,
            Dictionary<string, object?> parameters, int page, int pageSize, Func<string, object?, string?> format, CancellationToken stop) =>
            WithinBudgetAsync(within => ReadPageAsync(select, count, parameters, page, pageSize, format, within), stop);

        private async Task<(List<Dictionary<string, string?>> Rows, int Total)> ReadPageAsync(string select, string? count,
            Dictionary<string, object?> parameters, int page, int pageSize, Func<string, object?, string?> format, CancellationToken stop)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync(stop);
            // The server itself refuses any write inside a READ ONLY transaction
            await using (var start = new MySqlCommand("START TRANSACTION READ ONLY", connection))
                await start.ExecuteNonQueryAsync(stop);

            int total = -1;
            if (count != null)
            {
                await using var command = new MySqlCommand(count, connection);
                Add(command, parameters);
                total = Convert.ToInt32(await command.ExecuteScalarAsync(stop) ?? 0);
            }

            var rows = new List<Dictionary<string, string?>>();
            await using (var command = new MySqlCommand(select, connection))
            {
                Add(command, parameters);
                command.Parameters.AddWithValue("@limit", pageSize);
                command.Parameters.AddWithValue("@offset", (page - 1) * pageSize);
                await using MySqlDataReader reader = await command.ExecuteReaderAsync(stop);
                while (await reader.ReadAsync(stop))
                {
                    var row = new Dictionary<string, string?>();
                    for (int i = 0; i < reader.FieldCount; i++)
                        row[reader.GetName(i)] = format(reader.GetName(i), reader.IsDBNull(i) ? null : reader.GetValue(i));
                    rows.Add(row);
                }
            }
            await using (var end = new MySqlCommand("ROLLBACK", connection))
                await end.ExecuteNonQueryAsync(stop);
            return (rows, total);
        }

        // Off the game thread. Throws when the database, or this table in it, can't be read. Otherwise which database it is, as
        // it names itself, so two servers that reach it by different addresses still match. Hashed: no host or name leaves here.
        public async Task<string> IdentifyAsync(string table, CancellationToken stop)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync(stop);
            await using (var read = new MySqlCommand($"SELECT 1 FROM {table} LIMIT 1", connection))
                await read.ExecuteScalarAsync(stop);
            await using var command = new MySqlCommand("SELECT CONCAT_WS('|', @@hostname, @@port, DATABASE())", connection);
            string name = Convert.ToString(await command.ExecuteScalarAsync(stop)) ?? "";
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..12];
        }

        // Off the game thread. Fixed, parameterized statements, all or nothing, within the budget: a long list on a slow database
        // is taken back rather than saved after the panel said it failed
        public Task WriteAsync(List<(string Sql, Dictionary<string, object?> Parameters)> statements, CancellationToken stop) =>
            WithinBudgetAsync(async within =>
            {
                await WriteAllAsync(statements, within);
                return true;
            }, stop);

        private async Task WriteAllAsync(List<(string Sql, Dictionary<string, object?> Parameters)> statements, CancellationToken stop)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync(stop);
            await using MySqlTransaction transaction = await connection.BeginTransactionAsync(stop);
            foreach (var (sql, parameters) in statements)
            {
                await using var command = new MySqlCommand(sql, connection, transaction);
                Add(command, parameters);
                await command.ExecuteNonQueryAsync(stop);
            }
            // Disposed without it (an error): rolled back. Not cancelled half-way: whether it was saved would be unknown
            stop.ThrowIfCancellationRequested();
            await transaction.CommitAsync(CancellationToken.None);
        }

        // Off the game thread. One fixed, parameterized statement; how many rows it changed
        public async Task<int> ExecuteAsync(string sql, Dictionary<string, object?> parameters, CancellationToken stop)
        {
            await using var connection = new MySqlConnection(ConnectionString);
            await connection.OpenAsync(stop);
            await using var command = new MySqlCommand(sql, connection);
            Add(command, parameters);
            return await command.ExecuteNonQueryAsync(stop);
        }

        private static void Add(MySqlCommand command, Dictionary<string, object?> parameters)
        {
            foreach (var (name, value) in parameters)
                command.Parameters.AddWithValue(name, value);
        }

        // The settings block: the top level, then any object one level down (DatabaseConfig, Connection ...)
        private static IEnumerable<JsonElement> Blocks(JsonElement root)
        {
            yield return root;
            foreach (JsonProperty property in root.EnumerateObject())
                if (property.Value.ValueKind == JsonValueKind.Object)
                    yield return property.Value;
        }

        public static string? Text(JsonElement block, params string[] names)
        {
            foreach (JsonProperty property in block.EnumerateObject())
                if (names.Any(name => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) && property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    return property.Value.ToString();
            return null;
        }

        // Shared formatting for the panel's tables
        public const long SteamId64Base = 76561197960265728;

        public static string Time(object? value) => value switch
        {
            null => "",
            // The invariant culture: the server's own (core.json's ServerLanguage) could use another calendar, a Thai one 543 years ahead
            DateTime time => time.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            long or int or uint or ulong when Convert.ToInt64(value) > 0 => DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(value)).UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            long or int or uint or ulong => "Never",
            _ => value.ToString() ?? ""
        };

        // A column the database stamped itself (CURRENT_TIMESTAMP), as Unix seconds: it's in the database's own time zone, which
        // needn't be UTC, and only the database knows which that is. Time writes it in UTC
        public static string Stamp(string column) => $"CAST(UNIX_TIMESTAMP({column}) AS SIGNED)";

        // A plugin's local time in UTC, which the panel's times are. A time the clocks skipped in spring counts as before that.
        public static DateTime ToUtc(DateTime time, TimeZoneInfo zone)
        {
            time = DateTime.SpecifyKind(time, DateTimeKind.Unspecified);
            return zone.IsInvalidTime(time) ? DateTime.SpecifyKind(time - zone.BaseUtcOffset, DateTimeKind.Utc) : TimeZoneInfo.ConvertTimeToUtc(time, zone);
        }

        public static string Minutes(object? value) => value switch
        {
            null => "",
            _ when long.TryParse(value.ToString(), out long minutes) => minutes <= 0 ? "Permanent"
                : minutes % 1440 == 0 ? $"{minutes / 1440} day{(minutes == 1440 ? "" : "s")}"
                : minutes % 60 == 0 ? $"{minutes / 60} hour{(minutes == 60 ? "" : "s")}"
                : $"{minutes} min",
            _ => value.ToString() ?? ""
        };

        // A search box's text: a SteamID64 matches exactly, anything else matches names (LIKE, with its wildcards escaped)
        public static (string Like, string SteamId) Search(string search)
        {
            string like = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            return (like, search);
        }
    }
}
