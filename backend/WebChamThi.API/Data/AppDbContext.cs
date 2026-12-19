using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Models;

namespace WebChamThi.API.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<ClassroomStudent> ClassroomStudents => Set<ClassroomStudent>();
    public DbSet<ClassroomAssistant> ClassroomAssistants => Set<ClassroomAssistant>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<AssignmentQuestion> AssignmentQuestions => Set<AssignmentQuestion>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamVariant> ExamVariants => Set<ExamVariant>();
    public DbSet<ExamVariantQuestion> ExamVariantQuestions => Set<ExamVariantQuestion>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<SubmissionResult> SubmissionResults => Set<SubmissionResult>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ProctorLog> ProctorLogs => Set<ProctorLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Username).HasMaxLength(50);
            entity.Property(u => u.FullName).HasMaxLength(150);
            entity.Property(u => u.Email).HasMaxLength(150);
            entity.Property(u => u.Role).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<Subject>(entity =>
        {
            entity.HasIndex(s => s.Code).IsUnique();
            entity.Property(s => s.Code).HasMaxLength(20);
            entity.Property(s => s.Name).HasMaxLength(150);
        });

        modelBuilder.Entity<Classroom>(entity =>
        {
            entity.HasIndex(c => c.Code).IsUnique();
            entity.HasIndex(c => c.JoinCode).IsUnique();
            entity.Property(c => c.Code).HasMaxLength(30);
            entity.Property(c => c.JoinCode).HasMaxLength(12);
            entity.Property(c => c.Name).HasMaxLength(200);
            entity.HasOne(c => c.Teacher)
                  .WithMany()
                  .HasForeignKey(c => c.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClassroomStudent>(entity =>
        {
            entity.HasKey(cs => new { cs.ClassroomId, cs.StudentId });
            entity.Property(cs => cs.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasOne(cs => cs.Classroom)
                  .WithMany(c => c.Students)
                  .HasForeignKey(cs => cs.ClassroomId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(cs => cs.Student)
                  .WithMany()
                  .HasForeignKey(cs => cs.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClassroomAssistant>(entity =>
        {
            entity.HasKey(ca => new { ca.ClassroomId, ca.UserId });
            entity.HasOne(ca => ca.Classroom)
                  .WithMany(c => c.Assistants)
                  .HasForeignKey(ca => ca.ClassroomId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(ca => ca.User)
                  .WithMany()
                  .HasForeignKey(ca => ca.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Assignment>(entity =>
        {
            entity.Property(a => a.Title).HasMaxLength(250);
            entity.Property(a => a.LatePenaltyPercent).HasPrecision(5, 2);
            entity.Property(a => a.Weight).HasPrecision(6, 2);
            entity.HasIndex(a => new { a.ClassroomId, a.DueAt });
            entity.HasOne(a => a.Classroom)
                  .WithMany()
                  .HasForeignKey(a => a.ClassroomId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(a => a.Subject)
                  .WithMany()
                  .HasForeignKey(a => a.SubjectId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(a => a.CreatedBy)
                  .WithMany()
                  .HasForeignKey(a => a.CreatedById)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AssignmentQuestion>(entity =>
        {
            entity.HasKey(aq => new { aq.AssignmentId, aq.QuestionId });
            entity.Property(aq => aq.Weight).HasPrecision(6, 2);
            entity.HasOne(aq => aq.Assignment)
                  .WithMany(a => a.AssignmentQuestions)
                  .HasForeignKey(aq => aq.AssignmentId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(aq => aq.Question)
                  .WithMany()
                  .HasForeignKey(aq => aq.QuestionId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Exam>(entity =>
        {
            entity.Property(e => e.Title).HasMaxLength(250);
            entity.HasOne(e => e.Subject)
                  .WithMany(s => s.Exams)
                  .HasForeignKey(e => e.SubjectId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.Classroom)
                  .WithMany(c => c.Exams)
                  .HasForeignKey(e => e.ClassroomId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.CreatedBy)
                  .WithMany(u => u.CreatedExams)
                  .HasForeignKey(e => e.CreatedById)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ExamVariant>(entity =>
        {
            entity.Property(v => v.VariantCode).HasMaxLength(20);
            entity.HasOne(v => v.Exam)
                  .WithMany(e => e.Variants)
                  .HasForeignKey(v => v.ExamId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExamVariantQuestion>(entity =>
        {
            entity.HasKey(vq => new { vq.ExamVariantId, vq.QuestionId });
            entity.HasOne(vq => vq.ExamVariant)
                  .WithMany(v => v.VariantQuestions)
                  .HasForeignKey(vq => vq.ExamVariantId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(vq => vq.Question)
                  .WithMany(q => q.VariantQuestions)
                  .HasForeignKey(vq => vq.QuestionId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Question>(entity =>
        {
            entity.Property(q => q.Title).HasMaxLength(250);
            entity.Property(q => q.Type).HasConversion<string>().HasMaxLength(30);
            entity.Property(q => q.Difficulty).HasConversion<string>().HasMaxLength(20);
            entity.Property(q => q.CompareMode).HasConversion<string>().HasMaxLength(35);
            entity.Property(q => q.AllowedLanguages).HasMaxLength(100);
            entity.Property(q => q.Tags).HasMaxLength(250);
            entity.Property(q => q.MaxScore).HasPrecision(5, 2);
            entity.HasOne(q => q.Exam)
                  .WithMany(e => e.Questions)
                  .HasForeignKey(q => q.ExamId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(q => q.Subject)
                  .WithMany()
                  .HasForeignKey(q => q.SubjectId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TestCase>(entity =>
        {
            entity.Property(t => t.Weight).HasPrecision(6, 2);
            entity.Property(t => t.InputFilePath).HasMaxLength(500);
            entity.Property(t => t.ExpectedOutputFilePath).HasMaxLength(500);
            entity.HasOne(t => t.Question)
                  .WithMany(q => q.TestCases)
                  .HasForeignKey(t => t.QuestionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Submission>(entity =>
        {
            entity.Property(s => s.Language).HasMaxLength(30);
            entity.Property(s => s.Status).HasConversion<string>().HasMaxLength(30);
            entity.Property(s => s.OriginalScore).HasPrecision(5, 2);
            entity.Property(s => s.Score).HasPrecision(5, 2);
            entity.Property(s => s.LatePenaltyPercent).HasPrecision(5, 2);

            // Đánh index tối ưu cho truy vấn lịch sử, rate limit & bảng điểm
            entity.HasIndex(s => new { s.StudentId, s.QuestionId, s.SubmittedAt });
            entity.HasIndex(s => new { s.QuestionId, s.SubmittedAt });
            entity.HasIndex(s => new { s.AssignmentId, s.StudentId, s.QuestionId, s.SubmittedAt });

            entity.HasOne(s => s.Question)
                  .WithMany(q => q.Submissions)
                  .HasForeignKey(s => s.QuestionId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(s => s.Student)
                  .WithMany(u => u.Submissions)
                  .HasForeignKey(s => s.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Assignment)
                  .WithMany(a => a.Submissions)
                  .HasForeignKey(s => s.AssignmentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SubmissionResult>(entity =>
        {
            entity.Property(r => r.Status).HasConversion<string>().HasMaxLength(30);
            entity.HasOne(r => r.Submission)
                  .WithMany(s => s.Results)
                  .HasForeignKey(r => r.SubmissionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.TestCase)
                  .WithMany()
                  .HasForeignKey(r => r.TestCaseId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.Property(a => a.Action).HasMaxLength(60);
            entity.Property(a => a.TargetEntity).HasMaxLength(60);
            entity.HasIndex(a => a.CreatedAt);
            entity.HasOne(a => a.ActorUser)
                  .WithMany()
                  .HasForeignKey(a => a.ActorUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProctorLog>(entity =>
        {
            entity.Property(p => p.EventType).HasMaxLength(40);
            entity.Property(p => p.IpAddress).HasMaxLength(64);
            entity.HasIndex(p => new { p.ExamId, p.StudentId });
            entity.HasOne(p => p.Exam)
                  .WithMany()
                  .HasForeignKey(p => p.ExamId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(p => p.Student)
                  .WithMany()
                  .HasForeignKey(p => p.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

