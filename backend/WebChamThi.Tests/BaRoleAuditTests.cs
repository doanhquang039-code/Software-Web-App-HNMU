using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.Tests;

public class BaRoleAuditTests
{
    private static AppDbContext CreateDb()
        => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static ControllerContext FakeUser(int id, string role) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                new Claim(ClaimTypes.Role, role)
            }, "TestAuth"))
        }
    };

    [Fact]
    public async Task Submissions_MyHistory_AndRoadmap_HideUnpublishedExamScores_AndBlockCrossTeacher()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "L1", TeacherId = 1 });
        db.Exams.Add(new Exam
        {
            Id = 1, Title = "Midterm", ClassroomId = 1, CreatedById = 1,
            IsPractice = false, IsScorePublished = false,
            StartTime = DateTime.UtcNow.AddHours(-1), EndTime = DateTime.UtcNow.AddHours(1)
        });
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "Q1", Type = QuestionType.Code, MaxScore = 10m });
        db.Submissions.Add(new Submission
        {
            Id = 10, QuestionId = 1, StudentId = 20, Status = SubmissionStatus.Accepted,
            Score = 9.5m, SubmittedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var subCtrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(20, "Student") };
        var myRes = Assert.IsType<OkObjectResult>(await subCtrl.GetMySubmissions(CancellationToken.None));
        var myArr = JsonDocument.Parse(JsonSerializer.Serialize(myRes.Value)).RootElement;
        Assert.Equal("Submitted", myArr[0].GetProperty("Status").GetString());
        Assert.Equal(JsonValueKind.Null, myArr[0].GetProperty("Score").ValueKind);

        var t2Ctrl = new SubmissionsController(db, new SubmissionQueue()) { ControllerContext = FakeUser(2, "Teacher") };
        Assert.IsType<ForbidResult>(await t2Ctrl.GetById(10, CancellationToken.None));
        Assert.IsType<ForbidResult>(await t2Ctrl.GetDetails(10, CancellationToken.None));

        var roadCtrl = new RoadmapController(db) { ControllerContext = FakeUser(20, "Student") };
        var roadRes = Assert.IsType<OkObjectResult>(await roadCtrl.GetMyRoadmap("pass", CancellationToken.None));
        var roadDoc = JsonDocument.Parse(JsonSerializer.Serialize(roadRes.Value)).RootElement;
        Assert.Equal(0, roadDoc.GetProperty("RecentAssessments").GetArrayLength());
    }

    [Fact]
    public async Task Exams_GetResults_IncludesSubmissionsFromBankVariantQuestions()
    {
        await using var db = CreateDb();
        db.Users.Add(new User { Id = 20, Username = "sv", FullName = "SV A", Role = UserRole.Student });
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "L1", TeacherId = 1 });
        db.Exams.Add(new Exam
        {
            Id = 5, Title = "Variant Exam", ClassroomId = 1, CreatedById = 1,
            IsPractice = false, StartTime = DateTime.UtcNow.AddHours(-1), EndTime = DateTime.UtcNow.AddHours(1)
        });
        db.Questions.Add(new Question { Id = 100, ExamId = null, IsInBank = true, Title = "Bank Q", Type = QuestionType.Code });
        db.ExamVariants.Add(new ExamVariant { Id = 1, ExamId = 5, VariantCode = "101" });
        db.ExamVariantQuestions.Add(new ExamVariantQuestion { ExamVariantId = 1, QuestionId = 100, OrderIndex = 1 });
        db.Submissions.Add(new Submission
        {
            Id = 1, QuestionId = 100, StudentId = 20, AssignmentId = null,
            Status = SubmissionStatus.Accepted, Score = 10m, SubmittedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var ctrl = new ExamsController(db) { ControllerContext = FakeUser(1, "Teacher") };
        var res = Assert.IsType<OkObjectResult>(await ctrl.GetResults(5, CancellationToken.None));
        var arr = JsonDocument.Parse(JsonSerializer.Serialize(res.Value)).RootElement;
        Assert.Equal(1, arr.GetArrayLength());
        Assert.Equal("Bank Q", arr[0].GetProperty("QuestionTitle").GetString());
    }

    [Fact]
    public async Task Exams_LogProctorEvent_RejectsUnknownExamAndUnapprovedStudent()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "L1", TeacherId = 1 });
        db.Exams.Add(new Exam { Id = 1, Title = "Class Exam", ClassroomId = 1, CreatedById = 1, IsPractice = false });
        await db.SaveChangesAsync();

        var ctrl = new ExamsController(db) { ControllerContext = FakeUser(99, "Student") };
        Assert.IsType<NotFoundObjectResult>(await ctrl.LogProctorEvent(999, new ExamsController.ProctorEventRequest("TabSwitch"), CancellationToken.None));
        Assert.IsType<ForbidResult>(await ctrl.LogProctorEvent(1, new ExamsController.ProctorEventRequest("TabSwitch"), CancellationToken.None));
    }

    [Fact]
    public async Task Dashboard_ScopesStatsPerTeacher_AndReviewRejectsNonEssay()
    {
        await using var db = CreateDb();
        db.Users.AddRange(
            new User { Id = 1, Username = "t1", Role = UserRole.Teacher },
            new User { Id = 2, Username = "t2", Role = UserRole.Teacher });
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "L1", TeacherId = 1 });
        db.Exams.Add(new Exam
        {
            Id = 1, Title = "T1 Exam", ClassroomId = 1, CreatedById = 1,
            StartTime = DateTime.UtcNow.AddHours(-1), EndTime = DateTime.UtcNow.AddHours(1)
        });
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "CodeQ", Type = QuestionType.Code });
        db.Submissions.Add(new Submission { Id = 1, QuestionId = 1, StudentId = 10, Status = SubmissionStatus.Accepted });
        await db.SaveChangesAsync();

        var t2Dash = Assert.IsType<OkObjectResult>(await new DashboardController(db) { ControllerContext = FakeUser(2, "Teacher") }.GetSummary(CancellationToken.None));
        var doc = JsonDocument.Parse(JsonSerializer.Serialize(t2Dash.Value)).RootElement;
        Assert.Equal(0, doc.GetProperty("Stats").GetProperty("OpenExamCount").GetInt32());
        Assert.Equal(0, doc.GetProperty("Stats").GetProperty("SubmissionCount").GetInt32());

        var reviewCtrl = new TeacherReviewController(db) { ControllerContext = FakeUser(1, "Teacher") };
        Assert.IsType<BadRequestObjectResult>(await reviewCtrl.ApproveScore(1, new TeacherReviewController.ApproveScoreRequest(8m), CancellationToken.None));
    }

    [Fact]
    public async Task Auth_RegisterValidatesInputs_AndImportPromotesPendingStudent()
    {
        await using var db = CreateDb();
        db.Users.Add(new User { Id = 50, Username = "pending_sv", Email = "p@test.edu.vn", Role = UserRole.Student });
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", JoinCode = "AAA111", Name = "L1", TeacherId = 1 });
        db.ClassroomStudents.Add(new ClassroomStudent { ClassroomId = 1, StudentId = 50, Status = EnrollmentStatus.Pending });
        await db.SaveChangesAsync();

        var jwt = new JwtTokenService(new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = "TEST_KEY_AT_LEAST_32_CHARS_LONG_2026" })
            .Build());
        var authCtrl = new AuthController(db, jwt);
        Assert.IsType<BadRequestObjectResult>(await authCtrl.Register(new AuthController.RegisterRequest("a", "N", "bad", "123"), CancellationToken.None));

        var clsCtrl = new ClassroomsController(db) { ControllerContext = FakeUser(1, "Teacher") };
        var imp = Assert.IsType<OkObjectResult>(await clsCtrl.ImportStudents(1, new ClassroomsController.ImportStudentsRequest(new List<string> { "pending_sv" }), CancellationToken.None));
        var impDoc = JsonDocument.Parse(JsonSerializer.Serialize(imp.Value)).RootElement;
        Assert.Equal(1, impDoc.GetProperty("ApprovedPendingCount").GetInt32());
        Assert.Equal(EnrollmentStatus.Approved, (await db.ClassroomStudents.SingleAsync()).Status);
    }
}
