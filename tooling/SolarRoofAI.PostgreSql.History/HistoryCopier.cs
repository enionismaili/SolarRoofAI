using Npgsql;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services.Storage;

namespace SolarRoofAI.PostgreSql.History;

/// <summary>
/// Copies the analyses and everything that belongs to them from MySQL/MariaDB to PostgreSQL.
/// One transaction: the copy is read back and compared with the source before it is committed,
/// so an interrupted or different copy leaves nothing behind. The source is never changed.
/// </summary>
/// <param name="imagery">Where to look for images stored outside the database. They are not moved.</param>
public sealed class HistoryCopier(HistorySource source, NpgsqlDataSource target, IImageryStore? imagery = null)
{
    /// <summary>Reads the whole source as a copy would, and writes nothing.</summary>
    public async Task<HistoryReport> CheckAsync(CancellationToken ct = default)
    {
        var report = new HistoryReport();
        await source.CheckSchemaAsync(report, ct);
        if (report.Problems.Count > 0) return report;

        var analyses = new HashSet<Guid>();
        foreach (var table in HistoryTable.All)
            await foreach (var _ in GoodRowsAsync(table, analyses, report, ct)) { }

        return report;
    }

    public async Task<CopyResult> CopyAsync(CancellationToken ct = default)
    {
        var report = new HistoryReport();
        await source.CheckSchemaAsync(report, ct);
        if (report.Problems.Count > 0) return new(CopyStatus.Refused, report, []);

        await using var connection = await target.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        // Keeps other writers out, a second copy included: it waits here and then finds the rows.
        var names = string.Join(", ", HistoryTable.All.Select(t => $"\"{t.Name}\""));
        await using (var command = new NpgsqlCommand(
            $"LOCK TABLE {names} IN SHARE ROW EXCLUSIVE MODE;", connection, transaction) { CommandTimeout = 0 })
            await command.ExecuteNonQueryAsync(ct);

        // The other tables cannot have rows without an analysis.
        await using (var command = new NpgsqlCommand(
            """SELECT EXISTS (SELECT 1 FROM "Analyses");""", connection, transaction))
            if ((bool)(await command.ExecuteScalarAsync(ct))!)
                return new(CopyStatus.TargetNotEmpty, report, []);

        var analyses = new HashSet<Guid>();
        foreach (var table in HistoryTable.All)
        {
            await using var copy = await connection.BeginBinaryImportAsync(
                $"COPY \"{table.Name}\" ({ColumnList(table)}) FROM STDIN (FORMAT BINARY)", ct);
            copy.Timeout = TimeSpan.Zero;

            await foreach (var row in GoodRowsAsync(table, analyses, report, ct))
            {
                // Nothing will be kept, so only read on to complete the report. Writing on could fail:
                // rows of a rejected analysis have no analysis in PostgreSQL.
                if (report.Problems.Count > 0) continue;

                await copy.StartRowAsync(ct);
                for (var i = 0; i < row.Length; i++)
                    if (row[i] is { } value) await copy.WriteAsync(value, table.Columns[i].TargetType, ct);
                    else await copy.WriteNullAsync(ct);
            }

            await copy.CompleteAsync(ct);
        }

        if (report.Problems.Count > 0) return new(CopyStatus.Refused, report, []);

        var comparison = await CompareAsync(connection, ct);
        if (!comparison.All(t => t.Same)) return new(CopyStatus.SourceChanged, report, comparison);

        await transaction.CommitAsync(ct);
        return new(CopyStatus.Copied, report, comparison);
    }

    /// <summary>Reads both sides and compares every value of every row.</summary>
    public async Task<IReadOnlyList<TableComparison>> CompareAsync(CancellationToken ct = default)
    {
        await using var connection = await target.OpenConnectionAsync(ct);
        return await CompareAsync(connection, ct);
    }

