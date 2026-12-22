namespace LoveB2B.Domain.Catalogue;

/// <summary>A catalogue section. Two levels are enough for a trade catalogue: a section and its subsections.</summary>
public class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }

    /// <summary>URL-safe name, unique within the deployment.</summary>
    public required string Slug { get; set; }

    public Guid? ParentId { get; set; }
    public int SortOrder { get; set; }

    public static string ToSlug(string name) =>
        string.Join("-", new string(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
