using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
namespace WebChamThi.Tests;
public class RoadmapTests
{
    private static AppDbContext CreateDb()
        => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task GetMyRoadmap_IdentifiesWeakTopicsAndRecommendsEasyFirst()
    {
        await using var db = CreateDb();
        db.Questions.AddRange(
            new Question { Id = 1, Title = "Array Easy", Type = QuestionType.Code, Difficulty = QuestionDifficulty.Easy, Tags = "Array", IsInBank = true },
            new Question { Id = 2, Title = "SQL Easy", Type = QuestionType.Code, Difficulty = QuestionDifficulty.Easy, Tags = "SQL", IsInBank = true },
            new Question { Id = 3, Title = "SQL Hard", Type = QuestionType.Code, Difficulty = QuestionDifficulty.Hard, Tags = "SQL", IsInBank = true }
        );
        // Sinh viên đã làm đúng bài Array Easy, chưa làm SQL
        db.Submissions.Add(new Submission
        {
            Id = 1, QuestionId = 1, StudentId = 50, Status = SubmissionStatus.Accepted, Score = 10m
        });
        await db.SaveChangesAsync();

        var controller = new RoadmapController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, "50"),
                        new Claim(ClaimTypes.Role, "Student")
                    }, "TestAuth"))
                }
            }
        };

        var res = await controller.GetMyRoadmap("pass", CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(res);
        var json = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value)).RootElement;

        Assert.Equal(3, json.GetProperty("TotalBankQuestions").GetInt32());
        Assert.Equal(1, json.GetProperty("SolvedCount").GetInt32());

        var recs = json.GetProperty("RecommendedProblems");
        Assert.Equal(2, recs.GetArrayLength());
        Assert.Equal("SQL Easy", recs[0].GetProperty("Title").GetString());
        Assert.Equal("SQL Hard", recs[1].GetProperty("Title").GetString());

        // Kiểm tra chế độ mục tiêu điểm cao (goal=high): ưu tiên bài Hard trước
        var highRes = await controller.GetMyRoadmap("high", CancellationToken.None);
        var highOk = Assert.IsType<OkObjectResult>(highRes);
        var highJson = JsonDocument.Parse(JsonSerializer.Serialize(highOk.Value)).RootElement;
        var highRecs = highJson.GetProperty("RecommendedProblems");
        Assert.Equal("SQL Hard", highRecs[0].GetProperty("Title").GetString());
    }
} 

