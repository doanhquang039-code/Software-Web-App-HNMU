using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Controllers;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.Tests;

public class TeacherInspectionAndLanguageTests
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
    public void DockerCodeRunner_ResolveLanguage_SupportsCppPythonJavaAndJavaScript()
    {
        var cpp = DockerCodeRunner.ResolveLanguage("c++");
        Assert.Equal("cpp", cpp.CanonicalLanguage);
        Assert.Equal("main.cpp", cpp.FileName);
        Assert.Equal("sandbox-cpp", cpp.Image);

        var py = DockerCodeRunner.ResolveLanguage("py");
        Assert.Equal("python", py.CanonicalLanguage);
        Assert.Equal("main.py", py.FileName);
        Assert.Equal("sandbox-python", py.Image);

        var java = DockerCodeRunner.ResolveLanguage("java");
        Assert.Equal("java", java.CanonicalLanguage);
        Assert.Equal("Main.java", java.FileName);
        Assert.Equal("sandbox-java", java.Image);
        Assert.Contains("javac", java.CompileCommand);
        Assert.Contains("-cp /sandbox Main", java.BuildRunCommand(256));

        var js = DockerCodeRunner.ResolveLanguage("javascript");
        Assert.Equal("javascript", js.CanonicalLanguage);
        Assert.Equal("main.js", js.FileName);
        Assert.Equal("sandbox-node", js.Image);
        Assert.Null(js.CompileCommand);
        Assert.Contains("node", js.BuildRunCommand(256));

        Assert.Throws<NotSupportedException>(() => DockerCodeRunner.ResolveLanguage("ruby"));
    }

    [Fact]
    public async Task TeacherGrading_GetSubmissionDetail_ReturnsSourceAndAiWarnings_EnforcesScope()
    {
        await using var db = CreateDb();
        db.Users.AddRange(
            new User { Id = 1, Username = "gv1", FullName = "Giang Vien 1", Role = UserRole.Teacher },
            new User { Id = 2, Username = "ta1", FullName = "Tro Giang 1", Role = UserRole.TeachingAssistant },
            new User { Id = 3, Username = "ta2", FullName = "Tro Giang Khac", Role = UserRole.TeachingAssistant },
            new User { Id = 10, Username = "sv1", FullName = "Sinh Vien 1", Role = UserRole.Student }
        );
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", Name = "Lop 1", JoinCode = "C1JOIN", TeacherId = 1 });
        db.ClassroomAssistants.Add(new ClassroomAssistant { ClassroomId = 1, UserId = 2 });
        db.Exams.Add(new Exam { Id = 1, Title = "Thi GK", ClassroomId = 1, CreatedById = 1, IsPractice = false });
        db.Questions.Add(new Question { Id = 5, ExamId = 1, Title = "Bai 1", Content = "Sum", Type = QuestionType.Code, MaxScore = 10m });
        db.Submissions.Add(new Submission
        {
            Id = 50,
            QuestionId = 5,
            StudentId = 10,
            Language = "java",
            SourceCode = "public class Main { public static void main(String[] a){} }",
            Status = SubmissionStatus.Accepted,
            Score = 10m
        });
        db.ProctorLogs.AddRange(
            new ProctorLog { Id = 1, ExamId = 1, StudentId = 10, EventType = "TabSwitch", Details = "Chuyen tab" },
            new ProctorLog { Id = 2, ExamId = 1, StudentId = 10, EventType = "AiCodeSuspicion", Details = "[85% - High] Câu #5: Chèn code hàng loạt" }
        );
        await db.SaveChangesAsync();

        var teacherCtrl = new TeacherGradingController(db, new SubmissionQueue(), new PlagiarismService()) { ControllerContext = FakeUser(1, "Teacher") };
        var okRes = await teacherCtrl.GetSubmissionDetail(50, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(okRes);
        var json = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value)).RootElement;
        Assert.Equal("java", json.GetProperty("Language").GetString());
        Assert.Contains("public class Main", json.GetProperty("SourceCode").GetString());
        Assert.Equal(1, json.GetProperty("ProctorViolationCount").GetInt32());
        Assert.Equal(1, json.GetProperty("AiWarnings").GetArrayLength());

        // TA được mời vào lớp được phép xem bài
        var invitedTaCtrl = new TeacherGradingController(db, new SubmissionQueue(), new PlagiarismService()) { ControllerContext = FakeUser(2, "TeachingAssistant") };
        Assert.IsType<OkObjectResult>(await invitedTaCtrl.GetSubmissionDetail(50, CancellationToken.None));

        // TA không được mời bị chặn
        var otherTaCtrl = new TeacherGradingController(db, new SubmissionQueue(), new PlagiarismService()) { ControllerContext = FakeUser(3, "TeachingAssistant") };
        Assert.IsType<ForbidResult>(await otherTaCtrl.GetSubmissionDetail(50, CancellationToken.None));
    }

    [Fact]
    public async Task TeacherGrading_ComparePlagiarismPair_ReturnsBothCodesAndSimilarity()
    {
        await using var db = CreateDb();
        db.Users.AddRange(
            new User { Id = 1, Username = "gv1", FullName = "GV", Role = UserRole.Teacher },
            new User { Id = 10, Username = "sv1", FullName = "SV A", Role = UserRole.Student },
            new User { Id = 11, Username = "sv2", FullName = "SV B", Role = UserRole.Student }
        );
        db.Exams.Add(new Exam { Id = 1, Title = "Thi", CreatedById = 1 });
        db.Questions.Add(new Question { Id = 1, ExamId = 1, Title = "Two Sum", Content = "...", Type = QuestionType.Code });
        var code = "int main() { int a, b; cin >> a >> b; cout << a + b; return 0; }";
        db.Submissions.AddRange(
            new Submission { Id = 101, QuestionId = 1, StudentId = 10, Language = "cpp", SourceCode = code, Status = SubmissionStatus.Accepted, Score = 10m },
            new Submission { Id = 102, QuestionId = 1, StudentId = 11, Language = "cpp", SourceCode = "// copy\n" + code, Status = SubmissionStatus.Accepted, Score = 10m }
        );
        await db.SaveChangesAsync();

        var ctrl = new TeacherGradingController(db, new SubmissionQueue(), new PlagiarismService()) { ControllerContext = FakeUser(1, "Teacher") };
        var res = await ctrl.ComparePlagiarismPair(101, 102, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(res);
        var json = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value)).RootElement;

        Assert.Equal(100.0, json.GetProperty("SimilarityPercent").GetDouble());
        Assert.Equal("SV A", json.GetProperty("SubmissionA").GetProperty("StudentName").GetString());
        Assert.Equal("SV B", json.GetProperty("SubmissionB").GetProperty("StudentName").GetString());
        Assert.Contains("cin >> a >> b", json.GetProperty("SubmissionB").GetProperty("SourceCode").GetString());
    }

    [Fact]
    public async Task Dashboard_GetSummary_TeachingAssistantSeesAssistedClassroomCount()
    {
        await using var db = CreateDb();
        db.Users.AddRange(
            new User { Id = 1, Username = "gv1", FullName = "GV", Role = UserRole.Teacher },
            new User { Id = 2, Username = "ta1", FullName = "TA", Role = UserRole.TeachingAssistant }
        );
        db.Classrooms.AddRange(
            new Classroom { Id = 1, Code = "C1", Name = "Lop 1", JoinCode = "AAA111", TeacherId = 1 },
            new Classroom { Id = 2, Code = "C2", Name = "Lop 2", JoinCode = "BBB222", TeacherId = 1 }
        );
        db.ClassroomAssistants.Add(new ClassroomAssistant { ClassroomId = 1, UserId = 2 });
        await db.SaveChangesAsync();

        var ctrl = new DashboardController(db) { ControllerContext = FakeUser(2, "TeachingAssistant") };
        var ok = Assert.IsType<OkObjectResult>(await ctrl.GetSummary(CancellationToken.None));
        var json = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value)).RootElement;

        Assert.Equal(1, json.GetProperty("Stats").GetProperty("ClassroomCount").GetInt32());
    }

    [Fact]
    public async Task Exams_GetExamForStudent_IncludesAllowedLanguagesInVariant()
    {
        await using var db = CreateDb();
        db.Classrooms.Add(new Classroom { Id = 1, Code = "C1", Name = "Lop 1", JoinCode = "AAA111", TeacherId = 1 });
        db.ClassroomStudents.Add(new ClassroomStudent { ClassroomId = 1, StudentId = 10, Status = EnrollmentStatus.Approved });
        var q = new Question
        {
            Id = 5,
            Title = "Java Sum",
            Content = "A+B",
            Type = QuestionType.Code,
            AllowedLanguages = "cpp,python,java,javascript",
            MaxScore = 10m
        };
        var exam = new Exam
        {
            Id = 2,
            Title = "Thi Code",
            ClassroomId = 1,
            CreatedById = 1,
            StartTime = DateTime.UtcNow.AddMinutes(-10),
            EndTime = DateTime.UtcNow.AddMinutes(50),
            DurationMinutes = 60
        };
        var variant = new ExamVariant { Id = 1, ExamId = 2, VariantCode = "101" };
        variant.VariantQuestions.Add(new ExamVariantQuestion { Question = q, OrderIndex = 1 });
        exam.Variants.Add(variant);
        db.Exams.Add(exam);
        await db.SaveChangesAsync();

        var ctrl = new ExamsController(db) { ControllerContext = FakeUser(10, "Student") };
        var ok = Assert.IsType<OkObjectResult>(await ctrl.GetExamForStudent(2, CancellationToken.None));
        var json = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value)).RootElement;

        Assert.Equal("101", json.GetProperty("VariantCode").GetString());
        Assert.Equal("cpp,python,java,javascript", json.GetProperty("Questions")[0].GetProperty("AllowedLanguages").GetString());
    }
}

