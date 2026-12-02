using Microsoft.Data.Sqlite;

namespace MusicLibraryManager.Core.Services.Discogs;

internal sealed class DiscogsCacheService : IDisposable
{
    private readonly SqliteConnection _connection;

    public DiscogsCacheService(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        SqliteConnection connection = new($"Data Source={databasePath};Pooling=False");
        connection.Open();

        try
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                PRAGMA journal_mode=WAL;
                PRAGMA synchronous=NORMAL;
                CREATE TABLE IF NOT EXISTS Responses (Url TEXT PRIMARY KEY, Body TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS Settings (Name TEXT PRIMARY KEY, Value TEXT NOT NULL);
                """;
            command.ExecuteNonQuery();
        }
        catch
        {
            connection.Dispose();
            throw;
        }

        _connection = connection;
    }

    public string? GetResponse(string url)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "SELECT Body FROM Responses WHERE Url = $url";
        command.Parameters.AddWithValue("$url", url);

        return command.ExecuteScalar() as string;
    }

    public void StoreResponse(string url, string body)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO Responses (Url, Body) VALUES ($url, $body)";
        command.Parameters.AddWithValue("$url", url);
        command.Parameters.AddWithValue("$body", body);
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }
}
