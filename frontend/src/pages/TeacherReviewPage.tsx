import { useEffect, useState } from 'react';
import api from '../utils/api';
import { downloadCsv } from '../utils/csv';

interface PendingReview {
  id: number; questionTitle: string; maxScore: number; studentId: number;
  essayAnswer: string; originalAiScore: number; suggestedScore: number;
  aiFeedbackJson: string; submittedAt: string;
}

interface ComparisonRow {
  id: number; questionTitle: string; studentId: number;
  aiScore: number | null; teacherScore: number | null; diff: number; submittedAt: string;
}

export default function TeacherReviewPage() {
  const [list, setList] = useState<PendingReview[]>([]);
  const [comparison, setComparison] = useState<ComparisonRow[]>([]);
  const [scores, setScores] = useState<Record<number, string>>({});
  const [loading, setLoading] = useState(true);
  const [approving, setApproving] = useState<number | null>(null);
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');

  const loadAll = () => {
    setLoading(true);
    Promise.all([
      api.get('/api/teacher/reviews/pending').then(r => setList(r.data)),
      api.get('/api/teacher/reviews/comparison').then(r => setComparison(r.data)).catch(() => {})
    ]).finally(() => setLoading(false));
  };

  useEffect(() => {
    let active = true;
    Promise.all([
      api.get('/api/teacher/reviews/pending').then(r => { if (active) setList(r.data); }),
      api.get('/api/teacher/reviews/comparison').then(r => { if (active) setComparison(r.data); }).catch(() => {})
    ]).finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, []);

  const approve = async (id: number) => {
    const score = parseFloat(scores[id] ?? '');
    if (isNaN(score)) return alert('Nhập điểm hợp lệ.');
    setApproving(id);
    setMsg(''); setErr('');
    try {
      await api.post(`/api/teacher/reviews/${id}/approve`, { finalScore: score });
      setMsg(`✅ Đã chốt điểm bài #${id} = ${score}`);
      loadAll();
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể duyệt điểm bài nộp này.');
    } finally {
      setApproving(null);
    }
  };

  const exportComparisonCsv = () => {
    downloadCsv(
      'so-sanh-diem-ai-vs-gv.csv',
      ['SubmissionId', 'QuestionTitle', 'StudentId', 'AiScore', 'TeacherScore', 'Diff', 'SubmittedAt'],
      comparison.map(c => [c.id, c.questionTitle, c.studentId, c.aiScore ?? '', c.teacherScore ?? '', c.diff, c.submittedAt])
    );
  };

  return (
    <div>
      <h2 className="page-title">✅ Duyệt điểm tự luận (AI Rubric &amp; Human-in-the-loop)</h2>
      {msg && <div className="alert alert-info">{msg}</div>}
      {err && <div className="alert alert-error">{err}</div>}
      {loading ? <div style={{ textAlign: 'center' }}><span className="spinner" /></div>
        : list.length === 0
          ? <div className="card" style={{ textAlign: 'center', color: '#64748b' }}>Không có bài chờ duyệt.</div>
          : list.map(item => {
            const ai = (() => { try { return JSON.parse(item.aiFeedbackJson); } catch { return null; } })();
            return (
              <div key={item.id} className="review-card">
                <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.5rem', flexWrap: 'wrap', gap: '0.5rem' }}>
                  <strong>{item.questionTitle} (Tối đa: {item.maxScore}đ)</strong>
                  <span style={{ fontSize: '0.8rem', color: '#64748b' }}>
                    SV #{item.studentId} · {new Date(item.submittedAt).toLocaleString('vi-VN')}
                  </span>
                </div>
                <div style={{ fontSize: '0.8rem', color: '#94a3b8', marginBottom: '0.5rem' }}>📄 Bài làm thí sinh:</div>
                <div className="review-answer">{item.essayAnswer}</div>
                {ai && (
                  <div className="review-ai-hint">
                    <div>
                      🤖 AI gợi ý: <strong>{item.originalAiScore}đ</strong> — {ai.summary}
                    </div>
                    {ai.modelVersion && (
                      <div style={{ marginTop: '0.3rem', fontSize: '0.75rem', opacity: 0.85 }}>
                        Model: <code>{ai.modelVersion}</code>
                        {ai.rubric && <> · Rubric: <code>{ai.rubric}</code></>}
                      </div>
                    )}
                  </div>
                )}
                <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center' }}>
                  <input type="number" step="0.5" placeholder={`Điểm (AI: ${item.suggestedScore})`}
                    className="form-input" style={{ width: 170 }}
                    value={scores[item.id] ?? ''}
                    onChange={e => setScores(prev => ({ ...prev, [item.id]: e.target.value }))} />
                  <button className="btn btn-success btn-sm"
                    disabled={approving === item.id}
                    onClick={() => approve(item.id)}>
                    {approving === item.id ? <span className="spinner" /> : '✅ Duyệt điểm'}
                  </button>
                </div>
              </div>
            );
          })}

      {/* Bảng so sánh Điểm AI vs Điểm Giáo viên */}
      <div className="card" style={{ marginTop: '1.5rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.75rem', flexWrap: 'wrap', marginBottom: '0.75rem' }}>
          <h3 className="section-heading" style={{ marginBottom: 0 }}>📊 So sánh Điểm AI gợi ý vs Điểm Giáo viên duyệt</h3>
          <button className="btn btn-success btn-sm" onClick={exportComparisonCsv} disabled={comparison.length === 0}>
            📥 Xuất CSV
          </button>
        </div>
        {comparison.length === 0 ? (
          <div style={{ color: '#64748b', fontSize: '0.88rem' }}>Chưa có bài tự luận nào đã duyệt để so sánh.</div>
        ) : (
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.86rem' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Bài tập</th>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>SV</th>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Điểm AI</th>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Điểm Giáo viên</th>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Chênh lệch</th>
              </tr>
            </thead>
            <tbody>
              {comparison.map(c => (
                <tr key={c.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                  <td style={{ padding: '0.5rem', fontWeight: 600 }}>{c.questionTitle}</td>
                  <td style={{ padding: '0.5rem' }}>#{c.studentId}</td>
                  <td style={{ padding: '0.5rem' }}>{c.aiScore ?? '-'}</td>
                  <td style={{ padding: '0.5rem', fontWeight: 700, color: '#2563eb' }}>{c.teacherScore ?? '-'}</td>
                  <td style={{ padding: '0.5rem' }}>
                    <span className={`badge ${c.diff === 0 ? 'badge-green' : 'badge-yellow'}`}>
                      {c.diff > 0 ? `+${c.diff}` : c.diff}
                    </span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </div>
  );
}
