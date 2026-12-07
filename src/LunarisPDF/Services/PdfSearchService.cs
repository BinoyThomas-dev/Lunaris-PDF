using UglyToad.PdfPig;

namespace LunarisPDF.Services;

public sealed record SearchHit(int PageNumber, string Snippet)
{
    public string DisplayLabel => $"Page {PageNumber}: {Snippet}";
}

public sealed class PdfSearchService
{
    public List<SearchHit> Search(string filePath, string query)
    {
        var results = new List<SearchHit>();
        if (string.IsNullOrWhiteSpace(query)) return results;

        using var document = PdfDocument.Open(filePath);
        foreach (var page in document.GetPages())
        {
            string text = page.Text ?? string.Empty;
            int idx = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                int start = Math.Max(0, idx - 30);
                int len = Math.Min(text.Length - start, query.Length + 60);
                string snippet = text.Substring(start, len).Replace("\r", " ").Replace("\n", " ").Trim();
                results.Add(new SearchHit(page.Number, snippet));
            }
        }
        return results;
    }
}
