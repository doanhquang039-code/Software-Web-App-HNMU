using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.Tests;

public class ExamVariantTests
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
    public async Task GenerateVariants_EnoughBankQuestions_CreatesDistinctVariants()
    {
        await using var db = CreateDb();
        db.Exams.Add(new Exam { Id = 1, Title = "Thi giữa kỳ CTDL", CreatedById = 1 });
        db.Questions.AddRange(
            new Question { Id = 1, Title = "Easy 1", Type = QuestionType.Code, Difficulty = QuestionDifficulty.Easy, IsInBank = true },
            new Question { Id = 2, Title = "Easy 2", Type = QuestionType.Code, Difficulty = QuestionDifficulty.Easy, IsInBank = true },
            new Question { Id = 3, Title = "Med 1", Type = QuestionType.Code, Difficulty = QuestionDifficulty.Medium, IsInBank = true }
        );
        await db.SaveChangesAsync();

        var controller = new ExamsController(db) { ControllerContext = FakeUser(1, "Teacher") };
        var result = await controller.GenerateVariants(1, new GenerateVariantsRequest(VariantCount: 3, EasyCount: 1, MediumCount: 1, HardCount: 0), CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var variants = await db.ExamVariants.Include(v => v.VariantQuestions).ToListAsync();
        Assert.Equal(3, variants.Count);
        Assert.All(variants, v => Assert.Equal(2, v.VariantQuestions.Count));
    }

    [Fact]
    public async Task Classroom_TeacherCreatesAndStudentJoins_RequiresApproval()
    {
        await using var db = CreateDb();
        var teacherCtrl = new ClassroomsController(db) { ControllerContext = FakeUser(1, "Teacher") };
        await teacherCtrl.Create(new ClassroomsController.CreateClassroomRequest("IT101", "Lập trình C++"), CancellationToken.None);

        var classroom = await db.Classrooms.SingleAsync();
        var studentCtrl = new ClassroomsController(db) { ControllerContext = FakeUser(20, "Student") };
        var joinRes = await studentCtrl.Join(new ClassroomsController.JoinClassroomRequest(classroom.JoinCode), CancellationToken.None);

        Assert.IsType<OkObjectResult>(joinRes);
        var enrollment = await db.ClassroomStudents.SingleAsync(cs => cs.ClassroomId == classroom.Id && cs.StudentId == 20);
        Assert.Equal(EnrollmentStatus.Pending, enrollment.Status);

        await teacherCtrl.ApproveStudent(classroom.Id, 20, CancellationToken.None);
        await db.Entry(enrollment).ReloadAsync();
        Assert.Equal(EnrollmentStatus.Approved, enrollment.Status);
    }
}

