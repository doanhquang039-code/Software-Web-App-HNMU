using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class DashboardController : ControllerBase
{
    private readonly AppDbContext _db;
    public DashboardController(AppDbContext db) => _db = db;

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == uid)
            .Select(u => new { u.Id, u.Username, u.FullName, u.Email, Role = u.Role.ToString() })
            .FirstOrDefaultAsync(ct);

        if (user is null) return NotFound();

        var isStaff = user.Role is "Teacher" or "TeachingAssistant" or "Admin";
        var classroomCount = user.Role switch
        {
            "Admin" => await _db.Classrooms.CountAsync(ct),
            "Teacher" => await _db.Classrooms.CountAsync(c => c.TeacherId == uid, ct),
            "TeachingAssistant" => await _db.ClassroomAssistants.CountAsync(ca => ca.UserId == uid, ct),
            _ => await _db.ClassroomStudents.CountAsync(cs => cs.StudentId == uid, ct)
        };

        var now = DateTime.UtcNow;
        var openExamCount = user.Role switch
        {
            "Admin" => await _db.Exams.CountAsync(e => e.StartTime <= now && e.EndTime >= now, ct),
            "Teacher" => await _db.Exams.CountAsync(
                e => e.StartTime <= now && e.EndTime >= now
                    && (e.CreatedById == uid || (e.ClassroomId.HasValue && e.Classroom!.TeacherId == uid)), ct),
            "TeachingAssistant" => await _db.Exams.CountAsync(
                e => e.StartTime <= now && e.EndTime >= now
                    && e.ClassroomId.HasValue && e.Classroom!.Assistants.Any(a => a.UserId == uid), ct),
            _ => await _db.Exams.CountAsync(
                e => e.StartTime <= now && e.EndTime >= now
                    && ((e.ClassroomId == null && (!e.IsPractice || e.CreatedById == uid))
                        || (e.ClassroomId.HasValue && _db.ClassroomStudents.Any(cs => cs.ClassroomId == e.ClassroomId.Value && cs.StudentId == uid && cs.Status == EnrollmentStatus.Approved))), ct)
        };

        var bankCount = await _db.Questions.CountAsync(q => q.IsInBank, ct);
        IQueryable<Submission> visibleSubs = user.Role switch
        {
            "Admin" => _db.Submissions,
            "Teacher" => _db.Submissions.Where(s =>
                (s.Question.Exam != null && (s.Question.Exam.CreatedById == uid || (s.Question.Exam.Classroom != null && s.Question.Exam.Classroom.TeacherId == uid)))
                || (s.Assignment != null && (s.Assignment.CreatedById == uid || s.Assignment.Classroom.TeacherId == uid))),
            "TeachingAssistant" => _db.Submissions.Where(s =>
                (s.Question.Exam != null && s.Question.Exam.Classroom != null && s.Question.Exam.Classroom.Assistants.Any(a => a.UserId == uid))
                || (s.Assignment != null && s.Assignment.Classroom.Assistants.Any(a => a.UserId == uid))),
            _ => _db.Submissions.Where(s => s.StudentId == uid)
        };
        var submissionCount = await visibleSubs.CountAsync(ct);
        var acceptedCount = await visibleSubs.CountAsync(s => s.Status == SubmissionStatus.Accepted, ct);

        // Các ngày trong tháng hiện tại đã có bài nộp Accepted (cho Daily Streak Calendar)
        var monthStart = new DateTime(now.Year, now.Month, 1);
        var activeDays = await _db.Submissions.AsNoTracking()
            .Where(s => s.StudentId == uid && s.Status == SubmissionStatus.Accepted && s.SubmittedAt >= monthStart)
            .Select(s => s.SubmittedAt.Day)
            .Distinct()
            .ToListAsync(ct);

        // Thống kê chủ đề nổi bật (Trending Topics / Tags)
        var allTags = await _db.Questions.AsNoTracking()
            .Where(q => q.IsInBank && q.Tags != null)
            .Select(q => q.Tags!)
            .ToListAsync(ct);

        var trendingTopics = allTags
            .SelectMany(t => t.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .Select(g => new { Topic = g.Key, QuestionCount = g.Count() })
            .OrderByDescending(x => x.QuestionCount)
            .Take(8)
            .ToList();

        return Ok(new
        {
            User = user,
            Stats = new
            {
                ClassroomCount = classroomCount,
                OpenExamCount = openExamCount,
                BankCount = bankCount,
                SubmissionCount = submissionCount,
                AcceptedCount = acceptedCount
            },
            ActiveDays = activeDays,
            TrendingTopics = trendingTopics
        });
    }
}

