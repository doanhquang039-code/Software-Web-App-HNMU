using System.Globalization;
using WebChamThi.API.Models;

namespace WebChamThi.API.Services.Grading;

public static class OutputComparer
{
    public static bool AreEqual(string actual, string expected, OutputCompareMode mode, double epsilon = 1e-6)
    {
        var normA = Normalize(actual);
        var normE = Normalize(expected);

        if (mode == OutputCompareMode.IgnoreTrailingWhitespace)
            return normA == normE;

        // So sánh từng token: nếu là số thực thì dùng sai số epsilon
        var tokensA = normA.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var tokensE = normE.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokensA.Length != tokensE.Length) return false;

        for (var i = 0; i < tokensA.Length; i++)
        {
            if (double.TryParse(tokensA[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var da) &&
                double.TryParse(tokensE[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var de))
            {
                if (Math.Abs(da - de) > epsilon) return false;
            }
            else if (tokensA[i] != tokensE[i])
            {
                return false;
            }
        }
        return true;
    }

    public static string Normalize(string text)
        => string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd())).Trim();
}

