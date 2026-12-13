using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.Tests;

public class DataScopeTests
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
    public async Task Student_CannotViewOtherStudentSubmission()
    {
        await using var db = CreateDb();
        db.Questions.Add(new Question { Id = 1, Title = "Q1", Type = QuestionType.Code });
        db.Submissions.Add(new Submission { Id = 1, QuestionId = 1, StudentId = 100, Status = SubmissionStatus.Accepted });
        await db.SaveChangesAsync();

        var ctrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(200, "Student") };
        var res = await ctrl.GetById(1, CancellationToken.None);

        Assert.IsType<ForbidResult>(res);
    }

    [Fact]
    public async Task Student_CannotTakeUnopenedExam()
    {
        await using var db = CreateDb();
        db.Exams.Add(new Exam
        {
            Id = 1, Title = "Future Exam", CreatedById = 1,
            StartTime = DateTime.UtcNow.AddDays(1),
            EndTime = DateTime.UtcNow.AddDays(2)
        });
        await db.SaveChangesAsync();

        var ctrl = new ExamsController(db) { ControllerContext = FakeUser(10, "Student") };
        var res = await ctrl.GetExamForStudent(1, CancellationToken.None);

        Assert.IsType<ForbidResult>(res);
    }

    [Fact]
    public async Task TeachingAssistant_CanAccessInvitedClass_ForbiddenOnOtherClass()
    {
        await using var db = CreateDb();
        db.Classrooms.AddRange(
            new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "Lớp 1", TeacherId = 1 },
            new Classroom { Id = 2, Code = "C2", JoinCode = "BBB222", Name = "Lớp 2", TeacherId = 1 }
        );
        db.ClassroomAssistants.Add(new ClassroomAssistant { ClassroomId = 1, UserId = 50 });
        await db.SaveChangesAsync();

        var ctrl = new ClassroomsController(db) { ControllerContext = FakeUser(50, "TeachingAssistant") };
        Assert.IsType<OkObjectResult>(await ctrl.GetStudents(1, CancellationToken.None));
        Assert.IsType<ForbidResult>(await ctrl.GetStudents(2, CancellationToken.None));
    }

    [Fact]
    public async Task Teacher_CannotManageAnotherTeachersClassroom()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "Lớp GV 1", TeacherId = 1 });
        await db.SaveChangesAsync();

        var ctrl = new ClassroomsController(db) { ControllerContext = FakeUser(2, "Teacher") };
        Assert.IsType<ForbidResult>(await ctrl.GetStudents(1, CancellationToken.None));
    }

    [Fact]
    public async Task Student_NotApprovedInClass_CannotSubmitToClassExam()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "Lớp 1", TeacherId = 1 });
        db.Exams.Add(new Exam { Id = 1, Title = "Exam 1", ClassroomId = 1, CreatedById = 1 });
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "Q1", Type = QuestionType.Code, AllowedLanguages = "cpp" });
        await db.SaveChangesAsync();

        var ctrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(99, "Student") };
        var res = await ctrl.Submit(new SubmissionsController.CreateSubmissionRequest(1, 99, "cpp", "int main(){}", null), CancellationToken.None);
        Assert.IsType<ForbidResult>(res);
    }

    [Fact]
    public async Task Student_CannotSeeScoreBeforeExamPublished()
    {
        await using var db = CreateDb();
        db.Exams.Add(new Exam { Id = 1, Title = "Final", IsPractice = false, IsScorePublished = false, CreatedById = 1 });
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "Q1", Type = QuestionType.Code });
        db.Submissions.Add(new Submission { Id = 10, QuestionId = 1, StudentId = 50, Status = SubmissionStatus.Accepted, Score = 10m });
        await db.SaveChangesAsync();

        var ctrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(50, "Student") };
        var ok = Assert.IsType<OkObjectResult>(await ctrl.GetById(10, CancellationToken.None));
        var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ok.Value)).RootElement;
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.GetProperty("Score").ValueKind);
    }

    [Fact]
    public async Task Student_Exceeding5ProctorViolations_CannotSubmit()
    {
        await using var db = CreateDb();
        db.Exams.Add(new Exam { Id = 1, Title = "Final", IsPractice = false, CreatedById = 1 });
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "Q1", Type = QuestionType.Code, AllowedLanguages = "cpp" });
        for (var i = 1; i <= 5; i++)
            db.ProctorLogs.Add(new ProctorLog { Id = i, ExamId = 1, StudentId = 77, EventType = "TabSwitch" });
        await db.SaveChangesAsync();

        var ctrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(77, "Student") };
        var res = await ctrl.Submit(new SubmissionsController.CreateSubmissionRequest(1, 77, "cpp", "int main(){}", null), CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(res);
    }
}

