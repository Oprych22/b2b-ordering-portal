using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;

namespace LoveB2B.Infrastructure.Import;

/// <summary>One data row of a CSV file, read by column name.</summary>
public sealed class CsvRow(int line, IReadOnlyDictionary<string, string> values)
{
    public int Line { get; } = line;

    public string Get(string column) => values.TryGetValue(column, out var v) ? v.Trim() : "";
}

/// <summary>
/// Reads a CSV file with a header row. Column names are matched case-insensitively,
/// with spaces treated as underscores, so "Base Price" and "base_price" both work.
/// </summary>
public static class CsvRows
{
    public static List<CsvRow> Read(TextReader reader, IReadOnlyCollection<string> required, ImportReport report)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            DetectDelimiter = true,
            TrimOptions = TrimOptions.Trim,
            BadDataFound = null,
            MissingFieldFound = null,
        };
        using var csv = new CsvReader(reader, config);

        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            report.Error(1, "The file is empty or has no header row.");
            return [];
        }

        var headers = csv.HeaderRecord.Select(Normalise).ToArray();
        var missing = required.Where(r => !headers.Contains(r)).ToList();
        if (missing.Count > 0)
        {
            report.Error(1, $"Missing column(s): {string.Join(", ", missing)}.");
            return [];
        }

        var rows = new List<CsvRow>();
        while (csv.Read())
        {
            var values = new Dictionary<string, string>();
            for (var i = 0; i < headers.Length; i++)
                values[headers[i]] = csv.TryGetField(i, out string? v) ? v ?? "" : "";
            if (values.Values.All(string.IsNullOrWhiteSpace))
                continue;
            rows.Add(new CsvRow(csv.Parser.RawRow, values));
        }
        return rows;
    }

    private static string Normalise(string header) =>
        header.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');

    public static bool TryMoney(string text, out decimal value) =>
        decimal.TryParse(text.TrimStart('£').Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out value)
        && value >= 0 && decimal.Round(value, 4) == value;

    /// <summary>Like <see cref="TryMoney"/> but allows negatives, e.g. a customer in credit.</summary>
    public static bool TrySignedMoney(string text, out decimal value)
    {
        var negative = text.StartsWith('-');
        var ok = TryMoney(negative ? text[1..] : text, out value);
        if (negative) value = -value;
        return ok;
    }

    public static bool TryQuantity(string text, out int value)
    {
        if (text == "") { value = 1; return true; }
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1;
    }

    public static bool TryDate(string text, out DateOnly? value)
    {
        value = null;
        if (text == "") return true;
        if (!DateOnly.TryParseExact(text, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return false;
        value = d;
        return true;
    }

    public static bool TryBool(string text, bool defaultValue, out bool value)
    {
        switch (text.ToLowerInvariant())
        {
            case "": value = defaultValue; return true;
            case "true" or "yes" or "y" or "1": value = true; return true;
            case "false" or "no" or "n" or "0": value = false; return true;
            default: value = defaultValue; return false;
        }
    }
}
