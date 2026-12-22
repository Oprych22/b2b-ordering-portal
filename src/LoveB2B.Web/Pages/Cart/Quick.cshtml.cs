using System.Net;
using LoveB2B.Infrastructure.Catalogue;
using LoveB2B.Infrastructure.Ordering;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Cart;

/// <summary>One row of the quick-order grid: what the buyer typed and, once checked, the product and price.</summary>
public sealed record GridRow(string? Sku, string? Qty, QuickOrderLine? Line)
{
    public static GridRow Empty => new(null, null, null);
}

/// <summary>The quick-order grid: type or paste product codes and quantities, then add them to the basket.</summary>
public class QuickModel(CartService carts, CatalogueQuery catalogue) : PageModel
{
    public const int StartingRows = 8;

    [BindProperty(Name = "sku")] public List<string?> Skus { get; set; } = [];
    [BindProperty(Name = "qty")] public List<string?> Qtys { get; set; } = [];
    [BindProperty] public string? Paste { get; set; }

    public IReadOnlyList<GridRow> Rows { get; private set; } = [];
    public int RejectedCount { get; private set; }
    public int AddedCount { get; private set; }
    public bool CanSeePrices => User.GetBuyer().CanSeePrices;

    public void OnGet() => Rows = Enumerable.Repeat(GridRow.Empty, StartingRows).ToList();

    /// <summary>Checks one grid row as the buyer leaves it (htmx) and returns it with the product and price filled in.</summary>
    public async Task<IActionResult> OnPostRowAsync(string row, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(row) || row.Length > 20 || !row.All(char.IsAsciiLetterOrDigit))
            return BadRequest();
        var checkedRow = await CheckRowAsync(Skus.FirstOrDefault(), Qtys.FirstOrDefault(), ct);
        // Table cells only survive htmx's out-of-band swap when wrapped in a template.
        return Partial("_GridResultSwap", (checkedRow, CanSeePrices, row, true));
    }

    /// <summary>More empty rows (htmx).</summary>
    public IActionResult OnGetRows(int count = 5) =>
        Partial("_GridRows", ((IReadOnlyList<GridRow>)Enumerable.Repeat(GridRow.Empty, Math.Clamp(count, 1, 20)).ToList(), CanSeePrices));

    /// <summary>Code suggestions for the grid's shared datalist (htmx).</summary>
    public async Task<IActionResult> OnGetSuggestAsync(CancellationToken ct)
    {
        var term = Request.Query["sku"].FirstOrDefault() ?? "";
        var options = (await catalogue.SuggestAsync(term, ct))
            .Select(s => $"<option value=\"{WebUtility.HtmlEncode(s.Sku)}\">{WebUtility.HtmlEncode(s.Name)}</option>");
        return Content(string.Concat(options), "text/html");
    }

    /// <summary>Fills the grid from lines pasted from a spreadsheet (htmx).</summary>
    public async Task<IActionResult> OnPostPasteAsync(CancellationToken ct)
    {
        var lines = await carts.ParseQuickOrderAsync(User.GetBuyer(), Paste ?? "", ct);
        var rows = lines.Select(l => new GridRow(l.Sku, l.Error is null ? l.Quantity.ToString() : QtyText(l.Text), l)).ToList();
        rows.AddRange(Enumerable.Repeat(GridRow.Empty, 2));
        return Partial("_GridRows", ((IReadOnlyList<GridRow>)rows, CanSeePrices));
    }

    /// <summary>Adds every filled-in grid row to the basket; rows with problems stay in the grid.</summary>
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var entered = Skus.Select((sku, i) => (Sku: sku?.Trim(), Qty: Qtys.ElementAtOrDefault(i)?.Trim()))
            .Where(r => !string.IsNullOrEmpty(r.Sku)).ToList();
        var text = string.Join("\n", entered.Select(r => $"{r.Sku}, {(string.IsNullOrEmpty(r.Qty) ? "1" : r.Qty)}"));
        var rejected = await carts.AddQuickOrderAsync(User.GetBuyer(), User.GetUserId(), text, ct);
        (AddedCount, RejectedCount) = (entered.Count - rejected.Count, rejected.Count);
        if (RejectedCount == 0)
        {
            TempData["Added"] = AddedCount == 0 ? null : $"{AddedCount} line{(AddedCount == 1 ? "" : "s")} added from quick order.";
            return Redirect("/Cart");
        }

        Rows = rejected.Select(l => new GridRow(l.Sku, QtyText(l.Text), l))
            .Concat(Enumerable.Repeat(GridRow.Empty, Math.Max(2, StartingRows - rejected.Count))).ToList();
        return Page();
    }

    private async Task<GridRow> CheckRowAsync(string? sku, string? qty, CancellationToken ct)
    {
        sku = sku?.Trim();
        qty = qty?.Trim();
        if (string.IsNullOrEmpty(sku)) return new GridRow(null, qty, null);
        var line = (await carts.ParseQuickOrderAsync(User.GetBuyer(), $"{sku}, {(string.IsNullOrEmpty(qty) ? "1" : qty)}", ct)).Single();
        return new GridRow(line.Sku ?? sku, qty, line);
    }

    private static string QtyText(string lineText)
    {
        var parts = lineText.Split([',', '\t', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? parts[^1] : "";
    }

}
