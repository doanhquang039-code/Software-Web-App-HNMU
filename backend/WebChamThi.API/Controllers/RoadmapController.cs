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
public class RoadmapController : ControllerBase
{
    private readonly AppDbContext _db;
    public RoadmapController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetMyRoadmap(CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var bankQuestions = await _db.Questions.AsNoTracking()
            .Where(q => q.IsInBank && q.Type == QuestionType.Code)
            .Select(q => new { q.Id, q.Title, q.Difficulty, q.Tags, q.MaxScore })
            .ToListAsync(ct);

        var acceptedIds = (await _db.Submissions.AsNoTracking()
            .Where(s => s.StudentId == uid && s.Status == SubmissionStatus.Accepted)
            .Select(s => s.QuestionId)
            .Distinct()
            .ToListAsync(ct))
            .ToHashSet();

        // Thống kê theo từng chủ đề (Tags)
        var topicStats = bankQuestions
            .SelectMany(q => (string.IsNullOrWhiteSpace(q.Tags) ? "General" : q.Tags)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(tag => new { Tag = tag, Question = q }))
            .GroupBy(x => x.Tag, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var total = g.Select(x => x.Question.Id).Distinct().Count();
                var solved = g.Where(x => acceptedIds.Contains(x.Question.Id))
                              .Select(x => x.Question.Id).Distinct().Count();
                var pct = total > 0 ? (int)Math.Round(solved * 100.0 / total) : 0;
                return new
                {
                    Topic = g.Key,
                    TotalQuestions = total,
                    SolvedQuestions = solved,
                    MasteryPercent = pct,
                    Level = pct >= 70 ? "Strong" : "NeedsPractice"
                };
            })
            .OrderBy(t => t.MasteryPercent)
            .ToList();

        var weakTopics = topicStats
            .Where(t => t.Level == "NeedsPractice")
            .Select(t => t.Topic)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Đề xuất các bài chưa giải: ưu tiên thuộc chủ đề yếu, từ Easy -> Medium -> Hard
        var recommended = bankQuestions
            .Where(q => !acceptedIds.Contains(q.Id))
            .Select(q =>
            {
                var tags = (q.Tags ?? "General")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var isWeak = tags.Any(t => weakTopics.Contains(t));
                return new
                {
                    q.Id,
                    q.Title,
                    Difficulty = q.Difficulty.ToString(),
                    DifficultyOrder = (int)q.Difficulty,
                    q.Tags,
                    q.MaxScore,
                    Reason = isWeak ? "Cần củng cố chủ đề yếu" : "Mở rộng kiến thức"
                };
            })
            .OrderByDescending(x => x.Reason == "Cần củng cố chủ đề yếu")
            .ThenBy(x => x.DifficultyOrder)
            .Select(x => new { x.Id, x.Title, x.Difficulty, x.Tags, x.MaxScore, x.Reason })
            .ToList();

        return Ok(new
        {
            TotalBankQuestions = bankQuestions.Count,
            SolvedCount = acceptedIds.Count(id => bankQuestions.Any(q => q.Id == id)),
            Topics = topicStats,
            RecommendedProblems = recommended
        });
    }
}

