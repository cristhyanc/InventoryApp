using Inventory.Domain.Tenancy;
using Microsoft.Data.Sqlite;

namespace InventoryApi.Tests.Adapters.Persistence;

/// <summary>
/// Writes a <c>Businesses</c> row at whatever schema a migration upgrade test is standing on.
///
/// The EF model describes the schema after every migration, so a <c>Businesses.Add</c> made at an
/// older schema names every column a later additive migration added to the table - issue #1354's
/// sales history reminder facts among them - and SQLite refuses the insert. Naming only the columns
/// every schema since <c>AddBusinessTimeZone</c> has keeps these upgrade tests about the migration
/// they test, the same reason their other seed rows are written with SQL.
/// </summary>
internal static class MigrationBusinessSeed
{
    public static async Task InsertAsync(
        SqliteConnection connection,
        int id,
        string name,
        BusinessStatus status,
        DateTime createdAtUtc,
        string timeZoneId = "Australia/Sydney")
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Businesses (Id, Name, TimeZoneId, Status, CreatedAtUtc)
                VALUES ($id, $name, $timeZoneId, $status, $createdAtUtc);
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$timeZoneId", timeZoneId);
        command.Parameters.AddWithValue("$status", (int)status);
        command.Parameters.AddWithValue("$createdAtUtc", createdAtUtc);
        await command.ExecuteNonQueryAsync();
    }
}
