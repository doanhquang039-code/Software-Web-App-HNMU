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

public class IcpcAndCheckerTests
{
    [Fact]
    public async Task SqlGrader_RunSingleAsync_ReturnsQueryOutput()
    {
        var grader = new SqlGraderService();
        var res = await grader.RunSingleAsync(
            "SELECT 1 + 2;", null, CancellationToken.None);
        Assert.True(res.Success);
        Assert.Equal("3", res.Output.Trim());
    }

    [Fact]
    public async Task CreateMockExam_PicksQuestionsFromBank()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new AppDbContext(opts);
        db.Questions.AddRange(
            new Question { Id = 1, Title = "Q1", Type = QuestionType.Code, IsInBank = true },
            new Question { Id = 2, Title = "Q2", Type = QuestionType.Code, IsInBank = true }
        );
        await db.SaveChangesAsync();

        var ctrl = new ExamsController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "5"),
                        new Claim(ClaimTypes.Role, "Student")
                    }, "TestAuth"))
                }
            }
        };

        var res = await ctrl.CreateMockExam(new CreateMockExamRequest(null, 2, 45), CancellationToken.None);
        Assert.IsType<OkObjectResult>(res);
        var exam = await db.Exams.Include(e => e.Variants).SingleAsync();
        Assert.True(exam.IsPractice);
        Assert.Single(exam.Variants);
    }

    [Fact]
    public async Task BankQuestion_UpdateIncrementsTestVersion_AndDeleteRemoves()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new AppDbContext(opts);
        var ctrl = new QuestionBankController(db);

        await ctrl.CreateBankQuestion(new QuestionBankController.CreateBankQuestionRequest(
            "Bài mẫu", "Nội dung", null, "Easy", "Basic", 10m, "cpp", null, null,
            "IgnoreTrailingWhitespace", 1e-6, null,
            new List<QuestionBankController.BankTestCaseDto> { new("1", "1", false) }), CancellationToken.None);

        var q = await db.Questions.SingleAsync();
        await ctrl.UpdateBankQuestion(q.Id, new QuestionBankController.CreateBankQuestionRequest(
            "Bài mẫu v2", "Nội dung mới", null, "Medium", "Basic", 10m, "cpp,python", 5, null,
            "IgnoreTrailingWhitespace", 1e-6, null,
            new List<QuestionBankController.BankTestCaseDto> { new("2", "2", true) }), CancellationToken.None);

        var updated = await db.Questions.FindAsync(q.Id);
        Assert.Equal(2, updated!.TestVersion);
        Assert.Equal("Bài mẫu v2", updated.Title);

        await ctrl.DeleteBankQuestion(q.Id, CancellationToken.None);
        Assert.Empty(await db.Questions.ToListAsync());
    }

    [Fact]
    public void IcpcScoreboard_RanksBySolvedThenLowestPenalty()
    {
        var start = new DateTime(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);
        var questions = new List<(int, string)> { (1, "Bài A"), (2, "Bài B") };

        // SV 1: Giải Bài A ở phút 10 (1 lần sai trước -> 10 + 20 = 30đ), giải Bài B ở phút 25 (0 sai) => 2 AC, 55 penalty
        // SV 2: Giải Bài A ở phút 5 (0 sai), giải Bài B ở phút 20 (0 sai) => 2 AC, 25 penalty (Xếp trên SV 1!)
        var subs = new List<(int, string, int, SubmissionStatus, DateTime)>
        {
            (101, "An", 1, SubmissionStatus.WrongAnswer, start.AddMinutes(5)),
            (101, "An", 1, SubmissionStatus.Accepted, start.AddMinutes(10)),
            (101, "An", 2, SubmissionStatus.Accepted, start.AddMinutes(25)),
            (102, "Bình", 1, SubmissionStatus.Accepted, start.AddMinutes(5)),
            (102, "Bình", 2, SubmissionStatus.Accepted, start.AddMinutes(20))
        };

        var rows = IcpcScoreboardService.Compute(start, questions, subs);

        Assert.Equal(2, rows.Count);
        Assert.Equal("Bình", rows[0].StudentName);
        Assert.Equal(25, rows[0].TotalPenaltyMinutes);
        Assert.Equal("An", rows[1].StudentName);
        Assert.Equal(55, rows[1].TotalPenaltyMinutes);
    }
}

