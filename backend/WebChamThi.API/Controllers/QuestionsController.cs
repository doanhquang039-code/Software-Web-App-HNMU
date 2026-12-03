using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Route("api/questions")]
[Authorize(Roles = "Teacher,Admin")]
public class QuestionsController : ControllerBase
{
    private readonly AppDbContext _db;
    public QuestionsController(AppDbContext db) => _db = db;

    public record CreateTestCaseRequest(
        string Input, string ExpectedOutput,
        bool IsHidden = true, int TimeLimitMs = 2000, int MemoryLimitMb = 256);

    [HttpPost("{questionId:int}/testcases")]
    public async Task<IActionResult> AddTestCase(int questionId, [FromBody] CreateTestCaseRequest req, CancellationToken ct)
    {
        if (!await _db.Questions.AnyAsync(q => q.Id == questionId, ct)) return NotFound();
        var tc = new TestCase
        {
            QuestionId = questionId,
            Input = req.Input,
            ExpectedOutput = req.ExpectedOutput,
            IsHidden = req.IsHidden,
            TimeLimitMs = req.TimeLimitMs,
            MemoryLimitMb = req.MemoryLimitMb
        };
        _db.TestCases.Add(tc);
        await _db.SaveChangesAsync(ct);
        return Ok(new { tc.Id });
    }
}

