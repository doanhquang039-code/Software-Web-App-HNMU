import { useCallback, useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import api from '../utils/api';
import { downloadCsv } from '../utils/csv';

interface ProblemCell {
  questionId: number;
  questionTitle: string;
  solved: boolean;
  attemptsBeforeAc: number;
  penaltyMinutes: number;
}

interface ScoreboardRow {
  rank: number;
  studentId: number;
  studentName: string;
  solvedCount: number;
  totalPenaltyMinutes: number;
  problems: ProblemCell[];
}

interface ScoreboardResponse {
  id: number;
  title: string;
  questions: { id: number; title: string }[];
  rows: ScoreboardRow[];
}

export default function ScoreboardPage() {
  const { id } = useParams();
  const [data, setData] = useState<ScoreboardResponse | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(() => {
    api.get(`/api/exams/${id}/scoreboard`)
      .then(r => setData(r.data))
      .finally(() => setLoading(false));
  }, [id]);

  useEffect(() => {
    load();
    const timer = setInterval(load, 10000); // Tự cập nhật mỗi 10s
    return () => clearInterval(timer);
  }, [load]);

  if (loading) return <div style={{ textAlign: 'center', padding: '3rem' }}><span className="spinner" /></div>;
  if (!data) return <div className="card">Không tải được bảng xếp hạng.</div>;

  const exportScoreboardCsv = () => {
    if (!data) return;
    const headers = [
      'Rank', 'StudentId', 'StudentName', 'SolvedCount', 'TotalPenaltyMinutes',
      ...data.questions.map((q, i) => `Bai ${String.fromCharCode(65 + i)} - ${q.title}`)
    ];
    const rows = data.rows.map(r => [
      r.rank, r.studentId, r.studentName, r.solvedCount, r.totalPenaltyMinutes,
      ...r.problems.map(p => p.solved ? `+${p.penaltyMinutes}(${p.attemptsBeforeAc})` : p.attemptsBeforeAc > 0 ? `-${p.attemptsBeforeAc}` : '')
    ]);
    downloadCsv(`icpc-scoreboard-exam-${data.id}.csv`, headers, rows);
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1.25rem', flexWrap: 'wrap', gap: '0.75rem' }}>
        <h2 className="page-title" style={{ marginBottom: 0 }}>🏆 Bảng xếp hạng ICPC — {data.title}</h2>
        <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
          <button className="btn btn-success btn-sm" onClick={exportScoreboardCsv} disabled={data.rows.length === 0}>
            📥 Xuất CSV
          </button>
          <button className="btn btn-secondary btn-sm" onClick={load}>🔄 Làm mới</button>
          <Link to="/exams" className="btn btn-primary btn-sm">← Quay lại</Link>
        </div>
      </div>

      <div className="card" style={{ overflowX: 'auto' }}>
        {data.rows.length === 0 ? (
          <div style={{ color: '#64748b', textAlign: 'center', padding: '1.5rem' }}>
            Chưa có thí sinh nào nộp bài trong kỳ thi này.
          </div>
        ) : (
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.86rem' }}>
            <thead>
              <tr style={{ borderBottom: '2px solid #e2e8f0', color: '#475569' }}>
                <th style={{ padding: '0.6rem', textAlign: 'center' }}>Hạng</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Thí sinh</th>
                <th style={{ padding: '0.6rem', textAlign: 'center' }}>AC</th>
                <th style={{ padding: '0.6rem', textAlign: 'center' }}>Penalty (phút)</th>
                {data.questions.map((q, i) => (
                  <th key={q.id} style={{ padding: '0.6rem', textAlign: 'center' }} title={q.title}>
                    Bài {String.fromCharCode(65 + i)}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {data.rows.map(r => (
                <tr key={r.studentId} style={{ borderBottom: '1px solid #f1f5f9' }}>
                  <td style={{ padding: '0.6rem', textAlign: 'center', fontWeight: 800 }}>
                    {r.rank === 1 ? '🥇' : r.rank === 2 ? '🥈' : r.rank === 3 ? '🥉' : r.rank}
                  </td>
                  <td style={{ padding: '0.6rem', fontWeight: 600 }}>{r.studentName}</td>
                  <td style={{ padding: '0.6rem', textAlign: 'center', fontWeight: 700, color: '#2563eb' }}>{r.solvedCount}</td>
                  <td style={{ padding: '0.6rem', textAlign: 'center', fontWeight: 600 }}>{r.totalPenaltyMinutes}</td>
                  {r.problems.map(p => (
                    <td key={p.questionId} style={{ padding: '0.45rem', textAlign: 'center' }}>
                      {p.solved ? (
                        <span className="badge badge-green">
                          +{p.penaltyMinutes} {p.attemptsBeforeAc > 0 ? `(${p.attemptsBeforeAc})` : ''}
                        </span>
                      ) : p.attemptsBeforeAc > 0 ? (
                        <span className="badge badge-red">-{p.attemptsBeforeAc}</span>
                      ) : (
                        <span style={{ color: '#cbd5e1' }}>·</span>
                      )}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
}

