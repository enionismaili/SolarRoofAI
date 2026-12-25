using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using SolarRoofAI.Api.Services.Storage;
using SolarRoofAI.PostgreSql.History;
using SolarRoofAI.PostgreSql.Schema;

// Works only between two disposable loopback databases: both connections are validated.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var from = Environment.GetEnvironmentVariable(HistorySource.ConnectionVariable);
var to = Environment.GetEnvironmentVariable(PostgreSqlDbContextFactory.ConnectionVariable);
var command = args.FirstOrDefault();

if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) ||
    command is not ("check" or "copy" or "compare") || args.Length > 2)
{
    Console.Error.WriteLine($"""
        Set {HistorySource.ConnectionVariable} (MySQL/MariaDB) and {PostgreSqlDbContextFactory.ConnectionVariable}
        (PostgreSQL) to disposable loopback databases, then run:
          check [image folder]   read the source and report what a copy would find; writes nothing
          copy [image folder]    migrate the empty target, copy, compare, and only then commit
          compare                compare every value on both sides
        """);
    return 2;
}

if (args.ElementAtOrDefault(1) is { } folder && !Directory.Exists(folder))
{
    Console.Error.WriteLine($"No such image folder: {folder}");
    return 2;
}

var connection = PostgreSqlDbContextFactory.ValidateDisposableConnection(to);
var images = args.ElementAtOrDefault(1) is { } root
    ? new LocalFolderImageryStore(
        Options.Create(new LocalImageryStoreOptions { RootPath = root }), NullLogger<LocalFolderImageryStore>.Instance)
    : null;

await using var target = NpgsqlDataSource.Create(connection);
var copier = new HistoryCopier(new HistorySource(from), target, images);
var clock = Stopwatch.StartNew();

switch (command)
{
    case "check":
        var report = await copier.CheckAsync();
        Print(report);
        Console.WriteLine($"{(report.Problems.Count == 0 ? "Ready to copy" : "Not ready")}, checked in {clock.Elapsed.TotalSeconds:F1} s.");
        return report.Problems.Count == 0 ? 0 : 1;

    case "copy":
        await using (var context = new PostgreSqlDbContext(PostgreSqlDbContextFactory.CreateOptions(connection)))
            await context.Database.MigrateAsync();

        var result = await copier.CopyAsync();
        Print(result.Report);
        PrintComparison(result.Comparison);
        Console.WriteLine($"{result.Status} in {clock.Elapsed.TotalSeconds:F1} s." +
            (result.Status == CopyStatus.Copied ? "" : " Nothing was written."));
        return result.Status == CopyStatus.Copied ? 0 : 1;

    default:
        var comparison = await copier.CompareAsync();
        PrintComparison(comparison);
        Console.WriteLine($"{(comparison.All(t => t.Same) ? "Same" : "Different")}, compared in {clock.Elapsed.TotalSeconds:F1} s.");
        return comparison.All(t => t.Same) ? 0 : 1;
}

static void Print(HistoryReport report)
{
    foreach (var (table, rows) in report.Rows) Console.WriteLine($"{table}: {rows} rows");

    if (report.Rows.Count > 0)
    {
        var i = report.Imagery;
        Console.WriteLine($"Statuses: {string.Join(", ", report.Statuses.Select(s => $"{s.Key} {s.Value}"))}");
        Console.WriteLine($"Images: {i.Object} in the store, {i.Blob} in the database, {i.None} without; " +
            $"{i.ObjectMissing + i.ObjectMissingButBlobPresent} missing from the store " +
            $"({i.ObjectMissingButBlobPresent} of them still in the database), {i.ObjectNotChecked} not checked. " +
            $"{i.BlobBytes / 1e6:F1} MB in the database.");
        if (report.DoubtfulTimes > 0)
            Console.WriteLine($"Times: {report.DoubtfulTimes} analyses started before they were created, or lie in the future");
    }

    if (report.TablesNotCopied.Count > 0)
        Console.WriteLine($"Other tables, not copied: {string.Join(", ", report.TablesNotCopied)}");

    foreach (var p in report.Problems)
        Console.WriteLine($"PROBLEM {p.Table}{(p.Column == "" ? "" : "." + p.Column)}: {p.Kind}" +
            (p.Examples.Count == 0 ? "" : $", {p.Rows} rows, e.g. {string.Join(", ", p.Examples)}"));
}

static void PrintComparison(IReadOnlyList<TableComparison> tables)
{
    foreach (var t in tables)
        Console.WriteLine($"{t.Table}: {t.SourceRows} in the source, {t.TargetRows} in the target, " +
            $"{t.Missing} missing, {t.Extra} extra, {t.Different} different");
}
