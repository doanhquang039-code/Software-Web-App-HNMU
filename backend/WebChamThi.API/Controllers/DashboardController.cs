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

        var isTeacherOrAdmin = user.Role is "Teacher" or "Admin";
        var classroomCount = isTeacherOrAdmin
            ? await _db.Classrooms.CountAsync(c => user.Role == "Admin" || c.TeacherId == uid, ct)
            : await _db.ClassroomStudents.CountAsync(cs => cs.StudentId == uid, ct);

        var now = DateTime.UtcNow;
        var openExamCount = await _db.Exams.CountAsync(e => e.StartTime <= now && e.EndTime >= now, ct);
        var bankCount = await _db.Questions.CountAsync(q => q.IsInBank, ct);
        var submissionCount = isTeacherOrAdmin
            ? await _db.Submissions.CountAsync(ct)
            : await _db.Submissions.CountAsync(s => s.StudentId == uid, ct);
        var acceptedCount = isTeacherOrAdmin
            ? await _db.Submissions.CountAsync(s => s.Status == SubmissionStatus.Accepted, ct)
            : await _db.Submissions.CountAsync(s => s.StudentId == uid && s.Status == SubmissionStatus.Accepted, ct);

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
            }
        });
    }
}

