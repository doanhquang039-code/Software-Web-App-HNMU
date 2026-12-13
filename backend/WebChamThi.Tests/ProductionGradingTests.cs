using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.Tests;

public class ProductionGradingTests
{
    private static AppDbContext CreateDb()
        => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ControllerContext FakeUser(int userId, string role) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            }, "TestAuth"))
        }
    };

    [Fact]
    public void OutputComparer_FloatTolerance_MatchesWithinEpsilon()
    {
        Assert.True(OutputComparer.AreEqual("3.1415927", "3.1415926", OutputCompareMode.FloatTolerance, 1e-6));
        Assert.False(OutputComparer.AreEqual("3.15", "3.14", OutputCompareMode.FloatTolerance, 1e-6));
    }

    [Fact]
    public void PlagiarismService_DetectsSimilarSubmissions()
    {
        var svc = new PlagiarismService();
        var code1 = "int main() { int a, b; cin >> a >> b; cout << a + b << endl; return 0; }";
        var code2 = "// bai cua sinh vien B\nint main() { int a, b; cin >> a >> b; cout << a + b << endl; return 0; }";
        var code3 = "print('hello world')";

        var pairs = svc.DetectSimilarities(new[]
        {
            (1, 10, (string?)code1),
            (2, 20, (string?)code2),
            (3, 30, (string?)code3)
        }, thresholdPercent: 75.0);

        Assert.Single(pairs);
        Assert.Equal(100.0, pairs[0].SimilarityPercent);
    }

    [Fact]
    public async Task Submit_RateLimitWithin5Seconds_Returns429()
    {
        await using var db = CreateDb();
        db.Questions.Add(new Question { Id = 1, Title = "Sum", Type = QuestionType.Code, AllowedLanguages = "cpp" });
        await db.SaveChangesAsync();

        var ctrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(10, "Student") };
        var first = await ctrl.Submit(new SubmissionsController.CreateSubmissionRequest(1, 10, "cpp", "int main(){}", null), CancellationToken.None);
        Assert.IsType<AcceptedResult>(first);

        var second = await ctrl.Submit(new SubmissionsController.CreateSubmissionRequest(1, 10, "cpp", "int main(){}", null), CancellationToken.None);
        var status = Assert.IsType<ObjectResult>(second);
        Assert.Equal(429, status.StatusCode);
    }

    [Fact]
    public async Task RejudgeAndOverrideScore_CreatesAuditLogsAndIncrementsVersion()
    {
        await using var db = CreateDb();
        var q = new Question { Id = 1, Title = "Q1", Type = QuestionType.Code, MaxScore = 10m, TestVersion = 1 };
        var sub = new Submission { Id = 100, QuestionId = 1, StudentId = 20, Status = SubmissionStatus.WrongAnswer, Score = 4.0m };
        db.Questions.Add(q);
        db.Submissions.Add(sub);
        await db.SaveChangesAsync();

        var ctrl = new TeacherGradingController(db, new SubmissionQueue(), new PlagiarismService())
        {
            ControllerContext = FakeUser(1, "Teacher")
        };

        await ctrl.RejudgeQuestion(1, new TeacherGradingController.RejudgeRequest("Sửa test"), CancellationToken.None);
        Assert.Equal(2, (await db.Questions.FindAsync(1))!.TestVersion);

        await ctrl.OverrideScore(100, new TeacherGradingController.OverrideScoreRequest(9.5m, "Chấm bổ sung"), CancellationToken.None);
        var updated = await db.Submissions.FindAsync(100);
        Assert.Equal(4.0m, updated!.OriginalScore);
        Assert.Equal(9.5m, updated.Score);

        var logs = await db.AuditLogs.ToListAsync();
        Assert.Equal(2, logs.Count);
    }
}

