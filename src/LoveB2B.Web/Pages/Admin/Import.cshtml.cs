using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Admin;

/// <summary>
/// Upload a CSV, see a dry-run report, then apply it. The upload is kept in a temporary file
/// between the preview and the apply so the same bytes are checked and written.
/// </summary>
public class ImportModel(Importer importer, AuditLog audit) : PageModel
{
    private const long MaxBytes = 20 * 1024 * 1024;

    [BindProperty] public ImportKind Kind { get; set; } = ImportKind.Products;
    [BindProperty] public string? UploadId { get; set; }
    public string? FileName { get; set; }
    public ImportReport? Report { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostPreviewAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0 || file.Length > MaxBytes)
        {
            ModelState.AddModelError("", "Choose a CSV file of up to 20 MB.");
            return Page();
        }

        UploadId = Guid.NewGuid().ToString("N");
        FileName = Path.GetFileName(file.FileName);
        await using (var stream = System.IO.File.Create(UploadPath(UploadId)))
            await file.CopyToAsync(stream, ct);

        using var reader = new StreamReader(UploadPath(UploadId));
        Report = await importer.ImportAsync(Kind, reader, apply: false, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostApplyAsync(CancellationToken ct)
    {
        if (UploadId is null || !Guid.TryParseExact(UploadId, "N", out _) || !System.IO.File.Exists(UploadPath(UploadId)))
        {
            ModelState.AddModelError("", "That upload has expired. Please choose the file again.");
            return Page();
        }

        using (var reader = new StreamReader(UploadPath(UploadId)))
            Report = await importer.ImportAsync(Kind, reader, apply: true, ct);
        if (Report.Applied)
            await audit.WriteAsync(User.Identity!.Name!, $"Imported {Kind switch { ImportKind.PriceLists => "price lists", ImportKind.ClientPrices => "client prices", _ => Kind.ToString().ToLowerInvariant() }}",
                detail: $"{Report.Created} added, {Report.Updated} changed, {Report.Unchanged} unchanged", ct: ct);
        System.IO.File.Delete(UploadPath(UploadId));
        UploadId = null;
        return Page();
    }

    private static string UploadPath(string id) => Path.Combine(Path.GetTempPath(), $"loveb2b-import-{id}.csv");
}
