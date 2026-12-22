using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Import;
using LoveB2B.Infrastructure.Ordering;

namespace LoveB2B.Web;

/// <summary>
/// Command-line verbs, run inside a client's container by the scripts in /scripts:
///   import &lt;products|price-lists|customers|client-prices&gt; &lt;file|-&gt; [--apply]
///   add-staff &lt;email&gt;          (password read from standard input)
///   export-orders                (CSV of orders not yet exported, to standard output)
/// </summary>
public static class Commands
{
    public static readonly HashSet<string> Names = ["import", "add-staff", "export-orders"];

    private static readonly Dictionary<string, ImportKind> Kinds = new()
    {
        ["products"] = ImportKind.Products,
        ["price-lists"] = ImportKind.PriceLists,
        ["customers"] = ImportKind.Customers,
        ["client-prices"] = ImportKind.ClientPrices,
    };

    public static async Task<int> RunAsync(IServiceProvider services, string command, string[] args)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        switch (command)
        {
            case "import":
                return await ImportAsync(sp.GetRequiredService<Importer>(), args);

            case "add-staff" when args.Length == 1:
                var password = (await Console.In.ReadLineAsync())?.Trim() ?? "";
                try
                {
                    var staff = await sp.GetRequiredService<AccountService>().SetStaffAsync(args[0], password);
                    Console.Error.WriteLine($"Staff user {staff.Email} is ready.");
                    return 0;
                }
                catch (ArgumentException ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return 1;
                }

            case "export-orders":
                var count = await sp.GetRequiredService<OrderService>().ExportNewAsync(Console.Out);
                await Console.Out.FlushAsync();
                Console.Error.WriteLine($"Exported {count} order(s).");
                return 0;

            default:
                Console.Error.WriteLine("Usage: import <kind> <file|-> [--apply] | add-staff <email> | export-orders");
                return 2;
        }
    }

    private static async Task<int> ImportAsync(Importer importer, string[] args)
    {
        if (args.Length < 2 || !Kinds.TryGetValue(args[0], out var kind))
        {
            Console.Error.WriteLine($"Usage: import <{string.Join("|", Kinds.Keys)}> <file|-> [--apply]");
            return 2;
        }
        var apply = args.Contains("--apply");

        using var reader = args[1] == "-" ? new StreamReader(Console.OpenStandardInput()) : new StreamReader(args[1]);
        var report = await importer.ImportAsync(kind, reader, apply);

        foreach (var error in report.Errors)
            Console.WriteLine($"  line {error.Line}: {error.Message}");
        Console.WriteLine($"{args[0]}: {report.Created} to create, {report.Updated} to update, {report.Unchanged} unchanged, {report.Errors.Count} error(s).");
        Console.WriteLine(report.Applied ? "Applied."
            : report.Errors.Count > 0 ? "Nothing written: fix the errors and run again."
            : "Dry run, nothing written. Add --apply to write these changes.");
        return report.Errors.Count > 0 ? 1 : 0;
    }
}
