using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Grading;
using WebChamThi.API.Services.Storage;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/bank")]
public class QuestionBankController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TestCaseStorageService _storage;
    private readonly TestCaseSuggestionService _suggester;

    public QuestionBankController(
        AppDbContext db,
        TestCaseStorageService? storage = null,
        TestCaseSuggestionService? suggester = null)
    {
        _db = db;
        _storage = storage ?? new TestCaseStorageService(new ConfigurationBuilder().Build());
        _suggester = suggester ?? new TestCaseSuggestionService();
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
        [FromQuery] string? search,
        [FromQuery] string? tag,
        CancellationToken ct)
    {
        var query = _db.Questions.AsNoTracking().Where(q => q.IsInBank);
        if (subjectId.HasValue) query = query.Where(q => q.SubjectId == subjectId);
        if (!string.IsNullOrEmpty(difficulty) && Enum.TryParse<QuestionDifficulty>(difficulty, true, out var diff))
            query = query.Where(q => q.Difficulty == diff);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(q => q.Title.ToLower().Contains(term)
                || q.Content.ToLower().Contains(term)
                || (q.Tags != null && q.Tags.ToLower().Contains(term)));
        }
        if (!string.IsNullOrWhiteSpace(tag))
        {
            var tg = tag.Trim().ToLower();
            query = query.Where(q => q.Tags != null && q.Tags.ToLower().Contains(tg));
        }

        var rows = await query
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
                TestCaseCount = q.TestCases.Count,
                PublicTestCount = q.TestCases.Count(t => !t.IsHidden),
                HiddenTestCount = q.TestCases.Count(t => t.IsHidden),
                UsageCount = q.VariantQuestions.Count,
                LastUsedAt = q.VariantQuestions
                    .Select(vq => (DateTime?)vq.ExamVariant.CreatedAt)
                    .OrderByDescending(d => d)
                    .FirstOrDefault(),
                TotalSubmissions = q.Submissions.Count,
                AcceptedSubmissions = q.Submissions.Count(s => s.Status == SubmissionStatus.Accepted)
            })
            .ToListAsync(ct);

        var list = rows.Select(r => new
        {
            r.Id,
            r.Title,
            r.SubjectId,
            r.SubjectName,
            r.Type,
            r.Difficulty,
            r.Tags,
            r.MaxScore,
            r.AllowedLanguages,
            r.MaxSubmissions,
            r.DueAt,
            r.CompareMode,
            r.TestVersion,
            r.TestCaseCount,
            r.PublicTestCount,
            r.HiddenTestCount,
            r.UsageCount,
            r.LastUsedAt,
            r.TotalSubmissions,
            AcRatePercent = r.TotalSubmissions > 0
                ? Math.Round(100.0 * r.AcceptedSubmissions / r.TotalSubmissions, 1)
                : (double?)null
        });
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

        var hasSubs = await _db.Submissions.AnyAsync(s => s.QuestionId == id, ct);
        var hasAssigns = await _db.AssignmentQuestions.AnyAsync(aq => aq.QuestionId == id, ct);
        var hasVariants = await _db.ExamVariantQuestions.AnyAsync(v => v.QuestionId == id, ct);
        if (hasSubs || hasAssigns || hasVariants)
            return Conflict("Không thể xóa bài đã được gắn vào đề thi, bài tập hoặc đã có sinh viên nộp bài.");

        _db.Questions.Remove(q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { DeletedId = id });
    }

    public record ReferenceRunRequest(
        string Language,
        string ReferenceCode,
        List<BankTestCaseDto> TestCases,
        string CompareMode = "IgnoreTrailingWhitespace",
        double FloatEpsilon = 1e-6);

    // Gợi ý tự động bộ test case biên + tags + độ khó từ đề bài (Rule-based + AI tùy chọn)
    [HttpPost("suggest-testcases")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> SuggestTestCases(
        [FromBody] TestCaseSuggestRequest req,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Title) && string.IsNullOrWhiteSpace(req.Content))
            return BadRequest("Vui lòng nhập tiêu đề hoặc nội dung đề bài trước khi gợi ý test case.");

        var result = await _suggester.SuggestAsync(req, ct);
        return Ok(result);
    }

    // Chạy lời giải mẫu qua danh sách Input để tự sinh ExpectedOutput chuẩn + gợi ý TimeLimitMs
    [HttpPost("generate-outputs")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> GenerateExpectedOutputs(
        [FromBody] ReferenceRunRequest req,
        [FromServices] DockerCodeRunner dockerRunner,
        [FromServices] SqlGraderService sqlGrader,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.ReferenceCode))
            return BadRequest("Vui lòng nhập lời giải mẫu (Reference Solution).");
        if (req.TestCases is null || req.TestCases.Count == 0)
            return BadRequest("Cần ít nhất 1 test case có Input.");

        var lang = (req.Language ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(lang))
            return BadRequest("Vui lòng chọn ngôn ngữ của lời giải mẫu.");

        var cases = req.TestCases.Take(25).ToList();
        var results = new List<object>(cases.Count);
        var maxMs = 0;
        var successCount = 0;

        if (lang == "sql")
        {
            for (var i = 0; i < cases.Count; i++)
            {
                var tc = cases[i];
                var sqlRes = await sqlGrader.RunSingleAsync(req.ReferenceCode, tc.Input, ct);
                maxMs = Math.Max(maxMs, sqlRes.ElapsedMs);
                if (sqlRes.Success) successCount++;
                results.Add(new
                {
                    Index = i,
                    Status = sqlRes.Success ? "Success" : "RuntimeError",
                    ExpectedOutput = sqlRes.Success ? OutputComparer.Normalize(sqlRes.Output) : tc.ExpectedOutput,
                    sqlRes.Error,
                    sqlRes.ElapsedMs
                });
            }
        }
        else
        {
            var batch = await dockerRunner.RunBatchInputsAsync(
                lang,
                req.ReferenceCode,
                cases.Select(c => (c.Input, c.TimeLimitMs, c.MemoryLimitMb)).ToList(),
                ct);

            for (var i = 0; i < batch.Count; i++)
            {
                var b = batch[i];
                maxMs = Math.Max(maxMs, b.ElapsedMs);
                if (b.Status == "Success") successCount++;
                results.Add(new
                {
                    Index = i,
                    b.Status,
                    ExpectedOutput = b.Status == "Success" ? OutputComparer.Normalize(b.Output) : cases[i].ExpectedOutput,
                    b.Error,
                    b.ElapsedMs
                });
            }
        }

        var recommendedTl = Math.Clamp((int)(Math.Ceiling(Math.Max(100, maxMs * 3.0) / 100.0) * 100), 500, 10000);
        return Ok(new
        {
            Total = cases.Count,
            SuccessCount = successCount,
            MaxElapsedMs = maxMs,
            RecommendedTimeLimitMs = recommendedTl,
            Results = results
        });
    }

    // Kiểm tra chất lượng bộ test & chạy kiểm chứng lời giải mẫu (phải AC hết trước khi lưu)
    [HttpPost("validate-tests")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> ValidateTestCases(
        [FromBody] ReferenceRunRequest req,
        [FromServices] DockerCodeRunner dockerRunner,
        [FromServices] SqlGraderService sqlGrader,
        CancellationToken ct)
    {
        var cases = (req.TestCases ?? new()).Take(25).ToList();
        var warnings = TestCaseSuggestionService.AnalyzeTestQuality(
            cases.Select(c => (c.Input, c.ExpectedOutput, c.IsHidden, c.Weight)));

        if (string.IsNullOrWhiteSpace(req.ReferenceCode) || cases.Count == 0)
            return Ok(new { RanReference = false, PassedCount = 0, TotalCount = cases.Count, Warnings = warnings, Results = Array.Empty<object>() });

        var lang = (req.Language ?? "").Trim().ToLowerInvariant();
        Enum.TryParse<OutputCompareMode>(req.CompareMode, true, out var cmpMode);
        if (cmpMode == OutputCompareMode.CustomChecker) cmpMode = OutputCompareMode.IgnoreTrailingWhitespace;

        var details = new List<object>(cases.Count);
        var passed = 0;

        if (lang == "sql")
        {
            for (var i = 0; i < cases.Count; i++)
            {
                var tc = cases[i];
                var sqlRes = await sqlGrader.RunSingleAsync(req.ReferenceCode, tc.Input, ct);
                var ok = sqlRes.Success && OutputComparer.AreEqual(sqlRes.Output, tc.ExpectedOutput, cmpMode, req.FloatEpsilon);
                if (ok) passed++;
                details.Add(new
                {
                    Index = i,
                    Passed = ok,
                    Status = !sqlRes.Success ? "RuntimeError" : ok ? "Accepted" : "WrongAnswer",
                    ActualOutput = OutputComparer.Normalize(sqlRes.Output),
                    ExpectedOutput = OutputComparer.Normalize(tc.ExpectedOutput),
                    sqlRes.Error,
                    sqlRes.ElapsedMs
                });
            }
        }
        else
        {
            var batch = await dockerRunner.RunBatchInputsAsync(
                lang,
                req.ReferenceCode,
                cases.Select(c => (c.Input, c.TimeLimitMs, c.MemoryLimitMb)).ToList(),
                ct);
            for (var i = 0; i < batch.Count; i++)
            {
                var b = batch[i];
                var ok = b.Status == "Success" && OutputComparer.AreEqual(b.Output, cases[i].ExpectedOutput, cmpMode, req.FloatEpsilon);
                if (ok) passed++;
                details.Add(new
                {
                    Index = i,
                    Passed = ok,
                    Status = b.Status != "Success" ? b.Status : ok ? "Accepted" : "WrongAnswer",
                    ActualOutput = OutputComparer.Normalize(b.Output),
                    ExpectedOutput = OutputComparer.Normalize(cases[i].ExpectedOutput),
                    b.Error,
                    b.ElapsedMs
                });
            }
        }

        if (passed < cases.Count)
            warnings.Insert(0, $"Lời giải mẫu chỉ qua {passed}/{cases.Count} test case — cần kiểm tra lại code mẫu hoặc Expected Output.");

        return Ok(new { RanReference = true, PassedCount = passed, TotalCount = cases.Count, Warnings = warnings, Results = details });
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
