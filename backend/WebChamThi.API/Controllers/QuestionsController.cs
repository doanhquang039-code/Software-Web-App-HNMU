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
    private readonly Services.DataScopeService _scope;

    public QuestionsController(AppDbContext db, Services.DataScopeService? scope = null)
    {
        _db = db;
        _scope = scope ?? new Services.DataScopeService(db);
    }

    public record CreateTestCaseRequest(
        string Input, string ExpectedOutput,
        bool IsHidden = true, int TimeLimitMs = 2000, int MemoryLimitMb = 256, decimal Weight = 1m);

    [HttpPost("{questionId:int}/testcases")]
    public async Task<IActionResult> AddTestCase(int questionId, [FromBody] CreateTestCaseRequest req, CancellationToken ct)
    {
        var q = await _db.Questions.FirstOrDefaultAsync(x => x.Id == questionId, ct);
        if (q is null) return NotFound();
        var uidStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (q.ExamId.HasValue && int.TryParse(uidStr, out var uid)
            && !await _scope.CanManageExamAsync(uid, role, q.ExamId.Value, ct))
            return Forbid();

        var tc = new TestCase
        {
            QuestionId = questionId,
            Input = req.Input,
            ExpectedOutput = req.ExpectedOutput,
            IsHidden = req.IsHidden,
            TimeLimitMs = req.TimeLimitMs,
            MemoryLimitMb = req.MemoryLimitMb,
            Weight = req.Weight > 0 ? req.Weight : 1m
        };
        q.TestVersion++;
        _db.TestCases.Add(tc);
        await _db.SaveChangesAsync(ct);
        return Ok(new { tc.Id, q.TestVersion });
    }
}

