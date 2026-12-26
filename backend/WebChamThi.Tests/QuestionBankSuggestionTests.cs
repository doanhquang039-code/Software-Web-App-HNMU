using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Grading;
using WebChamThi.API.Services.Storage;

namespace WebChamThi.Tests;

public class QuestionBankSuggestionTests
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
    public async Task SuggestTestCases_DetectsPatterns_AndGeneratesEdgeCases()
    {
        await using var db = CreateDb();
        var ctrl = new QuestionBankController(db) { ControllerContext = FakeUser(1, "Teacher") };

        var primeRes = Assert.IsType<OkObjectResult>(await ctrl.SuggestTestCases(
            new TestCaseSuggestRequest("Kiểm tra số nguyên tố", "Nhập số nguyên n, in YES nếu là số nguyên tố"), CancellationToken.None));
        var primeJson = Assert.IsType<TestCaseSuggestResponse>(primeRes.Value);
        Assert.Equal("Prime / Number Theory", primeJson.DetectedPattern);
        Assert.Contains(primeJson.TestCases, t => !t.IsHidden);
        Assert.Contains(primeJson.TestCases, t => t.IsHidden && t.Input == "1");
        Assert.Contains("Math", primeJson.SuggestedTags);

        var sqlRes = Assert.IsType<OkObjectResult>(await ctrl.SuggestTestCases(
            new TestCaseSuggestRequest("Lọc điểm SQL", "Cho bảng Students(Id, Name, Score). Viết câu lệnh SELECT Score >= 8", "SQL", "Easy", "sql"), CancellationToken.None));
        var sqlJson = Assert.IsType<TestCaseSuggestResponse>(sqlRes.Value);
        Assert.Equal("SQL", sqlJson.DetectedPattern);
        Assert.Contains(sqlJson.TestCases, t => t.Category == "sql_empty");
        Assert.Contains(sqlJson.TestCases, t => t.Category == "sql_threshold");

        var asciiRes = Assert.IsType<OkObjectResult>(await ctrl.SuggestTestCases(
            new TestCaseSuggestRequest("Kiem tra so nguyen to", "Nhap n, in YES neu la so nguyen to"), CancellationToken.None));
        var asciiJson = Assert.IsType<TestCaseSuggestResponse>(asciiRes.Value);
        Assert.Equal("Prime / Number Theory", asciiJson.DetectedPattern);
        Assert.Contains("Math", asciiJson.SuggestedTags);
    }

    [Fact]
    public async Task GenerateOutputs_AndValidateTests_WorkWithSqlReferenceSolution()
    {
        await using var db = CreateDb();
        var ctrl = new QuestionBankController(db) { ControllerContext = FakeUser(1, "Teacher") };
        var storage = new TestCaseStorageService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var docker = new DockerCodeRunner(storage);
        var sqlGrader = new SqlGraderService();

        var cases = new List<QuestionBankController.BankTestCaseDto>
        {
            new("CREATE TABLE S (Id INT, Name TEXT, Score INT); INSERT INTO S VALUES (1,'An',9),(2,'Binh',6);", "", false),
            new("CREATE TABLE S (Id INT, Name TEXT, Score INT);", "", true),
            new("CREATE TABLE S (Id INT, Name TEXT, Score INT);", "", true) // duplicate input
        };

        var genRes = Assert.IsType<OkObjectResult>(await ctrl.GenerateExpectedOutputs(
            new QuestionBankController.ReferenceRunRequest("sql", "SELECT Name FROM S WHERE Score >= 8 ORDER BY Id;", cases),
            docker, sqlGrader, CancellationToken.None));
        var genDoc = JsonDocument.Parse(JsonSerializer.Serialize(genRes.Value)).RootElement;
        Assert.Equal(3, genDoc.GetProperty("SuccessCount").GetInt32());
        Assert.Equal("An", genDoc.GetProperty("Results")[0].GetProperty("ExpectedOutput").GetString());
        Assert.True(genDoc.GetProperty("RecommendedTimeLimitMs").GetInt32() >= 500);

        // Validate with one wrong expected output & duplicate input
        var validateCases = new List<QuestionBankController.BankTestCaseDto>
        {
            new("CREATE TABLE S (Id INT, Name TEXT, Score INT); INSERT INTO S VALUES (1,'An',9);", "An", false),
            new("CREATE TABLE S (Id INT, Name TEXT, Score INT);", "WRONG", true),
            new("CREATE TABLE S (Id INT, Name TEXT, Score INT);", "", true)
        };
        var valRes = Assert.IsType<OkObjectResult>(await ctrl.ValidateTestCases(
            new QuestionBankController.ReferenceRunRequest("sql", "SELECT Name FROM S WHERE Score >= 8;", validateCases),
            docker, sqlGrader, CancellationToken.None));
        var valDoc = JsonDocument.Parse(JsonSerializer.Serialize(valRes.Value)).RootElement;
        Assert.Equal(2, valDoc.GetProperty("PassedCount").GetInt32());
        var warningsText = string.Join(" | ", valDoc.GetProperty("Warnings").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("trùng Input", warningsText);
        Assert.Contains("chưa có Expected Output", warningsText);
        Assert.Contains("2/3", warningsText);
    }

    [Fact]
    public async Task DeleteBankQuestion_BlocksWhenUsedInExamOrSubmissions()
    {
        await using var db = CreateDb();
        db.Questions.Add(new Question { Id = 1, Title = "UsedQ", IsInBank = true });
        db.ExamVariants.Add(new ExamVariant { Id = 1, ExamId = 1, VariantCode = "101" });
        db.ExamVariantQuestions.Add(new ExamVariantQuestion { ExamVariantId = 1, QuestionId = 1, OrderIndex = 1 });
        await db.SaveChangesAsync();

        var ctrl = new QuestionBankController(db) { ControllerContext = FakeUser(1, "Teacher") };
        Assert.IsType<ConflictObjectResult>(await ctrl.DeleteBankQuestion(1, CancellationToken.None));
        Assert.NotNull(await db.Questions.FindAsync(1));
    }

    [Fact]
    public async Task GetBankQuestions_FiltersSearchAndTag_AndComputesUsageAndAcRate()
    {
        await using var db = CreateDb();
        db.Questions.AddRange(
            new Question
            {
                Id = 1, Title = "Binary Search Demo", Content = "Find target", IsInBank = true, Tags = "DSA,Binary Search",
                TestCases = new List<TestCase>
                {
                    new() { Input = "1", ExpectedOutput = "1", IsHidden = false },
                    new() { Input = "2", ExpectedOutput = "2", IsHidden = true }
                }
            },
            new Question { Id = 2, Title = "SQL Join Demo", Content = "Join tables", IsInBank = true, Tags = "SQL,JOIN" }
        );
        db.ExamVariants.Add(new ExamVariant { Id = 1, ExamId = 1, VariantCode = "101" });
        db.ExamVariantQuestions.Add(new ExamVariantQuestion { ExamVariantId = 1, QuestionId = 1, OrderIndex = 1 });
        db.Submissions.AddRange(
            new Submission { Id = 1, QuestionId = 1, StudentId = 10, Status = SubmissionStatus.Accepted },
            new Submission { Id = 2, QuestionId = 1, StudentId = 11, Status = SubmissionStatus.WrongAnswer }
        );
        await db.SaveChangesAsync();

        var ctrl = new QuestionBankController(db) { ControllerContext = FakeUser(1, "Teacher") };
        var res = Assert.IsType<OkObjectResult>(await ctrl.GetBankQuestions(null, null, "binary", "DSA", CancellationToken.None));
        var arr = JsonDocument.Parse(JsonSerializer.Serialize(res.Value)).RootElement;
        Assert.Equal(1, arr.GetArrayLength());
        var item = arr[0];
        Assert.Equal(1, item.GetProperty("PublicTestCount").GetInt32());
        Assert.Equal(1, item.GetProperty("HiddenTestCount").GetInt32());
        Assert.Equal(1, item.GetProperty("UsageCount").GetInt32());
        Assert.Equal(50.0, item.GetProperty("AcRatePercent").GetDouble());
    }

    [Fact]
    public async Task Exams_PreviewVariants_ExcludeRecent_AndAttachBankQuestions()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "ABC123", Name = "L1", TeacherId = 1 });
        db.Exams.AddRange(
            new Exam { Id = 1, Title = "Old Exam", ClassroomId = 1, CreatedById = 1 },
            new Exam { Id = 2, Title = "New Exam", ClassroomId = 1, CreatedById = 1 }
        );
        db.Questions.AddRange(
            new Question { Id = 10, Title = "Old Easy", IsInBank = true, Difficulty = QuestionDifficulty.Easy, Tags = "Array" },
            new Question
            {
                Id = 11, Title = "Fresh Easy", IsInBank = true, Difficulty = QuestionDifficulty.Easy, Tags = "Array",
                TestCases = new List<TestCase> { new() { Input = "1", ExpectedOutput = "1", IsHidden = true } }
            }
        );
        db.ExamVariants.Add(new ExamVariant { Id = 1, ExamId = 1, VariantCode = "101" });
        db.ExamVariantQuestions.Add(new ExamVariantQuestion { ExamVariantId = 1, QuestionId = 10, OrderIndex = 1 });
        await db.SaveChangesAsync();

        var ctrl = new ExamsController(db) { ControllerContext = FakeUser(1, "Teacher") };

        // PreviewOnly should NOT persist any variant on exam #2
        var previewRes = Assert.IsType<OkObjectResult>(await ctrl.GenerateVariants(
            2,
            new GenerateVariantsRequest(1, 1, 0, 0, null, "Array", ExcludeRecentForClassroom: true, PreviewOnly: true),
            CancellationToken.None));
        var previewDoc = JsonDocument.Parse(JsonSerializer.Serialize(previewRes.Value)).RootElement;
        Assert.True(previewDoc.GetProperty("PreviewOnly").GetBoolean());
        Assert.Equal(11, previewDoc.GetProperty("Variants")[0].GetProperty("QuestionIds")[0].GetInt32());
        Assert.Equal(0, await db.ExamVariants.CountAsync(v => v.ExamId == 2));

        // Suggest should pick fresh question #11
        var sugRes = Assert.IsType<OkObjectResult>(await ctrl.SuggestBankQuestions(
            2, new SuggestExamQuestionsRequest(null, 1, 0, 0, ExcludeRecentForClassroom: true), CancellationToken.None));
        var sugDoc = JsonDocument.Parse(JsonSerializer.Serialize(sugRes.Value)).RootElement;
        Assert.Equal(11, sugDoc.GetProperty("Questions")[0].GetProperty("Id").GetInt32());

        // Attach preserves bank question ExamId == null
        Assert.IsType<OkObjectResult>(await ctrl.AttachBankQuestions(
            2, new AttachBankQuestionsRequest(new List<int> { 11 }, "101"), CancellationToken.None));
        Assert.Equal(1, await db.ExamVariants.CountAsync(v => v.ExamId == 2));
        Assert.Null((await db.Questions.FindAsync(11))!.ExamId);
    }
}

