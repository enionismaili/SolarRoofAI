using MySqlConnector;

namespace SolarRoofAI.PostgreSql.History;

/// <summary>Turns a stored MySQL value into the PostgreSQL one, or says why that cannot be done unchanged.</summary>
internal static class HistoryValue
{
    public static (object? Value, ProblemKind? Problem) Convert(HistoryColumn column, object stored)
    {
        if (stored is DBNull)
            return column.Required ? (null, ProblemKind.MissingValue) : (null, null);

        if (column.Type == typeof(Guid))
            return stored is string id && Guid.TryParseExact(id, "D", out var guid)
                ? (guid, null)
                : (null, ProblemKind.InvalidId);

        // DATETIME has no time zone. Every version of the API wrote these columns from
        // DateTime.UtcNow, so the stored value is UTC and only has to be marked as such.
        // 0001-01-01 is what an unset DateTime looks like; Npgsql would store it as -infinity.
        if (column.Type == typeof(DateTime))
            return stored is MySqlDateTime { IsValidDateTime: true } time && time.GetDateTime() != DateTime.MinValue
                ? (DateTime.SpecifyKind(time.GetDateTime(), DateTimeKind.Utc), null)
                : (null, ProblemKind.InvalidTimestamp);

        if (column.Type == typeof(bool))
            return System.Convert.ToInt64(stored) switch
            {
                0 => (false, null),
                1 => (true, null),
                _ => (null, ProblemKind.InvalidBoolean)
            };

        if (stored is string text)
        {
            // PostgreSQL text cannot hold U+0000.
            if (text.Contains('\0')) return (null, ProblemKind.NulCharacter);
            // PostgreSQL counts characters, a .NET string counts UTF-16 units.
            if (text.Length > column.MaxLength && text.EnumerateRunes().Count() > column.MaxLength)
                return (null, ProblemKind.TextTooLong);
        }

        return (stored, null);
    }

    /// <summary>Exact equality: bytes of images, bits of doubles, every character of text.</summary>
    public static bool Same(object? source, object? target) => (source, target) switch
    {
        (byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b),
        (double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b),
        _ => Equals(source, target)
    };
}
