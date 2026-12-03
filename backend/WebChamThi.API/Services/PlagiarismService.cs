using System.Text.RegularExpressions;

namespace WebChamThi.API.Services;

public partial class PlagiarismService
{
    public record SimilarityPair(int SubmissionA, int StudentA, int SubmissionB, int StudentB, double SimilarityPercent);

    [GeneratedRegex(@"//.*?$|/\*.*?\*/|#.*?$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex CommentRegex();

    [GeneratedRegex(@"[a-zA-Z_]\w*|\d+|[^\s\w]")]
    private static partial Regex TokenRegex();

    public List<SimilarityPair> DetectSimilarities(
        IEnumerable<(int SubmissionId, int StudentId, string? Code)> submissions,
        double thresholdPercent = 75.0)
    {
        var items = submissions
            .Where(s => !string.IsNullOrWhiteSpace(s.Code))
            .Select(s => (s.SubmissionId, s.StudentId, Shingles: BuildShingles(s.Code!)))
            .ToList();

        var results = new List<SimilarityPair>();
        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                if (items[i].StudentId == items[j].StudentId) continue;
                var sim = Jaccard(items[i].Shingles, items[j].Shingles) * 100.0;
                if (sim >= thresholdPercent)
                {
                    results.Add(new SimilarityPair(
                        items[i].SubmissionId, items[i].StudentId,
                        items[j].SubmissionId, items[j].StudentId,
                        Math.Round(sim, 1)));
                }
            }
        }
        return results.OrderByDescending(r => r.SimilarityPercent).ToList();
    }

    private static HashSet<string> BuildShingles(string code, int k = 5)
    {
        var cleaned = CommentRegex().Replace(code, " ");
        var tokens = TokenRegex().Matches(cleaned).Select(m => m.Value).ToList();
        var set = new HashSet<string>();
        if (tokens.Count < k)
        {
            if (tokens.Count > 0) set.Add(string.Join(" ", tokens));
            return set;
        }
        for (var i = 0; i <= tokens.Count - k; i++)
            set.Add(string.Join(" ", tokens.Skip(i).Take(k)));
        return set;
    }

    private static double Jaccard(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 && b.Count == 0) return 0;
        var intersect = a.Count(x => b.Contains(x));
        var union = a.Count + b.Count - intersect;
        return union == 0 ? 0 : (double)intersect / union;
    }
}

