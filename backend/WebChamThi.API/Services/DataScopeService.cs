using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Services;

public class DataScopeService
{
    private readonly AppDbContext _db;
    public DataScopeService(AppDbContext db) => _db = db;

    // Kiểm tra quyền quản lý lớp (Admin: tất cả | Teacher: lớp mình dạy | TA: lớp được mời)
    public async Task<bool> CanManageClassroomAsync(int userId, string? role, int classroomId, CancellationToken ct = default)
    {
        if (role == "Admin") return true;
        if (role == "Teacher")
            return await _db.Classrooms.AnyAsync(c => c.Id == classroomId && c.TeacherId == userId, ct);
        if (role == "TeachingAssistant")
            return await _db.ClassroomAssistants.AnyAsync(ca => ca.ClassroomId == classroomId && ca.UserId == userId, ct);
        return false;
    }

    // Kiểm tra quyền quản lý kỳ thi
    public async Task<bool> CanManageExamAsync(int userId, string? role, int examId, CancellationToken ct = default)
    {
        if (role == "Admin") return true;
        var exam = await _db.Exams.AsNoTracking()
            .Where(e => e.Id == examId)
            .Select(e => new { e.CreatedById, e.ClassroomId, TeacherId = e.Classroom != null ? (int?)e.Classroom.TeacherId : null })
            .FirstOrDefaultAsync(ct);

        if (exam is null) return false;
        if (role == "Teacher")
            return exam.CreatedById == userId || exam.TeacherId == userId;
        if (role == "TeachingAssistant" && exam.ClassroomId.HasValue)
            return await _db.ClassroomAssistants.AnyAsync(ca => ca.ClassroomId == exam.ClassroomId.Value && ca.UserId == userId, ct);
        return false;
    }

    public async Task<bool> CanManageAssignmentAsync(int userId, string? role, int assignmentId, CancellationToken ct = default)
    {
        if (role == "Admin") return true;
        var assignment = await _db.Assignments.AsNoTracking()
            .Where(a => a.Id == assignmentId)
            .Select(a => new
            {
                a.CreatedById,
                a.ClassroomId,
                TeacherId = a.Classroom.TeacherId
            })
            .FirstOrDefaultAsync(ct);

        if (assignment is null) return false;
        if (role == "Teacher")
            return assignment.CreatedById == userId || assignment.TeacherId == userId;
        if (role == "TeachingAssistant")
            return await _db.ClassroomAssistants.AnyAsync(
                ca => ca.ClassroomId == assignment.ClassroomId && ca.UserId == userId, ct);
        return false;
    }
}

