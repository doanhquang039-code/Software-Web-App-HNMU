using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.Tests;

public class AssignmentTests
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
    public async Task Gradebook_UsesBestSubmissionAndWeightedTotal()
    {
        await using var db = CreateDb();
        db.Users.AddRange(
            new User { Id = 1, Username = "teacher", Role = UserRole.Teacher },
            new User { Id = 20, Username = "student", Role = UserRole.Student });
        db.Classrooms.Add(new Classroom
        {
            Id = 1,
            Code = "C1",
            JoinCode = "ABC123",
            Name = "Lớp 1",
            TeacherId = 1
        });
        db.ClassroomStudents.Add(new ClassroomStudent
        {
            ClassroomId = 1,
            StudentId = 20,
            Status = EnrollmentStatus.Approved
        });
        db.Questions.AddRange(
            new Question { Id = 10, Title = "Q1", Type = QuestionType.Code, IsInBank = true, MaxScore = 10m },
            new Question { Id = 11, Title = "Q2", Type = QuestionType.Code, IsInBank = true, MaxScore = 10m });
        db.Assignments.Add(new Assignment
        {
            Id = 5,
            Title = "Lab 1",
            ClassroomId = 1,
            CreatedById = 1,
            OpensAt = DateTime.UtcNow.AddDays(-1),
            DueAt = DateTime.UtcNow.AddDays(1)
        });
        db.AssignmentQuestions.AddRange(
            new AssignmentQuestion { AssignmentId = 5, QuestionId = 10, OrderIndex = 1, Weight = 1m },
            new AssignmentQuestion { AssignmentId = 5, QuestionId = 11, OrderIndex = 2, Weight = 2m });
        db.Submissions.AddRange(
            new Submission { Id = 1, AssignmentId = 5, QuestionId = 10, StudentId = 20, Score = 4m, SubmittedAt = DateTime.UtcNow.AddMinutes(-10) },
            new Submission { Id = 2, AssignmentId = 5, QuestionId = 10, StudentId = 20, Score = 8m, SubmittedAt = DateTime.UtcNow.AddMinutes(-5) },
            new Submission { Id = 3, AssignmentId = 5, QuestionId = 11, StudentId = 20, Score = 7m, SubmittedAt = DateTime.UtcNow.AddMinutes(-2) });
        await db.SaveChangesAsync();

        var controller = new AssignmentsController(db)
        {
            ControllerContext = FakeUser(1, "Teacher")
        };
        var response = Assert.IsType<OkObjectResult>(
            await controller.GetGradebook(5, CancellationToken.None));
        var gradebook = Assert.IsType<AssignmentsController.GradebookResult>(response.Value);
        var student = Assert.Single(gradebook.Students);

        Assert.Equal(22m, student.TotalScore);
        Assert.Equal(30m, student.MaxScore);
        Assert.Equal(8m, student.Cells.Single(c => c.QuestionId == 10).BestScore);
        Assert.Equal(2, student.Cells.Single(c => c.QuestionId == 10).Attempts);
    }

    [Fact]
    public async Task LateAssignmentSubmission_MarksLateAndPenalty()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom
        {
            Id = 1,
            Code = "C1",
            JoinCode = "ABC123",
            Name = "Lớp 1",
            TeacherId = 1
        });
        db.ClassroomStudents.Add(new ClassroomStudent
        {
            ClassroomId = 1,
            StudentId = 20,
            Status = EnrollmentStatus.Approved
        });
        db.Questions.Add(new Question
        {
            Id = 10,
            Title = "Q1",
            Type = QuestionType.Code,
            AllowedLanguages = "cpp",
            IsInBank = true
        });
        db.Assignments.Add(new Assignment
        {
            Id = 5,
            Title = "Lab 1",
            ClassroomId = 1,
            CreatedById = 1,
            OpensAt = DateTime.UtcNow.AddHours(-3),
            DueAt = DateTime.UtcNow.AddHours(-1),
            LateDueAt = DateTime.UtcNow.AddHours(1),
            LatePenaltyPercent = 20m,
            IsPublished = true
        });
        db.AssignmentQuestions.Add(new AssignmentQuestion
        {
            AssignmentId = 5,
            QuestionId = 10,
            OrderIndex = 1,
            Weight = 1m
        });
        await db.SaveChangesAsync();

        var controller = new SubmissionsController(db, new SubmissionQueue())
        {
            ControllerContext = FakeUser(20, "Student")
        };
        var response = await controller.Submit(
            new SubmissionsController.CreateSubmissionRequest(
                10, 20, "cpp", "int main() {}", null, 5),
            CancellationToken.None);

        Assert.IsType<AcceptedResult>(response);
        var submission = await db.Submissions.SingleAsync();
        Assert.True(submission.IsLate);
        Assert.Equal(20m, submission.LatePenaltyPercent);
    }

    [Fact]
    public async Task ExportGradebook_EscapesQuotesAndNeutralizesCsvFormulas()
    {
        await using var db = CreateDb();
        db.Users.AddRange(
            new User { Id = 1, Username = "teacher", Role = UserRole.Teacher },
            new User { Id = 20, Username = "=CMD|' /C calc'!A0", FullName = "@Evil \"Name\"", Role = UserRole.Student });
        db.Classrooms.Add(new Classroom
        {
            Id = 1,
            Code = "C1",
            JoinCode = "ABC123",
            Name = "Lớp 1",
            TeacherId = 1
        });
        db.ClassroomStudents.Add(new ClassroomStudent
        {
            ClassroomId = 1,
            StudentId = 20,
            Status = EnrollmentStatus.Approved
        });
        db.Questions.Add(new Question
        {
            Id = 10,
            Title = "+SUM(1,1)",
            Type = QuestionType.Code,
            IsInBank = true,
            MaxScore = 10m
        });
        db.Assignments.Add(new Assignment
        {
            Id = 5,
            Title = "Lab 1",
            ClassroomId = 1,
            CreatedById = 1,
            OpensAt = DateTime.UtcNow.AddDays(-1),
            DueAt = DateTime.UtcNow.AddDays(1)
        });
        db.AssignmentQuestions.Add(new AssignmentQuestion
        {
            AssignmentId = 5,
            QuestionId = 10,
            OrderIndex = 1,
            Weight = 1m
        });
        await db.SaveChangesAsync();

        var controller = new AssignmentsController(db)
        {
            ControllerContext = FakeUser(1, "Teacher")
        };
        var file = Assert.IsType<FileContentResult>(
            await controller.ExportGradebook(5, CancellationToken.None));
        var csv = System.Text.Encoding.UTF8.GetString(file.FileContents);

        Assert.Contains("StudentId,Username,FullName,\"'+SUM(1,1)\",TotalScore,MaxScore", csv);
        Assert.Contains("20,\"'=CMD|' /C calc'!A0\",\"'@Evil \"\"Name\"\"\"", csv);
        Assert.DoesNotContain("\"\"'+SUM(1,1)\"\"", csv);
    }
}
