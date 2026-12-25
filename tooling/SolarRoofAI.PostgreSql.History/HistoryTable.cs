using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NpgsqlTypes;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.PostgreSql.Schema;

namespace SolarRoofAI.PostgreSql.History;

public sealed record HistoryColumn(string Name, Type Type, bool Required, int? MaxLength)
{
    public NpgsqlDbType TargetType =>
        Type == typeof(Guid) ? NpgsqlDbType.Uuid
        : Type == typeof(DateTime) ? NpgsqlDbType.TimestampTz
        : Type == typeof(string) ? NpgsqlDbType.Text
        : Type == typeof(double) ? NpgsqlDbType.Double
        : Type == typeof(int) ? NpgsqlDbType.Integer
        : Type == typeof(bool) ? NpgsqlDbType.Boolean
        : Type == typeof(byte[]) ? NpgsqlDbType.Bytea
        : throw new NotSupportedException($"No copy rule for {Name} ({Type.Name}).");

    /// <summary>MySQL types whose values have only one reading. Anything else needs a decision first.</summary>
    public IReadOnlyCollection<string> SourceTypes =>
        Type == typeof(Guid) ? ["char", "varchar"]
        : Type == typeof(DateTime) ? ["datetime"]
        : Type == typeof(string) ? ["varchar", "tinytext", "text", "mediumtext", "longtext"]
        : Type == typeof(double) ? ["double"]
        : Type == typeof(int) ? ["int"]
        : Type == typeof(bool) ? ["tinyint"]
        : ["tinyblob", "blob", "mediumblob", "longblob"];
}

/// <summary>A table of analysis history. "Id" is always the first column.</summary>
public sealed record HistoryTable(string Name, IReadOnlyList<HistoryColumn> Columns, bool OnePerAnalysis)
{
    public const string Analyses = "Analyses";

    /// <summary>Position of "AnalysisId", or -1 for the analyses themselves.</summary>
    public int AnalysisId { get; } = IndexOf(Columns, "AnalysisId");

    public int IndexOf(string column) => IndexOf(Columns, column);

    private static int IndexOf(IReadOnlyList<HistoryColumn> columns, string name)
    {
        for (var i = 0; i < columns.Count; i++)
            if (columns[i].Name == name) return i;
        return -1;
    }

    /// <summary>
    /// Taken from the PostgreSQL model, so a column added there cannot be forgotten here.
    /// The analyses come first because the other tables refer to them.
    /// </summary>
    public static IReadOnlyList<HistoryTable> All { get; } = Load();

    private static List<HistoryTable> Load()
    {
        using var context = new PostgreSqlDbContext(
            PostgreSqlDbContextFactory.CreateOptions(PostgreSqlDbContextFactory.InspectionConnection));

        return context.Model.GetEntityTypes()
            .Where(e => e.ClrType.Assembly == typeof(Analysis).Assembly)
            .Select(From)
            .OrderBy(t => t.Name != Analyses).ThenBy(t => t.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static HistoryTable From(IEntityType entity) => new(
        entity.GetTableName()!,
        entity.GetProperties()
            .OrderBy(p => !p.IsPrimaryKey())
            .Select(p => new HistoryColumn(p.GetColumnName(),
                Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType, !p.IsNullable, p.GetMaxLength()))
            .ToList(),
        entity.GetIndexes().Any(i => i.IsUnique && i.Properties is [{ Name: "AnalysisId" }]));
}
