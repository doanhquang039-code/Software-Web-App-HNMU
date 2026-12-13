import { useEffect, useState } from 'react';
import api from '../utils/api';
import SubmissionDetailsBox from '../components/SubmissionDetailsBox';

interface SubmissionHistory {
  id: number;
  questionId: number;
  questionTitle: string;
  language?: string;
  sourceCode?: string;
  status: string;
  score: number | null;
  executionTimeMs?: number;
  submittedAt: string;
}

export default function SubmissionsHistoryPage() {
  const [list, setList] = useState<SubmissionHistory[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectedCode, setSelectedCode] = useState<SubmissionHistory | null>(null);

  useEffect(() => {
    api.get('/api/submissions/my').then(r => setList(r.data)).finally(() => setLoading(false));
  }, []);

  const statusBadge = (s: string) =>
    s === 'Accepted' || s === 'Completed' ? 'badge-green'
      : s === 'Pending' || s === 'Grading' ? 'badge-blue'
      : s === 'TimeLimitExceeded' || s === 'AiGradedPendingReview' ? 'badge-yellow'
      : 'badge-red';

  return (
    <div>
      <h2 className="page-title">📜 Lịch sử nộp bài của tôi</h2>

      {loading ? (
        <div style={{ textAlign: 'center', padding: '2rem' }}><span className="spinner" /></div>
      ) : list.length === 0 ? (
        <div className="card" style={{ textAlign: 'center', color: '#64748b' }}>
          Bạn chưa nộp bài nào. Hãy vào mục Ôn luyện hoặc Kỳ thi để bắt đầu!
        </div>
      ) : (
        <div className="card">
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.875rem' }}>
            <thead>
              <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Bài tập</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Ngôn ngữ</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Trạng thái</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Điểm</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Thời gian</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}>Ngày nộp</th>
                <th style={{ padding: '0.6rem', textAlign: 'left' }}></th>
              </tr>
            </thead>
            <tbody>
              {list.map(item => (
                <tr key={item.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                  <td style={{ padding: '0.6rem', fontWeight: 600 }}>{item.questionTitle}</td>
                  <td style={{ padding: '0.6rem' }}>{item.language || '-'}</td>
                  <td style={{ padding: '0.6rem' }}>
                    <span className={`badge ${statusBadge(item.status)}`}>{item.status}</span>
                  </td>
                  <td style={{ padding: '0.6rem', fontWeight: 700 }}>{item.score ?? '-'}</td>
                  <td style={{ padding: '0.6rem', color: '#64748b' }}>
                    {item.executionTimeMs !== undefined && item.executionTimeMs !== null ? `${item.executionTimeMs}ms` : '-'}
                  </td>
                  <td style={{ padding: '0.6rem', color: '#64748b' }}>
                    {new Date(item.submittedAt).toLocaleString('vi-VN')}
                  </td>
                  <td style={{ padding: '0.6rem' }}>
                    {item.sourceCode && (
                      <button className="btn btn-secondary btn-sm" onClick={() => setSelectedCode(item)}>
                        Xem code
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {selectedCode && (
        <div className="card" style={{ marginTop: '1rem' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.75rem' }}>
            <strong>Code bài #{selectedCode.id} — {selectedCode.questionTitle} ({selectedCode.language})</strong>
            <button className="btn btn-secondary btn-sm" onClick={() => setSelectedCode(null)}>Đóng</button>
          </div>
          <pre style={{ background: '#0f172a', color: '#e2e8f0', padding: '1rem', borderRadius: 10, overflowX: 'auto', fontSize: '0.85rem' }}>
            {selectedCode.sourceCode}
          </pre>
          <SubmissionDetailsBox submissionId={selectedCode.id} />
        </div>
      )}
    </div>
  );
}

