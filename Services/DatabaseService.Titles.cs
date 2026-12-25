using System.Globalization;
using Microsoft.Data.Sqlite;
using WPFLLM.Models;

namespace WPFLLM.Services;

public partial class DatabaseService
{
    // Each event and its title update share a transaction. No prompts, keys or answers are logged.
    public async Task<TitleChange?> GetLastTitleChangeAsync(long id)
    {
        using var connection = CreateConnection();
        using var tx = connection.BeginTransaction(deferred: true);
        return await LatestAsync(connection, tx, id);
    }

    private static async Task<TitleChange?> LatestAsync(SqliteConnection connection, SqliteTransaction tx, long id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = """
            SELECT Id, Previous, Proposed, Mode, Step, CreatedAt
            FROM TitleLog WHERE ConversationId = $id ORDER BY Id DESC LIMIT 1
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return new(reader.GetInt64(0), id, reader.GetString(1), reader.GetString(2),
            Enum.Parse<AiAutomationMode>(reader.GetString(3)), Enum.Parse<TitleStep>(reader.GetString(4)),
            DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture));
    }

    public async Task<TitleResult> ProposeTitleAsync(long id, string previous, string proposed, AiAutomationMode mode)
    {
        proposed = proposed.Trim();
        if (proposed.Length is 0 or > 100 || proposed == previous || proposed.Any(char.IsControl) || !Enum.IsDefined(mode))
            return new TitleRefusal("No usable title.");
        using var connection = CreateConnection();
        using var tx = connection.BeginTransaction();
        if (await LatestAsync(connection, tx, id) is not null)
            return new TitleRefusal("This conversation has already been titled.");
        var step = mode == AiAutomationMode.AutoExecute ? TitleStep.Applied : TitleStep.Suggested;
        return await RecordAsync(connection, tx, new(0, id, previous, proposed, mode, step, DateTimeOffset.UtcNow), previous);
    }

    public async Task<TitleResult> DecideTitleAsync(long id, long actionId, TitleChoice choice)
    {
        using var connection = CreateConnection();
        using var tx = connection.BeginTransaction();
        var last = await LatestAsync(connection, tx, id);
        if (last is null || last.Id != actionId) return new TitleRefusal("The action is outdated.");
        TitleStep? step = (last.Step, choice) switch
        {
            (TitleStep.Suggested, TitleChoice.Apply) => TitleStep.Applied,
            (TitleStep.Suggested, TitleChoice.Dismiss) => TitleStep.Dismissed,
            (TitleStep.Applied, TitleChoice.Undo) => TitleStep.Undone,
            _ => null
        };
        if (step is null) return new TitleRefusal("The action is no longer available.");
        var change = last with { Step = step.Value, CreatedAt = DateTimeOffset.UtcNow };
        return await RecordAsync(connection, tx, change, last.Current);
    }

    private static async Task<TitleResult> RecordAsync(SqliteConnection connection, SqliteTransaction tx,
        TitleChange change, string expected)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = change.Current == expected
            ? "SELECT COUNT(*) FROM Conversations WHERE Id = $id AND Title = $expected"
            : "UPDATE Conversations SET Title = $current, UpdatedAt = $now WHERE Id = $id AND Title = $expected RETURNING 1";
        cmd.Parameters.AddWithValue("$id", change.ConversationId);
        cmd.Parameters.AddWithValue("$current", change.Current);
        cmd.Parameters.AddWithValue("$now", change.CreatedAt.UtcDateTime.ToString("o"));
        cmd.Parameters.AddWithValue("$expected", expected);
        if (await cmd.ExecuteScalarAsync() is not 1L) return new TitleRefusal("The conversation changed.");
        cmd.CommandText = """
            INSERT INTO TitleLog(ConversationId, Previous, Proposed, Mode, Step, CreatedAt)
            VALUES($id, $previous, $proposed, $mode, $step, $now) RETURNING Id
            """;
        cmd.Parameters.AddWithValue("$previous", change.Previous);
        cmd.Parameters.AddWithValue("$proposed", change.Proposed);
        cmd.Parameters.AddWithValue("$mode", change.Mode.ToString());
        cmd.Parameters.AddWithValue("$step", change.Step.ToString());
        var actionId = (long)(await cmd.ExecuteScalarAsync())!;
        tx.Commit();
        return change with { Id = actionId };
    }
}
