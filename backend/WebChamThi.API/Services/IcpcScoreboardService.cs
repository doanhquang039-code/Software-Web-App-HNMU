using WebChamThi.API.Models;

namespace WebChamThi.API.Services;

public record IcpcProblemCell(
    int QuestionId,
    string QuestionTitle,
    bool Solved,
    int AttemptsBeforeAc,
    int PenaltyMinutes);

public record IcpcScoreboardRow(
    int Rank,
    int StudentId,
    string StudentName,
    int SolvedCount,
    int TotalPenaltyMinutes,
    List<IcpcProblemCell> Problems);

public static class IcpcScoreboardService
{
    private const int PenaltyPerWrongAttempt = 20;

    public static List<IcpcScoreboardRow> Compute(
        DateTime examStartTime,
        IEnumerable<(int Id, string Title)> examQuestions,
        IEnumerable<(int StudentId, string StudentName, int QuestionId, SubmissionStatus Status, DateTime SubmittedAt)> submissions)
    {
        var qList = examQuestions.ToList();
        var byStudent = submissions.GroupBy(s => new { s.StudentId, s.StudentName });

        var rawRows = new List<(int StudentId, string StudentName, int Solved, int Penalty, List<IcpcProblemCell> Cells)>();

        foreach (var sg in byStudent)
        {
            var solvedCount = 0;
            var totalPenalty = 0;
            var cells = new List<IcpcProblemCell>();

            foreach (var q in qList)
            {
                var qSubs = sg.Where(x => x.QuestionId == q.Id).OrderBy(x => x.SubmittedAt).ToList();
                var firstAc = qSubs.FirstOrDefault(x => x.Status == SubmissionStatus.Accepted);

                if (firstAc.QuestionId != 0)
                {
                    var wrongBefore = qSubs.Count(x =>
                        x.SubmittedAt < firstAc.SubmittedAt &&
                        x.Status is not SubmissionStatus.Pending and not SubmissionStatus.Grading);

                    var acMinutes = (int)Math.Max(0, (firstAc.SubmittedAt - examStartTime).TotalMinutes);
                    var penalty = acMinutes + wrongBefore * PenaltyPerWrongAttempt;

                    solvedCount++;
                    totalPenalty += penalty;
                    cells.Add(new IcpcProblemCell(q.Id, q.Title, true, wrongBefore, penalty));
                }
                else
                {
                    var wrongCount = qSubs.Count(x =>
                        x.Status is not SubmissionStatus.Pending and not SubmissionStatus.Grading);
                    cells.Add(new IcpcProblemCell(q.Id, q.Title, false, wrongCount, 0));
                }
            }

            rawRows.Add((sg.Key.StudentId, sg.Key.StudentName, solvedCount, totalPenalty, cells));
        }

        return rawRows
            .OrderByDescending(r => r.Solved)
            .ThenBy(r => r.Penalty)
            .Select((r, idx) => new IcpcScoreboardRow(idx + 1, r.StudentId, r.StudentName, r.Solved, r.Penalty, r.Cells))
            .ToList();
    }
}

