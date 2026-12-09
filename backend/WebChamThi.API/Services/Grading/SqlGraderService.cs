using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;
using WebChamThi.API.Models;

namespace WebChamThi.API.Services.Grading;

public class SqlGraderService
{
    public async Task<CodeRunResult> GradeAsync(
        string studentSql,
        IEnumerable<TestCase> testCases,
        CancellationToken ct)
    {
        var cases = testCases.ToList();
        if (cases.Count == 0)
            return new CodeRunResult(SubmissionStatus.Accepted, 0, 0, 0, null, new());

        var details = new List<TestCaseRunResult>();
        var maxTime = 0;
        var passed = 0;
        var overallStatus = SubmissionStatus.Accepted;

        foreach (var tc in cases)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                await using var conn = new SqliteConnection("Data Source=:memory:");
                await conn.OpenAsync(ct);

                // 1. Chạy script khởi tạo schema & dữ liệu của test case (TestCase.Input)
                if (!string.IsNullOrWhiteSpace(tc.Input))
                {
                    await using var initCmd = conn.CreateCommand();
                    initCmd.CommandText = tc.Input;
                    await initCmd.ExecuteNonQueryAsync(ct);
                }

                // 2. Chạy truy vấn của thí sinh
                await using var queryCmd = conn.CreateCommand();
                queryCmd.CommandText = studentSql;
                queryCmd.CommandTimeout = Math.Max(1, tc.TimeLimitMs / 1000);

                var actualOutput = await ReadResultAsTextAsync(queryCmd, ct);
                sw.Stop();

                var execMs = (int)sw.ElapsedMilliseconds;
                maxTime = Math.Max(maxTime, execMs);

                var isMatch = Normalize(actualOutput) == Normalize(tc.ExpectedOutput);
                if (isMatch)
                {
                    passed++;
                    details.Add(new TestCaseRunResult(tc.Id, true, SubmissionStatus.Accepted, execMs));
                }
                else
                {
                    if (overallStatus == SubmissionStatus.Accepted)
                        overallStatus = SubmissionStatus.WrongAnswer;
                    details.Add(new TestCaseRunResult(tc.Id, false, SubmissionStatus.WrongAnswer, execMs,
                        $"Expected:\n{Normalize(tc.ExpectedOutput)}\nActual:\n{Normalize(actualOutput)}"));
                }
            }
            catch (SqliteException ex)
            {
                sw.Stop();
                if (overallStatus == SubmissionStatus.Accepted)
                    overallStatus = SubmissionStatus.RuntimeError;
                details.Add(new TestCaseRunResult(tc.Id, false, SubmissionStatus.RuntimeError, (int)sw.ElapsedMilliseconds, ex.Message));
            }
        }

        return new CodeRunResult(overallStatus, passed, cases.Count, maxTime, null, details);
    }

    public async Task<(bool Success, string Output, string? Error, int ElapsedMs)> RunSingleAsync(
        string studentSql, string? initSql, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync(ct);
            if (!string.IsNullOrWhiteSpace(initSql))
            {
                await using var initCmd = conn.CreateCommand();
                initCmd.CommandText = initSql;
                await initCmd.ExecuteNonQueryAsync(ct);
            }
            await using var queryCmd = conn.CreateCommand();
            queryCmd.CommandText = studentSql;
            queryCmd.CommandTimeout = 2;
            var output = await ReadResultAsTextAsync(queryCmd, ct);
            sw.Stop();
            return (true, output, null, (int)sw.ElapsedMilliseconds);
        }
        catch (SqliteException ex)
        {
            sw.Stop();
            return (false, "", ex.Message, (int)sw.ElapsedMilliseconds);
        }
    }

    private static async Task<string> ReadResultAsTextAsync(SqliteCommand cmd, CancellationToken ct)
    {
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var sb = new StringBuilder();
        while (await reader.ReadAsync(ct))
        {
            var cols = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
                cols[i] = reader.IsDBNull(i) ? "NULL" : reader.GetValue(i).ToString() ?? "";
            sb.AppendLine(string.Join("|", cols));
        }
        return sb.ToString();
    }

    private static string Normalize(string text)
        => string.Join("\n", text
            .Replace("\r\n", "\n")
            .Split('\n')
            .Select(line => line.TrimEnd()))
            .Trim();
}

