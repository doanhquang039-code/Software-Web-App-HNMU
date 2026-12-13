using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.Tests;

public class GradingWorkflowTests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task Submit_ValidQuestion_CreatesPendingSubmissionAndEnqueues()
    {
        await using var db = CreateInMemoryDb();
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "Toán 12", Content = "1+1=?", Type = QuestionType.MultipleChoice, MaxScore = 2m, CorrectOption = "A" });
        await db.SaveChangesAsync();

        var queue = new SubmissionQueue();
        var controller = new SubmissionsController(db, queue);

        var result = await controller.Submit(
            new SubmissionsController.CreateSubmissionRequest(1, 100, null, null, "A"),
            CancellationToken.None);

        var accepted = Assert.IsType<AcceptedResult>(result);
        var saved = await db.Submissions.SingleAsync();
        Assert.Equal(SubmissionStatus.Pending, saved.Status);
        Assert.Equal(100, saved.StudentId);
    }

    [Fact]
    public async Task TeacherApprove_ValidScore_MarksCompletedAndApproved()
    {
        await using var db = CreateInMemoryDb();
        var q = new Question { Id = 1, ExamId = 1, Title = "Văn 12", Content = "Phân tích...", Type = QuestionType.Essay, MaxScore = 10m };
        var s = new Submission { Id = 10, QuestionId = 1, Question = q, StudentId = 100, Status = SubmissionStatus.AiGradedPendingReview, Score = 7.5m };
        db.Questions.Add(q);
        db.Submissions.Add(s);
        await db.SaveChangesAsync();

        var controller = new TeacherReviewController(db);
        var result = await controller.ApproveScore(10, new TeacherReviewController.ApproveScoreRequest(8.5m), CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var updated = await db.Submissions.FindAsync(10);
        Assert.NotNull(updated);
        Assert.True(updated.IsApprovedByTeacher);
        Assert.Equal(8.5m, updated.Score);
        Assert.Equal(SubmissionStatus.Completed, updated.Status);
    }

    [Fact]
    public async Task TeacherApprove_ScoreExceedsMax_ReturnsBadRequest()
    {
        await using var db = CreateInMemoryDb();
        var q = new Question { Id = 1, ExamId = 1, Title = "Văn 12", Content = "Phân tích...", Type = QuestionType.Essay, MaxScore = 10m };
        var s = new Submission { Id = 10, QuestionId = 1, Question = q, StudentId = 100, Status = SubmissionStatus.AiGradedPendingReview, Score = 7.5m };
        db.Questions.Add(q);
        db.Submissions.Add(s);
        await db.SaveChangesAsync();

        var controller = new TeacherReviewController(db);
        var result = await controller.ApproveScore(10, new TeacherReviewController.ApproveScoreRequest(11m), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }
}

