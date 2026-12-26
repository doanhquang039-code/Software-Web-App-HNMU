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
    public async Task<IActionResult> GetMyRoadmap([FromQuery] string goal = "pass", CancellationToken ct = default)
    {
        var uid = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var normalizedGoal = string.Equals(goal, "high", StringComparison.OrdinalIgnoreCase) ? "high" : "pass";

        var bankQuestions = await _db.Questions.AsNoTracking()
            .Where(q => q.IsInBank && q.Type == QuestionType.Code)
            .Select(q => new { q.Id, q.Title, q.Difficulty, q.Tags, q.MaxScore })
            .ToListAsync(ct);

        var mySubs = await _db.Submissions.AsNoTracking()
            .Where(s => s.StudentId == uid)
            .Select(s => new
            {
                s.QuestionId,
                s.Status,
                s.Score,
                s.SubmittedAt,
                s.AssignmentId,
                ExamId = s.Question.ExamId,
                ExamTitle = s.Question.Exam != null ? s.Question.Exam.Title : null,
                IsPractice = s.Question.Exam != null ? s.Question.Exam.IsPractice : true,
                IsPublished = s.Question.Exam == null || s.Question.Exam.IsPractice || s.Question.Exam.IsScorePublished,
                QuestionTitle = s.Question.Title,
                MaxScore = s.Question.MaxScore
            })
            .ToListAsync(ct);

        var acceptedIds = mySubs
            .Where(s => s.Status == SubmissionStatus.Accepted && s.IsPublished)
            .Select(s => s.QuestionId)
            .Distinct()
            .ToHashSet();

        // Thống kê bài thi thử, kiểm tra trên lớp đã công bố và bài tập Assignment đã nộp
        var assessedSubs = mySubs
            .Where(s => (s.ExamId.HasValue || s.AssignmentId.HasValue) && s.Score.HasValue && s.IsPublished)
            .OrderByDescending(s => s.SubmittedAt)
            .Take(10)
            .Select(s => new
            {
                Source = s.AssignmentId.HasValue ? "Assignment / Lab" : (s.IsPractice ? "Thi thử (Mock)" : "Kiểm tra trên lớp"),
                Title = s.ExamTitle ?? s.QuestionTitle,
                Score = s.Score!.Value,
                s.MaxScore,
                s.SubmittedAt
            })
            .ToList();

        var avgRatio = assessedSubs.Count > 0
            ? assessedSubs.Average(a => a.MaxScore > 0 ? (double)(a.Score / a.MaxScore) * 10.0 : 0.0)
            : (bankQuestions.Count > 0 ? (acceptedIds.Count * 10.0 / bankQuestions.Count) : 0.0);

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
                    Level = pct >= (normalizedGoal == "high" ? 80 : 60) ? "Strong" : "NeedsPractice"
                };
            })
            .OrderBy(t => t.MasteryPercent)
            .ToList();

        var weakTopics = topicStats
            .Where(t => t.Level == "NeedsPractice")
            .Select(t => t.Topic)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Đề xuất bài tập theo mục tiêu:
        // - goal=pass: ưu tiên chủ đề yếu + độ khó Easy trước, sau đó Medium để chắc điểm qua môn (>= 5.0)
        // - goal=high: ưu tiên Medium & Hard để lấy điểm 8.5 - 10 và thi ICPC
        var recommendedQuery = bankQuestions
            .Where(q => !acceptedIds.Contains(q.Id))
            .Select(q =>
            {
                var tags = (q.Tags ?? "General")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var isWeak = tags.Any(t => weakTopics.Contains(t));

                string reason;
                int priority;
                if (normalizedGoal == "high")
                {
                    var isAdvanced = q.Difficulty is QuestionDifficulty.Hard or QuestionDifficulty.Medium;
                    priority = (isAdvanced ? 10 : 0) + (isWeak ? 5 : 0) + (int)q.Difficulty;
                    reason = q.Difficulty == QuestionDifficulty.Hard
                        ? "Nâng điểm 9–10 & tư duy ICPC"
                        : isWeak ? "Củng cố chủ đề còn thiếu để đạt ≥ 8.5đ" : "Tối ưu thuật toán lấy điểm cao";
                }
                else
                {
                    priority = (isWeak ? 20 : 0) + (10 - (int)q.Difficulty * 3);
                    reason = isWeak
                        ? "Lấp lỗ hổng kiến thức nền tảng (Ưu tiên qua môn)"
                        : "Bài tập cơ bản giúp giữ vững điểm ≥ 5.0";
                }

                return new
                {
                    q.Id,
                    q.Title,
                    Difficulty = q.Difficulty.ToString(),
                    DifficultyOrder = (int)q.Difficulty,
                    q.Tags,
                    q.MaxScore,
                    Priority = priority,
                    Reason = reason
                };
            });

        var recommended = (normalizedGoal == "high"
            ? recommendedQuery.OrderByDescending(x => x.Priority).ThenByDescending(x => x.DifficultyOrder)
            : recommendedQuery.OrderByDescending(x => x.Priority).ThenBy(x => x.DifficultyOrder))
            .Select(x => new { x.Id, x.Title, x.Difficulty, x.Tags, x.MaxScore, x.Reason })
            .ToList();

        var advice = normalizedGoal == "high"
            ? "Tập trung hoàn thành 80%+ các chủ đề yếu, luyện bài Medium/Hard và làm đề thi thử để giữ mức ≥ 8.5đ."
            : "Ưu tiên giải hết các bài Easy ở những chủ đề còn yếu và làm ít nhất 1 đề thi thử để chắc chắn qua môn (≥ 5.0đ).";

        return Ok(new
        {
            Goal = normalizedGoal,
            EstimatedScore10 = Math.Round(avgRatio, 1),
            TotalBankQuestions = bankQuestions.Count,
            SolvedCount = acceptedIds.Count(id => bankQuestions.Any(q => q.Id == id)),
            StudyAdvice = advice,
            RecentAssessments = assessedSubs,
            Topics = topicStats,
            RecommendedProblems = recommended
        });
    }
}
