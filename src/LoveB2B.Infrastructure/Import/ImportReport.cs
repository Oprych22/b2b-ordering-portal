namespace LoveB2B.Infrastructure.Import;

public enum ImportKind { Products, PriceLists, Customers, ClientPrices }

public sealed record ImportError(int Line, string Message);

/// <summary>What an import did, or would do on a dry run.</summary>
public sealed class ImportReport
{
    public int Created { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public List<ImportError> Errors { get; } = [];
    public bool Applied { get; set; }

    public void Error(int line, string message) => Errors.Add(new ImportError(line, message));
}
