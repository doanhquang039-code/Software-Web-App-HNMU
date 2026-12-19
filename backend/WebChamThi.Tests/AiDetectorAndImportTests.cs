using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.Tests;

public class AiDetectorAndImportTests
{
    private static AppDbContext CreateDb()
        => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public void AiCodeDetector_FlagsBurstInsertAndAiComments()
    {
        var detector = new AiCodeDetectorService();
        var aiLikeCode = """
            // Initialize variables
            int main() {
                // Check if input is valid
                int a = 1, b = 2;
                // Return the result
                return a + b;
            }
            """;
        var telemetry = new EditorTelemetry(
            TotalKeystrokes: 80,
            BackspaceCount: 0,
            BurstInserts: 2,
            ElapsedSeconds: 10);

        var result = detector.Analyze(aiLikeCode, "cpp", telemetry);

        Assert.True(result.Score >= 70);
        Assert.Equal("High", result.Level);
        Assert.NotEmpty(result.Reasons);
    }

    [Fact]
    public void AiCodeDetector_AllowsNormalHumanCoding()
    {
        var detector = new AiCodeDetectorService();
        var humanCode = """
            #include <iostream>
            using namespace std;
            int main() {
                int a, b;
                cin >> a >> b;
                cout << a + b;
                return 0;
            }
            """;
        var telemetry = new EditorTelemetry(
            TotalKeystrokes: 110,
            BackspaceCount: 18,
            BurstInserts: 0,
            ElapsedSeconds: 95);

        var result = detector.Analyze(humanCode, "cpp", telemetry);

        Assert.Equal(0, result.Score);
        Assert.Equal("None", result.Level);
    }

    [Fact]
    public async Task QuestionBank_ImportQuestions_CreatesMultipleQuestionsWithTests()
    {
        await using var db = CreateDb();
        var controller = new QuestionBankController(db);

        var items = new List<QuestionBankController.CreateBankQuestionRequest>
        {
            new("Sum A+B", "Tinh tong", null, "Easy", "Math", 10m, "cpp,python", null, null,
                "IgnoreTrailingWhitespace", 1e-6, null,
                new List<QuestionBankController.BankTestCaseDto>
                {
                    new("1 2", "3", false),
                    new("10 20", "30", true)
                }),
            new("Prime Check", "Kiem tra nguyen to", null, "Medium", "Math", 10m, "cpp", null, null,
                "IgnoreTrailingWhitespace", 1e-6, null,
                new List<QuestionBankController.BankTestCaseDto>
                {
                    new("7", "YES", false)
                })
        };

        var res = await controller.ImportQuestions(items, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(res);

        Assert.Equal(2, await db.Questions.CountAsync());
        Assert.Equal(3, await db.TestCases.CountAsync());
        Assert.NotNull(ok.Value);
    }

    [Fact]
    public async Task Submit_OfficialExamWithAiSuspicion_LogsProctorWarning_PracticeExamDoesNot()
    {
        await using var db = CreateDb();
        var officialExam = new Exam { Id = 1, Title = "Thi Cuoi Ky", IsPractice = false, StartTime = DateTime.UtcNow.AddHours(-1), EndTime = DateTime.UtcNow.AddHours(1) };
        var practiceExam = new Exam { Id = 2, Title = "On Tap", IsPractice = true, StartTime = DateTime.UtcNow.AddHours(-1), EndTime = DateTime.UtcNow.AddHours(1) };
        db.Exams.AddRange(officialExam, practiceExam);
        db.Questions.AddRange(
            new Question { Id = 10, ExamId = 1, Title = "Bai Thi", Content = "A+B", Type = QuestionType.Code, AllowedLanguages = "cpp" },
            new Question { Id = 20, ExamId = 2, Title = "Bai On Tap", Content = "A+B", Type = QuestionType.Code, AllowedLanguages = "cpp" }
        );
        await db.SaveChangesAsync();

        var controller = new SubmissionsController(db, new SubmissionQueue())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "99"),
                        new Claim(ClaimTypes.Role, "Student")
                    }, "TestAuth"))
                }
            }
        };

        var aiCode = "// Initialize variables\n// Check if valid\n// Return the result\nint main(){return 0;}";
        var telemetry = new EditorTelemetry(TotalKeystrokes: 80, BackspaceCount: 0, BurstInserts: 2, ElapsedSeconds: 8);

        var res1 = await controller.Submit(new SubmissionsController.CreateSubmissionRequest(10, 99, "cpp", aiCode, null, null, telemetry), CancellationToken.None);
        Assert.IsType<AcceptedResult>(res1);

        var res2 = await controller.Submit(new SubmissionsController.CreateSubmissionRequest(20, 99, "cpp", aiCode, null, null, telemetry), CancellationToken.None);
        Assert.IsType<AcceptedResult>(res2);

        var officialLogs = await db.ProctorLogs.Where(p => p.ExamId == 1 && p.EventType == "AiCodeSuspicion").ToListAsync();
        var practiceLogs = await db.ProctorLogs.Where(p => p.ExamId == 2 && p.EventType == "AiCodeSuspicion").ToListAsync();

        Assert.Single(officialLogs);
        Assert.Contains("High", officialLogs[0].Details);
        Assert.Empty(practiceLogs);
    }

    [Fact]
    public async Task DbSeeder_SeedsDiverseProblemsAcross4Subjects_Idempotently()
    {
        await using var db = CreateDb();
        await DbSeeder.SeedAsync(db);
        await DbSeeder.SeedAsync(db); // gọi lần 2 để chắc chắn không nhân đôi dữ liệu

        var bankCount = await db.Questions.CountAsync(q => q.IsInBank);
        var subjectCount = await db.Subjects.CountAsync();
        var icpcCount = await db.Questions.CountAsync(q => q.IsInBank && q.Tags != null && q.Tags.Contains("ICPC"));

        Assert.Equal(4, subjectCount);
        Assert.True(bankCount >= 26, $"Expected >= 26 bank questions, got {bankCount}");
        Assert.True(icpcCount >= 7, $"Expected >= 7 ICPC questions, got {icpcCount}");
    }
}
