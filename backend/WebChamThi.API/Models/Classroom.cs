namespace WebChamThi.API.Models;

public class Classroom
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;      // VD: CS101-K20
    public string JoinCode { get; set; } = string.Empty;  // Mã 6 ký tự cho SV tự vào lớp
    public string Name { get; set; } = string.Empty;      // VD: Cấu trúc dữ liệu & Giải thuật - Nhóm 1
    public int TeacherId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User Teacher { get; set; } = null!;
    public ICollection<ClassroomStudent> Students { get; set; } = new List<ClassroomStudent>();
    public ICollection<ClassroomAssistant> Assistants { get; set; } = new List<ClassroomAssistant>();
    public ICollection<Exam> Exams { get; set; } = new List<Exam>();
}

public class ClassroomAssistant
{
    public int ClassroomId { get; set; }
    public int UserId { get; set; }
    public DateTime InvitedAt { get; set; } = DateTime.UtcNow;

    public Classroom Classroom { get; set; } = null!;
    public User User { get; set; } = null!;
}

public enum EnrollmentStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public class ClassroomStudent
{
    public int ClassroomId { get; set; }
    public int StudentId { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Pending;
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;

    public Classroom Classroom { get; set; } = null!;
    public User Student { get; set; } = null!;
}

