using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/bank")]
public class QuestionBankController : ControllerBase
{
    private readonly AppDbContext _db;
    public QuestionBankController(AppDbContext db) => _db = db;

    public record BankTestCaseDto(string Input, string ExpectedOutput, bool IsHidden = true, int TimeLimitMs = 2000, int MemoryLimitMb = 256);
    public record CreateBankQuestionRequest(
        string Title,
        string Content,
        int? SubjectId,
        string Difficulty = "Easy",
        string? Tags = null,
        decimal MaxScore = 10m,
        List<BankTestCaseDto>? TestCases = null);

    [HttpGet("questions")]
    [Authorize(Roles = "Teacher,Admin")]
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
            .Select(q => new
            {
                q.Id, q.Title,
                Type = q.Type.ToString(),
                Difficulty = q.Difficulty.ToString(),
                q.Tags, q.MaxScore,
                TestCaseCount = q.TestCases.Count
            })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost("questions")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> CreateBankQuestion([FromBody] CreateBankQuestionRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<QuestionDifficulty>(req.Difficulty, true, out var diff))
            return BadRequest("Độ khó phải là Easy, Medium hoặc Hard.");

        var q = new Question
        {
            Title = req.Title,
            Content = req.Content,
            SubjectId = req.SubjectId,
            Type = QuestionType.Code,
            Difficulty = diff,
            Tags = req.Tags,
            IsInBank = true,
            MaxScore = req.MaxScore
        };

        if (req.TestCases is not null)
        {
            foreach (var tc in req.TestCases)
            {
                q.TestCases.Add(new TestCase
                {
                    Input = tc.Input,
                    ExpectedOutput = tc.ExpectedOutput,
                    IsHidden = tc.IsHidden,
                    TimeLimitMs = tc.TimeLimitMs,
                    MemoryLimitMb = tc.MemoryLimitMb
                });
            }
        }

        _db.Questions.Add(q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { q.Id, q.Title, Difficulty = q.Difficulty.ToString(), TestCaseCount = q.TestCases.Count });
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

