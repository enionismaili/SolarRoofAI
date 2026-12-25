namespace SolarRoofAI.PostgreSql.History;

/// <summary>What stops a copy. Nothing is repaired, skipped or guessed: a person has to decide.</summary>
public enum ProblemKind
{
    MissingTable,
    MissingColumn,
    /// <summary>The source has a column the target does not.</summary>
    UnknownColumn,
    UnexpectedType,
    MissingValue,
    InvalidId,
    DuplicateId,
    /// <summary>Zero date or 0001-01-01.</summary>
    InvalidTimestamp,
    InvalidBoolean,
    TextTooLong,
    NulCharacter,
    /// <summary>The row belongs to an analysis that does not exist.</summary>
    NoSuchAnalysis,
    /// <summary>A second row where an analysis can have only one.</summary>
    SecondForAnalysis
}

public sealed class Problem(string table, string column, ProblemKind kind)
{
    public string Table { get; } = table;
    public string Column { get; } = column;
    public ProblemKind Kind { get; } = kind;
    public int Rows { get; internal set; }
    /// <summary>The Ids of the first few rows, as stored.</summary>
    public List<string> Examples { get; } = [];
}

/// <summary>Where the image of each analysis is. The API looks for the object first, then the old BLOB.</summary>
public sealed class ImageryInventory
{
    public int Object { get; internal set; }
    /// <summary>The object is gone and the API answers 404, although the old BLOB is still in the row.</summary>
    public int ObjectMissingButBlobPresent { get; internal set; }
    public int ObjectMissing { get; internal set; }
    /// <summary>There is a key, but no store was given to look in.</summary>
    public int ObjectNotChecked { get; internal set; }
    public int Blob { get; internal set; }
    public long BlobBytes { get; internal set; }
    public int None { get; internal set; }
}

public sealed class HistoryReport
{
    public SortedDictionary<string, int> Rows { get; } = new(StringComparer.Ordinal);
    public List<Problem> Problems { get; } = [];
    public SortedDictionary<string, int> Statuses { get; } = new(StringComparer.Ordinal);
    public ImageryInventory Imagery { get; } = new();
    /// <summary>
    /// Started before it was created, or created in the future. Such a row was not written
    /// from UtcNow alone, so its times may not be UTC.
    /// </summary>
    public int DoubtfulTimes { get; internal set; }
    public List<string> TablesNotCopied { get; } = [];

    internal void Add(string table, string column, ProblemKind kind, object? id = null)
    {
        var problem = Problems.Find(p => p.Table == table && p.Column == column && p.Kind == kind);
        if (problem is null) Problems.Add(problem = new Problem(table, column, kind));

        problem.Rows++;
        if (id is not null && problem.Examples.Count < 5) problem.Examples.Add(id.ToString()!);
    }
}

public sealed record TableComparison(string Table, int SourceRows, int TargetRows, int Missing, int Extra, int Different)
{
    public bool Same => Missing == 0 && Extra == 0 && Different == 0;
}

public enum CopyStatus
{
    Copied,
    /// <summary>The source has problems. Nothing was written.</summary>
    Refused,
    /// <summary>The target already holds analyses. Nothing was written.</summary>
    TargetNotEmpty,
    /// <summary>The second reading of the source differs from what was copied. Nothing was written.</summary>
    SourceChanged
}

public sealed record CopyResult(CopyStatus Status, HistoryReport Report, IReadOnlyList<TableComparison> Comparison);
