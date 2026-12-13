using WebChamThi.API.Models;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.Tests;

public class SqlGradingTests
{
    private readonly SqlGraderService _grader = new();

    private static List<TestCase> SampleCases() => new()
    {
        new TestCase
        {
            Id = 1,
            Input = """
                CREATE TABLE Students (Id INT, Name TEXT, Score INT);
                INSERT INTO Students VALUES (1, 'An', 9), (2, 'Binh', 6), (3, 'Chi', 10);
                """,
            ExpectedOutput = "An|9\nChi|10",
            TimeLimitMs = 2000
        }
    };

    [Fact]
    public async Task GradeSql_CorrectQuery_ReturnsAccepted()
    {
        var sql = "SELECT Name, Score FROM Students WHERE Score >= 8 ORDER BY Id;";
        var result = await _grader.GradeAsync(sql, SampleCases(), CancellationToken.None);

        Assert.Equal(SubmissionStatus.Accepted, result.OverallStatus);
        Assert.Equal(1, result.PassedCount);
    }

    [Fact]
    public async Task GradeSql_WrongResult_ReturnsWrongAnswer()
    {
        var sql = "SELECT Name, Score FROM Students WHERE Score < 8;";
        var result = await _grader.GradeAsync(sql, SampleCases(), CancellationToken.None);

        Assert.Equal(SubmissionStatus.WrongAnswer, result.OverallStatus);
        Assert.Equal(0, result.PassedCount);
    }

    [Fact]
    public async Task GradeSql_SyntaxError_ReturnsRuntimeError()
    {
        var sql = "SELEC Name FROM NonExistentTable;";
        var result = await _grader.GradeAsync(sql, SampleCases(), CancellationToken.None);

        Assert.Equal(SubmissionStatus.RuntimeError, result.OverallStatus);
        Assert.NotNull(result.Details[0].ErrorMessage);
    }
}

