using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Storage;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/bank")]
public class QuestionBankController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TestCaseStorageService _storage;

    public QuestionBankController(AppDbContext db, TestCaseStorageService? storage = null)
    {
        _db = db;
        _storage = storage ?? new TestCaseStorageService(new ConfigurationBuilder().Build());
    }

    public record BankTestCaseDto(
        string Input,
        string ExpectedOutput,
        bool IsHidden = true,
        int TimeLimitMs = 2000,
        int MemoryLimitMb = 256,
        decimal Weight = 1m);

    public record CreateBankQuestionRequest(
        string Title,
        string Content,
        int? SubjectId,
        string Difficulty = "Easy",
        string? Tags = null,
        decimal MaxScore = 10m,
        string AllowedLanguages = "cpp,python,sql",
        int? MaxSubmissions = null,
        DateTime? DueAt = null,
        string CompareMode = "IgnoreTrailingWhitespace",
        double FloatEpsilon = 1e-6,
        string? CheckerScript = null,
        List<BankTestCaseDto>? TestCases = null);

    [HttpGet("questions")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetBankQuestions(
        [FromQuery] int? subjectId,
        [FromQuery] string? difficulty,
        CancellationToken ct)
    {
        var query = _db.Questions.AsNoTracking().Where(q => q.IsInBank);
        if (subjectId.HasValue) query = query.Where(q => q.SubjectId == subjectId);
        if (!string.IsNullOrEmpty(difficulty) && Enum.TryParse<QuestionDifficulty>(difficulty, true, out var diff))
            query = query.Where(q => q.Difficulty == diff);

        var list = await query
            .OrderByDescending(q => q.Id)
            .Select(q => new
            {
                q.Id,
                q.Title,
                q.SubjectId,
                SubjectName = q.Subject != null ? q.Subject.Name : null,
                Type = q.Type.ToString(),
                Difficulty = q.Difficulty.ToString(),
                q.Tags,
                q.MaxScore,
                q.AllowedLanguages,
                q.MaxSubmissions,
                q.DueAt,
                CompareMode = q.CompareMode.ToString(),
                q.TestVersion,
                TestCaseCount = q.TestCases.Count
            })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpGet("questions/{id:int}")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetBankQuestionDetail(int id, CancellationToken ct)
    {
        var q = await _db.Questions.AsNoTracking()
            .Include(x => x.TestCases)
            .FirstOrDefaultAsync(x => x.Id == id && x.IsInBank, ct);
        if (q is null) return NotFound();

        var testCases = new List<object>();
        foreach (var tc in q.TestCases)
        {
            testCases.Add(new
            {
                tc.Id,
                Input = await _storage.ReadInputAsync(tc, ct),
                ExpectedOutput = await _storage.ReadExpectedOutputAsync(tc, ct),
                tc.IsHidden,
                tc.TimeLimitMs,
                tc.MemoryLimitMb,
                tc.Weight
            });
        }

        return Ok(new
        {
            q.Id,
            q.Title,
            q.Content,
            q.SubjectId,
            Difficulty = q.Difficulty.ToString(),
            q.Tags,
            q.MaxScore,
            q.AllowedLanguages,
            q.MaxSubmissions,
            q.DueAt,
            CompareMode = q.CompareMode.ToString(),
            q.FloatEpsilon,
            q.CheckerScript,
            q.TestVersion,
            TestCases = testCases
        });
    }

    [HttpPost("questions")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> CreateBankQuestion([FromBody] CreateBankQuestionRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<QuestionDifficulty>(req.Difficulty, true, out var diff))
            return BadRequest("Độ khó phải là Easy, Medium hoặc Hard.");

        Enum.TryParse<OutputCompareMode>(req.CompareMode, true, out var cmpMode);

        var q = new Question
        {
            Title = req.Title,
            Content = req.Content,
            SubjectId = req.SubjectId,
            Type = QuestionType.Code,
            Difficulty = diff,
            Tags = req.Tags,
            IsInBank = true,
            MaxScore = req.MaxScore,
            AllowedLanguages = string.IsNullOrWhiteSpace(req.AllowedLanguages) ? "cpp,python,sql" : req.AllowedLanguages,
            MaxSubmissions = req.MaxSubmissions,
            DueAt = req.DueAt,
            CompareMode = cmpMode,
            FloatEpsilon = req.FloatEpsilon,
            CheckerScript = req.CheckerScript
        };

        _db.Questions.Add(q);
        await _db.SaveChangesAsync(ct);

        if (req.TestCases is not null)
        {
            foreach (var tc in req.TestCases)
            {
                var (inInline, inPath) = await _storage.SaveContentAsync(q.Id, "in", tc.Input, ct);
                var (outInline, outPath) = await _storage.SaveContentAsync(q.Id, "out", tc.ExpectedOutput, ct);
                q.TestCases.Add(new TestCase
                {
                    Input = inInline,
                    InputFilePath = inPath,
                    ExpectedOutput = outInline,
                    ExpectedOutputFilePath = outPath,
                    IsHidden = tc.IsHidden,
                    TimeLimitMs = tc.TimeLimitMs,
                    MemoryLimitMb = tc.MemoryLimitMb,
                    Weight = tc.Weight > 0 ? tc.Weight : 1m
                });
            }
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new { q.Id, q.Title, Difficulty = q.Difficulty.ToString(), TestCaseCount = q.TestCases.Count });
    }

    [HttpPut("questions/{id:int}")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> UpdateBankQuestion(int id, [FromBody] CreateBankQuestionRequest req, CancellationToken ct)
    {
        var q = await _db.Questions.Include(x => x.TestCases).FirstOrDefaultAsync(x => x.Id == id && x.IsInBank, ct);
        if (q is null) return NotFound();
        if (!Enum.TryParse<QuestionDifficulty>(req.Difficulty, true, out var diff))
            return BadRequest("Độ khó không hợp lệ.");

        Enum.TryParse<OutputCompareMode>(req.CompareMode, true, out var cmpMode);

        q.Title = req.Title;
        q.Content = req.Content;
        q.SubjectId = req.SubjectId;
        q.Difficulty = diff;
        q.Tags = req.Tags;
        q.MaxScore = req.MaxScore;
        q.AllowedLanguages = string.IsNullOrWhiteSpace(req.AllowedLanguages) ? "cpp,python,sql" : req.AllowedLanguages;
        q.MaxSubmissions = req.MaxSubmissions;
        q.DueAt = req.DueAt;
        q.CompareMode = cmpMode;
        q.FloatEpsilon = req.FloatEpsilon;
        q.CheckerScript = req.CheckerScript;

        if (req.TestCases is not null)
        {
            _db.TestCases.RemoveRange(q.TestCases);
            q.TestVersion++;
            foreach (var tc in req.TestCases)
            {
                var (inInline, inPath) = await _storage.SaveContentAsync(q.Id, "in", tc.Input, ct);
                var (outInline, outPath) = await _storage.SaveContentAsync(q.Id, "out", tc.ExpectedOutput, ct);
                q.TestCases.Add(new TestCase
                {
                    Input = inInline,
                    InputFilePath = inPath,
                    ExpectedOutput = outInline,
                    ExpectedOutputFilePath = outPath,
                    IsHidden = tc.IsHidden,
                    TimeLimitMs = tc.TimeLimitMs,
                    MemoryLimitMb = tc.MemoryLimitMb,
                    Weight = tc.Weight > 0 ? tc.Weight : 1m
                });
            }
        }

        var uidStr = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (int.TryParse(uidStr, out var actorId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = actorId,
                Action = "UpdateBankQuestion",
                TargetEntity = "Question",
                TargetId = q.Id,
                Details = $"Updated question & tests (v{q.TestVersion})"
            });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { q.Id, q.Title, q.TestVersion });
    }

    [HttpDelete("questions/{id:int}")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> DeleteBankQuestion(int id, CancellationToken ct)
    {
        var q = await _db.Questions.FirstOrDefaultAsync(x => x.Id == id && x.IsInBank, ct);
        if (q is null) return NotFound();

        var refs = await _db.ExamVariantQuestions.Where(v => v.QuestionId == id).ToListAsync(ct);
        if (refs.Count > 0) _db.ExamVariantQuestions.RemoveRange(refs);

        _db.Questions.Remove(q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { DeletedId = id });
    }

    // Import hàng loạt câu hỏi từ JSON / CSV / Excel để giảng viên không phải nhập tay
    [HttpPost("import")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> ImportQuestions([FromBody] List<CreateBankQuestionRequest> items, CancellationToken ct)
    {
        if (items is null || items.Count == 0)
            return BadRequest("Danh sách câu hỏi import trống.");

        var createdIds = new List<int>();
        foreach (var req in items)
        {
            if (string.IsNullOrWhiteSpace(req.Title)) continue;

            Enum.TryParse<QuestionDifficulty>(req.Difficulty, true, out var diff);
            Enum.TryParse<OutputCompareMode>(req.CompareMode, true, out var cmpMode);

            var q = new Question
            {
                ExamId = null,
                SubjectId = req.SubjectId,
                IsInBank = true,
                Title = req.Title.Trim(),
                Content = req.Content ?? "",
                Type = QuestionType.Code,
                Difficulty = diff,
                Tags = req.Tags,
                MaxScore = req.MaxScore > 0 ? req.MaxScore : 10m,
                AllowedLanguages = string.IsNullOrWhiteSpace(req.AllowedLanguages) ? "cpp,python,sql" : req.AllowedLanguages,
                MaxSubmissions = req.MaxSubmissions,
                DueAt = req.DueAt,
                CompareMode = cmpMode,
                FloatEpsilon = req.FloatEpsilon,
                CheckerScript = req.CheckerScript
            };

            _db.Questions.Add(q);
            await _db.SaveChangesAsync(ct);

            if (req.TestCases is not null && req.TestCases.Count > 0)
            {
                foreach (var tc in req.TestCases)
                {
                    var (inInline, inPath) = await _storage.SaveContentAsync(q.Id, "in", tc.Input ?? "", ct);
                    var (outInline, outPath) = await _storage.SaveContentAsync(q.Id, "out", tc.ExpectedOutput ?? "", ct);
                    q.TestCases.Add(new TestCase
                    {
                        Input = inInline,
                        InputFilePath = inPath,
                        ExpectedOutput = outInline,
                        ExpectedOutputFilePath = outPath,
                        IsHidden = tc.IsHidden,
                        TimeLimitMs = tc.TimeLimitMs > 0 ? tc.TimeLimitMs : 2000,
                        MemoryLimitMb = tc.MemoryLimitMb > 0 ? tc.MemoryLimitMb : 256,
                        Weight = tc.Weight > 0 ? tc.Weight : 1m
                    });
                }
                await _db.SaveChangesAsync(ct);
            }

            createdIds.Add(q.Id);
        }

        return Ok(new { ImportedCount = createdIds.Count, QuestionIds = createdIds });
    }

    // Khu ôn luyện tự do cho Sinh viên (ẩn test case ẩn)
    [HttpGet("practice")]
    public async Task<IActionResult> GetPracticeProblems([FromQuery] int? subjectId, CancellationToken ct)
    {
        var query = _db.Questions.AsNoTracking()
            .Where(q => q.IsInBank && q.Type == QuestionType.Code);
        if (subjectId.HasValue) query = query.Where(q => q.SubjectId == subjectId);

        var list = await query
            .Select(q => new
            {
                q.Id, q.Title, q.Content,
                Difficulty = q.Difficulty.ToString(),
                q.Tags, q.MaxScore,
                SubjectCode = q.Subject != null ? q.Subject.Code : null,
                SubjectName = q.Subject != null ? q.Subject.Name : null,
                SampleTestCases = q.TestCases
                    .Where(t => !t.IsHidden)
                    .Select(t => new { t.Id, t.Input, t.ExpectedOutput })
            })
            .ToListAsync(ct);

        return Ok(list);
    }
}