    private async Task<List<TableComparison>> CompareAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var results = new List<TableComparison>();
        foreach (var table in HistoryTable.All) results.Add(await CompareAsync(table, connection, ct));
        return results;
    }

    /// <summary>Walks both tables in Id order, which is the same for char(36) and uuid.</summary>
    private async Task<TableComparison> CompareAsync(HistoryTable table, NpgsqlConnection connection, CancellationToken ct)
    {
        int sourceRows = 0, targetRows = 0, missing = 0, extra = 0, different = 0;

        await using var command = new NpgsqlCommand(
            $"SELECT {ColumnList(table)} FROM \"{table.Name}\" ORDER BY \"Id\";", connection) { CommandTimeout = 0 };
        await using var reader = await command.ExecuteReaderAsync(ct);
        var more = await reader.ReadAsync(ct);

        await foreach (var stored in source.ReadAsync(table, ct))
        {
            sourceRows++;
            var row = stored.Select((value, i) => HistoryValue.Convert(table.Columns[i], value)).ToArray();

            if (row[0].Value is not Guid id)
            {
                missing++;
                continue;
            }

            while (more && reader.GetGuid(0).CompareTo(id) < 0)
            {
                extra++;
                await NextAsync();
            }

            if (!more || reader.GetGuid(0) != id)
            {
                missing++;
                continue;
            }

            var same = true;
            for (var i = 1; i < row.Length && same; i++)
                same = row[i].Problem is null &&
                       HistoryValue.Same(row[i].Value, reader.IsDBNull(i) ? null : reader.GetValue(i));
            if (!same) different++;
            await NextAsync();
        }

        while (more)
        {
            extra++;
            await NextAsync();
        }

        return new(table.Name, sourceRows, targetRows, missing, extra, different);

        async Task NextAsync()
        {
            targetRows++;
            more = await reader.ReadAsync(ct);
        }
    }

    /// <summary>The rows PostgreSQL will accept unchanged. The others are counted, by reason, in the report.</summary>
    private async IAsyncEnumerable<object?[]> GoodRowsAsync(HistoryTable table, HashSet<Guid> analyses,
        HistoryReport report, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var ids = table.Name == HistoryTable.Analyses ? analyses : [];
        var parents = new HashSet<Guid>();
        report.Rows[table.Name] = 0;

        await foreach (var stored in source.ReadAsync(table, ct))
        {
            report.Rows[table.Name]++;
            var row = new object?[stored.Length];
            var good = true;

            for (var i = 0; i < stored.Length; i++)
            {
                (row[i], var problem) = HistoryValue.Convert(table.Columns[i], stored[i]);
                if (problem is { } kind) Reject(table.Columns[i].Name, kind);
            }

            if (row[0] is Guid id && !ids.Add(id)) Reject("Id", ProblemKind.DuplicateId);

            if (table.AnalysisId >= 0 && row[table.AnalysisId] is Guid parent)
            {
                if (!analyses.Contains(parent)) Reject("AnalysisId", ProblemKind.NoSuchAnalysis);
                else if (table.OnePerAnalysis && !parents.Add(parent)) Reject("AnalysisId", ProblemKind.SecondForAnalysis);
            }

            if (table.Name == HistoryTable.Analyses) await DescribeAsync(table, row, report, ct);
            if (good) yield return row;

            void Reject(string column, ProblemKind kind)
            {
                good = false;
                report.Add(table.Name, column, kind, stored[0]);
            }
        }
    }

    private async Task DescribeAsync(HistoryTable table, object?[] row, HistoryReport report, CancellationToken ct)
    {
        var status = Value(nameof(Analysis.Status)) as string ?? "";
        if (!AnalysisStatus.All.Contains(status)) status = "(unknown)";
        report.Statuses[status] = report.Statuses.GetValueOrDefault(status) + 1;

        if (Value(nameof(Analysis.CreatedAtUtc)) is DateTime created &&
            (created > DateTime.UtcNow || Value(nameof(Analysis.StartedAtUtc)) is DateTime started && started < created))
            report.DoubtfulTimes++;

        var found = report.Imagery;
        var blob = Value(nameof(Analysis.ImageryBytes)) is byte[] { Length: > 0 } bytes ? bytes.Length : 0;
        found.BlobBytes += blob;

        if (Value(nameof(Analysis.ImageryObjectKey)) is string key && !string.IsNullOrWhiteSpace(key))
        {
            if (imagery is null) found.ObjectNotChecked++;
            else if (await ExistsAsync(imagery, key, ct)) found.Object++;
            else if (blob > 0) found.ObjectMissingButBlobPresent++;
            else found.ObjectMissing++;
        }
        else if (blob > 0) found.Blob++;
        else found.None++;

        object? Value(string column) => row[table.IndexOf(column)];
    }

    private static async Task<bool> ExistsAsync(IImageryStore store, string key, CancellationToken ct)
    {
        if (await store.GetAsync(key, ct) is not { } image) return false;
        await image.Content.DisposeAsync();
        return true;
    }

    private static string ColumnList(HistoryTable table) =>
        string.Join(", ", table.Columns.Select(c => $"\"{c.Name}\""));
}
