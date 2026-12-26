using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ExamsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly Services.DataScopeService _scope;

    public ExamsController(AppDbContext db, Services.DataScopeService? scope = null)
    {
        _db = db;
        _scope = scope ?? new Services.DataScopeService(db);
    }

    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects(CancellationToken ct)
        => Ok(await _db.Subjects.AsNoTracking().Select(s => new { s.Id, s.Code, s.Name }).ToListAsync(ct));

    // Sinh viên tự tạo Đề thi thử (Mock Exam) từ Ngân hàng câu hỏi theo Môn học
    [HttpPost("mock")]
    public async Task<IActionResult> CreateMockExam([FromBody] CreateMockExamRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var query = _db.Questions.AsNoTracking().Where(q => q.IsInBank && q.Type == QuestionType.Code);
        if (req.SubjectId.HasValue)
            query = query.Where(q => q.SubjectId == req.SubjectId.Value);

        var pool = await query.Select(q => q.Id).ToListAsync(ct);
        if (pool.Count == 0) return BadRequest("Môn học này chưa có bài tập nào trong Ngân hàng.");

        var count = Math.Clamp(req.QuestionCount, 1, Math.Min(5, pool.Count));
        var picked = pool.OrderBy(_ => Random.Shared.Next()).Take(count).ToList();

        var now = DateTime.UtcNow;
        var exam = new Exam
        {
            Title = $"Thi thử Ôn tập ({DateTime.Now:dd/MM HH:mm})",
            Description = "Đề thi thử sinh tự động giúp ôn tập trước kỳ thi.",
            SubjectId = req.SubjectId,
            IsPractice = true,
            IsScorePublished = true,
            StartTime = now.AddMinutes(-1),
            EndTime = now.AddMinutes(req.DurationMinutes + 10),
            DurationMinutes = req.DurationMinutes,
            CreatedById = uid
        };

        var variant = new ExamVariant { VariantCode = "MOCK" };
        for (var i = 0; i < picked.Count; i++)
            variant.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = picked[i], OrderIndex = i + 1 });

        exam.Variants.Add(variant);
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync(ct);

        return Ok(new { exam.Id, exam.Title, QuestionCount = picked.Count });
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? subjectId, [FromQuery] int? classroomId, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        var query = _db.Exams.AsNoTracking();
        if (subjectId.HasValue)
            query = query.Where(e => e.SubjectId == subjectId.Value);
        if (classroomId.HasValue)
            query = query.Where(e => e.ClassroomId == classroomId.Value);

        // Lọc theo phạm vi vai trò tránh lộ đề thi riêng / đề thi thử người khác / lỗi 403 cho GV
        if (role == "Student")
        {
            var approvedClassIds = _db.ClassroomStudents
                .Where(cs => cs.StudentId == uid && cs.Status == EnrollmentStatus.Approved)
                .Select(cs => cs.ClassroomId);

            query = query.Where(e =>
                (e.ClassroomId == null && (!e.IsPractice || e.CreatedById == uid))
                || (e.ClassroomId.HasValue && approvedClassIds.Contains(e.ClassroomId.Value)));
        }
        else if (role == "Teacher")
        {
            query = query.Where(e =>
                e.CreatedById == uid
                || (e.ClassroomId.HasValue && e.Classroom!.TeacherId == uid));
        }
        else if (role == "TeachingAssistant")
        {
            query = query.Where(e =>
                e.ClassroomId.HasValue && e.Classroom!.Assistants.Any(a => a.UserId == uid));
        }

        var exams = await query
            .OrderByDescending(e => e.StartTime)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.Description,
                StartTime = DateTime.SpecifyKind(e.StartTime, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(e.EndTime, DateTimeKind.Utc),
                e.DurationMinutes,
                e.IsPractice,
                e.IsScorePublished,
                e.SubjectId,
                SubjectName = e.Subject != null ? e.Subject.Name : null,
                e.ClassroomId,
                ClassroomName = e.Classroom != null ? $"{e.Classroom.Code} - {e.Classroom.Name}" : null
            })
            .ToListAsync(ct);

        return Ok(exams);
    }

    // Teacher/Admin tạo đề thi
    [HttpPost]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> Create([FromBody] CreateExamRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (req.EndTime <= req.StartTime)
            return BadRequest("Thời gian kết thúc phải sau thời gian bắt đầu.");
        if (req.ClassroomId.HasValue && !await _scope.CanManageClassroomAsync(uid, role, req.ClassroomId.Value, ct))
            return Forbid();

        var exam = new Exam
        {
            Title = req.Title,
            Description = req.Description,
            SubjectId = req.SubjectId,
            ClassroomId = req.ClassroomId,
            IsPractice = req.IsPractice,
            StartTime = req.StartTime.ToUniversalTime(),
            EndTime = req.EndTime.ToUniversalTime(),
            DurationMinutes = req.DurationMinutes,
            CreatedById = uid
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync(ct);
        return Ok(new { exam.Id, exam.Title });
    }

    // Thống kê nhanh nguồn câu hỏi Ngân hàng khả dụng cho đề thi (giải thích rõ lý do nếu bị lọc về 0)
    [HttpGet("{id:int}/bank-pool-summary")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> GetBankPoolSummary(
        int id,
        [FromQuery] int? subjectId = null,
        [FromQuery] bool allSubjects = false,
        [FromQuery] string? tags = null,
        [FromQuery] bool excludeRecent = true,
        CancellationToken ct = default)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var exam = await _db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null) return NotFound("Đề thi không tồn tại.");

        var effectiveSubjectId = allSubjects ? null : (subjectId ?? exam.SubjectId);
        var unfilteredTotalCount = await _db.Questions.AsNoTracking().CountAsync(q => q.IsInBank, ct);

        var baseQuery = _db.Questions.AsNoTracking().Where(q => q.IsInBank);
        if (effectiveSubjectId.HasValue)
            baseQuery = baseQuery.Where(q => q.SubjectId == effectiveSubjectId.Value);

        var matched = await baseQuery
            .Select(q => new { q.Id, q.Difficulty, q.Tags })
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(tags))
        {
            var wantedTags = tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(TestCaseSuggestionService.FoldVietnamese).ToList();
            matched = matched
                .Where(c => !string.IsNullOrWhiteSpace(c.Tags) &&
                    wantedTags.Any(wt => TestCaseSuggestionService.FoldVietnamese(c.Tags!).Contains(wt)))
                .ToList();
        }

        var recentlyUsedIds = new HashSet<int>();
        if (exam.ClassroomId.HasValue)
        {
            recentlyUsedIds = (await _db.ExamVariantQuestions.AsNoTracking()
                .Where(vq => vq.ExamVariant.Exam.ClassroomId == exam.ClassroomId.Value && vq.ExamVariant.ExamId != id)
                .Select(vq => vq.QuestionId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet();
        }

        var excludedByClassCount = excludeRecent ? matched.Count(c => recentlyUsedIds.Contains(c.Id)) : 0;
        var available = excludeRecent
            ? matched.Where(c => !recentlyUsedIds.Contains(c.Id)).ToList()
            : matched;

        return Ok(new
        {
            UsedSubjectId = effectiveSubjectId,
            AllSubjects = allSubjects,
            UnfilteredTotalCount = unfilteredTotalCount,
            TotalCount = matched.Count,
            TotalEasy = matched.Count(c => c.Difficulty == QuestionDifficulty.Easy),
            TotalMedium = matched.Count(c => c.Difficulty == QuestionDifficulty.Medium),
            TotalHard = matched.Count(c => c.Difficulty == QuestionDifficulty.Hard),
            ExcludedByClassCount = excludedByClassCount,
            AvailableCount = available.Count,
            AvailableEasy = available.Count(c => c.Difficulty == QuestionDifficulty.Easy),
            AvailableMedium = available.Count(c => c.Difficulty == QuestionDifficulty.Medium),
            AvailableHard = available.Count(c => c.Difficulty == QuestionDifficulty.Hard)
        });
    }

    // Sinh nhiều Mã đề (101, 102, ...) từ Ngân hàng câu hỏi theo ma trận độ khó (+ lọc tag, loại trừ câu đã dùng, preview)
    [HttpPost("{id:int}/generate-variants")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> GenerateVariants(int id, [FromBody] GenerateVariantsRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        if (req.VariantCount is < 1 or > 20)
            return BadRequest("Số mã đề phải từ 1 đến 20.");
        if (req.EasyCount < 0 || req.MediumCount < 0 || req.HardCount < 0)
            return BadRequest("Số lượng câu theo độ khó không được âm.");
        if (req.EasyCount + req.MediumCount + req.HardCount == 0)
            return BadRequest("Vui lòng chọn ít nhất 1 câu hỏi cho mỗi mã đề.");

        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null) return NotFound("Đề thi không tồn tại.");

        var effectiveSubjectId = req.AllSubjects ? null : (req.SubjectId ?? exam.SubjectId);
        var unfilteredTotal = await _db.Questions.AsNoTracking().CountAsync(q => q.IsInBank, ct);

        var bankQuery = _db.Questions.AsNoTracking().Where(q => q.IsInBank);
        if (effectiveSubjectId.HasValue) bankQuery = bankQuery.Where(q => q.SubjectId == effectiveSubjectId.Value);

        var allMatchingBeforeExclusion = await bankQuery
            .Select(q => new
            {
                q.Id,
                q.Title,
                q.Difficulty,
                q.Tags,
                q.MaxScore,
                PublicTestCount = q.TestCases.Count(t => !t.IsHidden),
                HiddenTestCount = q.TestCases.Count(t => t.IsHidden)
            })
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(req.Tags))
        {
            var wantedTags = req.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(TestCaseSuggestionService.FoldVietnamese).ToList();
            allMatchingBeforeExclusion = allMatchingBeforeExclusion
                .Where(c => !string.IsNullOrWhiteSpace(c.Tags) &&
                    wantedTags.Any(wt => TestCaseSuggestionService.FoldVietnamese(c.Tags!).Contains(wt)))
                .ToList();
        }

        // Loại trừ các câu đã dùng ở đề thi trước của cùng lớp học nếu được yêu cầu
        var recentlyUsedIds = new HashSet<int>();
        if (exam.ClassroomId.HasValue)
        {
            recentlyUsedIds = (await _db.ExamVariantQuestions.AsNoTracking()
                .Where(vq => vq.ExamVariant.Exam.ClassroomId == exam.ClassroomId.Value && vq.ExamVariant.ExamId != id)
                .Select(vq => vq.QuestionId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet();
        }

        var excludedByClassCount = req.ExcludeRecentForClassroom
            ? allMatchingBeforeExclusion.Count(q => recentlyUsedIds.Contains(q.Id))
            : 0;
        var candidates = req.ExcludeRecentForClassroom && recentlyUsedIds.Count > 0
            ? allMatchingBeforeExclusion.Where(q => !recentlyUsedIds.Contains(q.Id)).ToList()
            : allMatchingBeforeExclusion;

        var easyPool = candidates.Where(q => q.Difficulty == QuestionDifficulty.Easy).ToList();
        var medPool = candidates.Where(q => q.Difficulty == QuestionDifficulty.Medium).ToList();
        var hardPool = candidates.Where(q => q.Difficulty == QuestionDifficulty.Hard).ToList();

        if (easyPool.Count < req.EasyCount || medPool.Count < req.MediumCount || hardPool.Count < req.HardCount)
        {
            var reasons = new List<string>();
            if (effectiveSubjectId.HasValue)
                reasons.Add($"đang lọc theo môn học #{effectiveSubjectId.Value} (toàn Ngân hàng có {unfilteredTotal} câu — thử chọn \"Tất cả môn học\")");
            if (!string.IsNullOrWhiteSpace(req.Tags))
                reasons.Add($"đang lọc tag \"{req.Tags}\"");
            if (excludedByClassCount > 0)
                reasons.Add($"đã loại trừ {excludedByClassCount} câu từng dùng ở đề khác của lớp này (thử bỏ chọn \"Loại trừ câu đã dùng\")");
            if (unfilteredTotal == 0)
                reasons.Add("Ngân hàng câu hỏi hiện đang trống");
            var detail = reasons.Count > 0 ? " Nguyên nhân: " + string.Join("; ", reasons) + "." : "";
            return BadRequest($"Ngân hàng không đủ câu theo ma trận (cần {req.EasyCount}E/{req.MediumCount}M/{req.HardCount}H, hiện có {easyPool.Count}E/{medPool.Count}M/{hardPool.Count}H).{detail}");
        }

        var warnings = new List<string>();
        var previewVariants = new List<object>();
        var variantsToAdd = new List<ExamVariant>();

        for (var i = 0; i < req.VariantCount; i++)
        {
            var code = (101 + i).ToString();
            var picked = easyPool.OrderBy(_ => Random.Shared.Next()).Take(req.EasyCount)
                .Concat(medPool.OrderBy(_ => Random.Shared.Next()).Take(req.MediumCount))
                .Concat(hardPool.OrderBy(_ => Random.Shared.Next()).Take(req.HardCount))
                .ToList();

            foreach (var p in picked)
            {
                if (p.HiddenTestCount == 0)
                    warnings.Add($"Mã {code} - '{p.Title}': thiếu test case ẩn (Hidden).");
                if (recentlyUsedIds.Contains(p.Id))
                    warnings.Add($"Mã {code} - '{p.Title}': đã từng dùng trong đề khác của lớp này.");
            }

            previewVariants.Add(new
            {
                VariantCode = code,
                QuestionIds = picked.Select(p => p.Id).ToList(),
                Questions = picked.Select(p => new
                {
                    p.Id, p.Title, Difficulty = p.Difficulty.ToString(), p.Tags, p.MaxScore,
                    p.PublicTestCount, p.HiddenTestCount, UsedInClassBefore = recentlyUsedIds.Contains(p.Id)
                }).ToList()
            });

            if (!req.PreviewOnly)
            {
                var variant = new ExamVariant { ExamId = id, VariantCode = code };
                for (var idx = 0; idx < picked.Count; idx++)
                    variant.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = picked[idx].Id, OrderIndex = idx + 1 });
                variantsToAdd.Add(variant);
            }
        }

        if (!req.PreviewOnly)
        {
            _db.ExamVariants.AddRange(variantsToAdd);
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new
        {
            ExamId = id,
            PreviewOnly = req.PreviewOnly,
            Variants = previewVariants,
            Warnings = warnings.Distinct().ToList()
        });
    }

    // Gợi ý các câu hỏi cân bằng từ Ngân hàng khi giảng viên đang soạn đề
    [HttpPost("{id:int}/suggest-questions")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> SuggestBankQuestions(
        int id,
        [FromBody] SuggestExamQuestionsRequest req,
        CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var exam = await _db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null) return NotFound("Đề thi không tồn tại.");

        var usedInClass = new HashSet<int>();
        if (exam.ClassroomId.HasValue)
        {
            usedInClass = (await _db.ExamVariantQuestions.AsNoTracking()
                .Where(vq => vq.ExamVariant.Exam.ClassroomId == exam.ClassroomId.Value && vq.ExamVariant.ExamId != id)
                .Select(vq => vq.QuestionId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet();
        }

        var subjectFilter = req.AllSubjects ? null : (req.SubjectId ?? exam.SubjectId);
        var query = _db.Questions.AsNoTracking().Where(q => q.IsInBank);
        if (subjectFilter.HasValue) query = query.Where(q => q.SubjectId == subjectFilter.Value);

        var pool = await query
            .Select(q => new
            {
                q.Id,
                q.Title,
                Difficulty = q.Difficulty.ToString(),
                q.Tags,
                q.MaxScore,
                q.AllowedLanguages,
                PublicTestCount = q.TestCases.Count(t => !t.IsHidden),
                HiddenTestCount = q.TestCases.Count(t => t.IsHidden),
                UsageCount = q.VariantQuestions.Count
            })
            .ToListAsync(ct);

        var excludeSet = (req.ExcludeQuestionIds ?? new List<int>()).ToHashSet();
        var filtered = pool.Where(p => !excludeSet.Contains(p.Id)).ToList();
        if (req.ExcludeRecentForClassroom)
            filtered = filtered.Where(p => !usedInClass.Contains(p.Id)).ToList();

        // Ưu tiên câu có cả public + hidden test, chưa từng ra ở lớp này, ít dùng hơn
        var ranked = filtered
            .OrderBy(p => usedInClass.Contains(p.Id) ? 1 : 0)
            .ThenBy(p => p.HiddenTestCount > 0 ? 0 : 1)
            .ThenBy(p => p.UsageCount)
            .ThenBy(_ => Random.Shared.Next())
            .ToList();

        var picked = ranked.Where(p => p.Difficulty == "Easy").Take(req.EasyCount)
            .Concat(ranked.Where(p => p.Difficulty == "Medium").Take(req.MediumCount))
            .Concat(ranked.Where(p => p.Difficulty == "Hard").Take(req.HardCount))
            .ToList();

        var warnings = new List<string>();
        if (picked.Count < req.EasyCount + req.MediumCount + req.HardCount)
            warnings.Add("Không đủ câu hỏi phù hợp để lấp đầy đủ số lượng đề xuất.");
        foreach (var p in picked.Where(x => x.HiddenTestCount == 0))
            warnings.Add($"'{p.Title}' chưa có test case ẩn (Hidden).");

        var excludedByClassCount = req.ExcludeRecentForClassroom ? pool.Count(p => usedInClass.Contains(p.Id)) : 0;
        return Ok(new { Questions = picked, Warnings = warnings, TotalInPool = pool.Count, ExcludedByClassCount = excludedByClassCount });
    }

    // Gắn danh sách câu hỏi đã chọn từ Ngân hàng vào đề thi dưới dạng Mã đề 101 (không ghi đè ExamId của câu gốc)
    [HttpPost("{id:int}/attach-bank-questions")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> AttachBankQuestions(
        int id,
        [FromBody] AttachBankQuestionsRequest req,
        CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        if (!await _db.Exams.AnyAsync(e => e.Id == id, ct)) return NotFound("Đề thi không tồn tại.");
        var qIds = (req.QuestionIds ?? new List<int>()).Distinct().ToList();
        if (qIds.Count == 0) return BadRequest("Vui lòng chọn ít nhất 1 câu hỏi.");

        var validIds = await _db.Questions
            .Where(q => qIds.Contains(q.Id) && q.IsInBank)
            .Select(q => q.Id)
            .ToListAsync(ct);
        if (validIds.Count != qIds.Count)
            return BadRequest("Một hoặc nhiều câu hỏi không tồn tại trong Ngân hàng.");

        var code = string.IsNullOrWhiteSpace(req.VariantCode) ? "101" : req.VariantCode.Trim();
        var variant = await _db.ExamVariants
            .Include(v => v.VariantQuestions)
            .FirstOrDefaultAsync(v => v.ExamId == id && v.VariantCode == code, ct);
        if (variant is null)
        {
            variant = new ExamVariant { ExamId = id, VariantCode = code };
            _db.ExamVariants.Add(variant);
        }
        else
        {
            _db.ExamVariantQuestions.RemoveRange(variant.VariantQuestions);
        }

        for (var i = 0; i < qIds.Count; i++)
            variant.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = qIds[i], OrderIndex = i + 1 });

        await _db.SaveChangesAsync(ct);
        return Ok(new { ExamId = id, VariantCode = code, QuestionCount = qIds.Count });
    }

    // Teacher/Admin thêm câu hỏi vào đề
    [HttpPost("{id:int}/questions")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> AddQuestion(int id, [FromBody] CreateQuestionRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        if (!await _db.Exams.AnyAsync(e => e.Id == id, ct)) return NotFound("Đề thi không tồn tại.");
        Enum.TryParse<OutputCompareMode>(req.CompareMode, true, out var cmpMode);
        var q = new Question
        {
            ExamId = id,
            SubjectId = req.SubjectId,
            Title = req.Title,
            Content = req.Content,
            Type = Enum.Parse<QuestionType>(req.Type),
            MaxScore = req.MaxScore,
            OptionsJson = req.OptionsJson,
            CorrectOption = req.CorrectOption,
            RubricJson = req.RubricJson,
            IsInBank = req.SaveToBank,
            AllowedLanguages = string.IsNullOrWhiteSpace(req.AllowedLanguages) ? "cpp,python,sql" : req.AllowedLanguages,
            CompareMode = cmpMode,
            Tags = req.Tags
        };
        _db.Questions.Add(q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { q.Id, q.Title });
    }

    // Trả đề thi cho thí sinh: kiểm tra đề đang mở + sinh viên đã được duyệt vào lớp, ẩn TestCase ẩn
    [HttpGet("{id:int}/take")]
    public async Task<IActionResult> GetExamForStudent(int id, CancellationToken ct)
    {
        var uidStr = User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var role = User?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        var now = DateTime.UtcNow;

        var exam = await _db.Exams
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.DurationMinutes,
                e.IsPractice,
                e.StartTime,
                e.EndTime,
                e.ClassroomId,
                Variants = e.Variants.OrderBy(v => v.Id).Select(v => new
                {
                    v.VariantCode,
                    Questions = v.VariantQuestions.OrderBy(vq => vq.OrderIndex).Select(vq => new
                    {
                        vq.Question.Id,
                        vq.Question.Title,
                        vq.Question.Content,
                        vq.Question.Type,
                        TypeStr = vq.Question.Type.ToString(),
                        vq.Question.MaxScore,
                        vq.Question.AllowedLanguages,
                        vq.Question.OptionsJson,
                        SampleTestCases = vq.Question.TestCases
                            .Where(t => !t.IsHidden)
                            .Select(t => new { t.Id, t.Input, t.ExpectedOutput })
                    })
                }).ToList(),
                Questions = e.Questions.Select(q => new
                {
                    q.Id,
                    q.Title,
                    q.Content,
                    Type = q.Type.ToString(),
                    q.MaxScore,
                    q.AllowedLanguages,
                    q.OptionsJson,
                    SampleTestCases = q.TestCases
                        .Where(t => !t.IsHidden)
                        .Select(t => new { t.Id, t.Input, t.ExpectedOutput })
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (exam is null) return NotFound();

        if (role == "Student")
        {
            if (now < exam.StartTime || now > exam.EndTime)
                return Forbid();

            if (exam.ClassroomId.HasValue && int.TryParse(uidStr, out var sid))
            {
                var approved = await _db.ClassroomStudents.AnyAsync(
                    cs => cs.ClassroomId == exam.ClassroomId.Value && cs.StudentId == sid && cs.Status == EnrollmentStatus.Approved, ct);
                if (!approved) return Forbid();
            }
        }

        if (exam.Variants.Count > 0)
        {
            var studentId = int.TryParse(uidStr, out var sid) ? sid : 0;
            var assigned = exam.Variants[studentId % exam.Variants.Count];
            return Ok(new
            {
                exam.Id,
                exam.Title,
                exam.DurationMinutes,
                exam.IsPractice,
                assigned.VariantCode,
                Questions = assigned.Questions.Select(q => new
                {
                    q.Id,
                    q.Title,
                    q.Content,
                    Type = q.TypeStr,
                    q.MaxScore,
                    q.AllowedLanguages,
                    q.OptionsJson,
                    q.SampleTestCases
                })
            });
        }

        return Ok(new
        {
            exam.Id,
            exam.Title,
            exam.DurationMinutes,
            exam.IsPractice,
            VariantCode = (string?)null,
            exam.Questions
        });
    }

    // Công bố điểm kỳ thi (chỉ Teacher/Admin)
    [HttpPost("{id:int}/publish-scores")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> PublishScores(int id, [FromQuery] bool publish = true, CancellationToken ct = default)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null) return NotFound();

        exam.IsScorePublished = publish;
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = uid,
            Action = publish ? "PublishScores" : "UnpublishScores",
            TargetEntity = "Exam",
            TargetId = id,
            Details = $"IsScorePublished = {publish}"
        });
        await _db.SaveChangesAsync(ct);
        return Ok(new { exam.Id, exam.IsScorePublished });
    }

    // Bảng điểm (Admin toàn hệ thống | Teacher lớp mình | TA lớp được mời)
    [HttpGet("{id:int}/results")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetResults(int id, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var examMeta = await _db.Exams.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                e.Id,
                e.StartTime,
                e.EndTime,
                e.IsPractice,
                DirectQuestionIds = e.Questions.Select(q => q.Id).ToList(),
                VariantQuestionIds = e.Variants.SelectMany(v => v.VariantQuestions.Select(vq => vq.QuestionId)).ToList()
            })
            .FirstOrDefaultAsync(ct);
        if (examMeta is null) return NotFound();

        var allQuestionIds = examMeta.DirectQuestionIds
            .Concat(examMeta.VariantQuestionIds)
            .Distinct()
            .ToHashSet();
        var windowEnd = examMeta.EndTime.AddMinutes(5);

        var results = await _db.Submissions
            .AsNoTracking()
            .Where(s => s.Question.ExamId == id
                || (allQuestionIds.Contains(s.QuestionId)
                    && s.AssignmentId == null
                    && s.SubmittedAt >= examMeta.StartTime
                    && (examMeta.IsPractice || s.SubmittedAt <= windowEnd)))
            .OrderByDescending(s => s.SubmittedAt)
            .Select(s => new
            {
                s.Id,
                s.QuestionId,
                s.StudentId,
                StudentName = s.Student.FullName,
                QuestionTitle = s.Question.Title,
                Status = s.Status.ToString(),
                s.Score,
                s.ExecutionTimeMs,
                s.SubmittedAt,
                AiWarning = _db.ProctorLogs
                    .Where(p => p.ExamId == id
                        && p.StudentId == s.StudentId
                        && p.EventType == "AiCodeSuspicion"
                        && p.Details != null
                        && (p.Details.Contains("Câu #" + s.QuestionId + ":") || !p.Details.Contains("Câu #")))
                    .OrderByDescending(p => p.CreatedAt)
                    .Select(p => p.Details)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
        return Ok(results);
    }

    // Bảng xếp hạng ICPC: tính số bài AC + Penalty (20 phút mỗi lần nộp sai trước khi AC)
    [HttpGet("{id:int}/scoreboard")]
    public async Task<IActionResult> GetScoreboard(int id, CancellationToken ct)
    {
        var exam = await _db.Exams.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.StartTime,
                e.ClassroomId,
                Questions = e.Questions.Select(q => new { q.Id, q.Title }).ToList(),
                VariantQuestions = e.Variants.SelectMany(v => v.VariantQuestions.Select(vq => new { vq.Question.Id, vq.Question.Title })).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (exam is null) return NotFound();

        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        var uidStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (role == "Student" && exam.ClassroomId.HasValue && int.TryParse(uidStr, out var studentId))
        {
            var approved = await _db.ClassroomStudents.AnyAsync(
                cs => cs.ClassroomId == exam.ClassroomId.Value && cs.StudentId == studentId && cs.Status == EnrollmentStatus.Approved, ct);
            if (!approved) return Forbid();
        }

        var questions = exam.Questions.Concat(exam.VariantQuestions)
            .GroupBy(q => q.Id)
            .Select(g => (g.First().Id, g.First().Title))
            .ToList();

        var qIds = questions.Select(q => q.Id).ToHashSet();

        var subs = await _db.Submissions.AsNoTracking()
            .Where(s => qIds.Contains(s.QuestionId) && s.SubmittedAt >= exam.StartTime)
            .Select(s => new { s.StudentId, StudentName = s.Student.FullName, s.QuestionId, s.Status, s.SubmittedAt })
            .ToListAsync(ct);

        var rows = Services.IcpcScoreboardService.Compute(
            exam.StartTime,
            questions,
            subs.Select(s => (s.StudentId, s.StudentName, s.QuestionId, s.Status, s.SubmittedAt)));

        return Ok(new { exam.Id, exam.Title, Questions = questions.Select(q => new { q.Id, q.Title }), Rows = rows });
    }

    public record ProctorEventRequest(string EventType, string? Details = null);

    // Ghi nhận vi phạm chống gian lận từ trình duyệt thí sinh (lưu giờ Server + IP)
    [HttpPost("{id:int}/proctor-event")]
    public async Task<IActionResult> LogProctorEvent(int id, [FromBody] ProctorEventRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        var exam = await _db.Exams.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new { e.Id, e.ClassroomId, e.IsPractice })
            .FirstOrDefaultAsync(ct);
        if (exam is null) return NotFound("Kỳ thi không tồn tại.");

        if (role == "Student" && exam.ClassroomId.HasValue)
        {
            var approved = await _db.ClassroomStudents.AnyAsync(
                cs => cs.ClassroomId == exam.ClassroomId.Value && cs.StudentId == uid && cs.Status == EnrollmentStatus.Approved, ct);
            if (!approved) return Forbid();
        }

        if (string.IsNullOrWhiteSpace(req.EventType))
            return BadRequest("Loại sự kiện không hợp lệ.");

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        _db.ProctorLogs.Add(new ProctorLog
        {
            ExamId = id,
            StudentId = uid,
            EventType = req.EventType.Trim().Length > 40 ? req.EventType.Trim()[..40] : req.EventType.Trim(),
            Details = req.Details,
            IpAddress = ip,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        var total = await _db.ProctorLogs.CountAsync(
            p => p.ExamId == id && p.StudentId == uid && p.EventType != "AiCodeSuspicion", ct);
        return Ok(new { TotalViolations = total, IsLocked = total >= 5 });
    }

    // Giảng viên/Trợ giảng/Admin xem nhật ký vi phạm của kỳ thi
    [HttpGet("{id:int}/proctor-logs")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetProctorLogs(int id, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var logs = await _db.ProctorLogs.AsNoTracking()
            .Where(p => p.ExamId == id)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id,
                p.StudentId,
                StudentName = p.Student.FullName,
                p.EventType,
                p.Details,
                p.IpAddress,
                p.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(logs);
    }
}

public record CreateExamRequest(string Title, string? Description, int? SubjectId, DateTime StartTime, DateTime EndTime, int DurationMinutes, int? ClassroomId = null, bool IsPractice = false);
public record CreateMockExamRequest(int? SubjectId, int QuestionCount = 3, int DurationMinutes = 45);
public record CreateQuestionRequest(
    string Title, string Content, string Type, decimal MaxScore,
    string? OptionsJson, string? CorrectOption, string? RubricJson,
    bool SaveToBank = false, string? AllowedLanguages = null,
    string? CompareMode = null, string? Tags = null, int? SubjectId = null);
public record GenerateVariantsRequest(
    int VariantCount = 2, int EasyCount = 1, int MediumCount = 1, int HardCount = 0,
    int? SubjectId = null, string? Tags = null,
    bool ExcludeRecentForClassroom = false, bool PreviewOnly = false, bool AllSubjects = false);
public record SuggestExamQuestionsRequest(
    int? SubjectId = null, int EasyCount = 1, int MediumCount = 1, int HardCount = 0,
    bool ExcludeRecentForClassroom = true, List<int>? ExcludeQuestionIds = null, bool AllSubjects = false);
public record AttachBankQuestionsRequest(List<int> QuestionIds, string? VariantCode = "101");


