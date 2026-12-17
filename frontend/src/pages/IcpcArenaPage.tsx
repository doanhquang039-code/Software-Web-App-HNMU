import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import api from '../utils/api';

interface Problem {
  id: number;
  title: string;
  difficulty: string;
  tags?: string;
  maxScore: number;
}

interface ExamItem {
  id: number;
  title: string;
  isPractice?: boolean;
}

export default function IcpcArenaPage() {
  const navigate = useNavigate();
  const [problems, setProblems] = useState<Problem[]>([]);
  const [exams, setExams] = useState<ExamItem[]>([]);
  const [diffFilter, setDiffFilter] = useState<'ALL' | 'Medium' | 'Hard'>('ALL');
  const [creatingContest, setCreatingContest] = useState(false);

  useEffect(() => {
    api.get('/api/bank/practice').then(r => setProblems(r.data)).catch(() => {});
    api.get('/api/exams').then(r => setExams(r.data)).catch(() => {});
  }, []);

  const icpcProblems = problems.filter(p => {
    if (diffFilter !== 'ALL' && p.difficulty !== diffFilter) return false;
    return true;
  });

  const startIcpcContest = async () => {
    setCreatingContest(true);
    try {
      const { data } = await api.post('/api/exams/mock', {
        subjectId: null,
        questionCount: 5,
        durationMinutes: 120
      });
      navigate(`/exams/${data.id}/take`);
    } catch (ex: any) {
      alert(ex?.response?.data || 'Không tạo được phòng luyện tập ICPC.');
    } finally {
      setCreatingContest(false);
    }
  };

  return (
    <div>
      {/* Banner Đấu trường ICPC */}
      <div className="portal-banner" style={{ background: 'linear-gradient(135deg, #1e293b 0%, #312e81 55%, #4f46e5 100%)' }}>
        <div>
          <div style={{ fontSize: '0.8rem', opacity: 0.85, fontWeight: 600 }}>🏆 ĐỘI TUYỂN TIN HỌC &amp; THUẬT TOÁN</div>
          <h2 style={{ fontSize: '1.45rem', fontWeight: 800, marginTop: 2 }}>Đấu trường Ôn luyện ICPC</h2>
          <p style={{ fontSize: '0.86rem', opacity: 0.9, marginTop: 4, maxWidth: 620 }}>
            Luyện tập các bài toán thuật toán theo chuẩn ICPC (AC + Penalty 20 phút/lần nộp sai), thi thử bộ đề 5 bài 120 phút và theo dõi bảng xếp hạng trực tiếp.
          </p>
        </div>
        <button className="btn" style={{ background: '#ffffff', color: '#312e81' }} onClick={startIcpcContest} disabled={creatingContest}>
          {creatingContest ? <span className="spinner" /> : '🚀 Thi thử Set ICPC (5 bài · 120 phút)'}
        </button>
      </div>

      {/* Bảng xếp hạng các kỳ thi ICPC / Kỳ thi mở */}
      {exams.length > 0 && (
        <div className="card" style={{ marginBottom: '1.25rem' }}>
          <h3 className="section-heading">📊 Bảng xếp hạng ICPC theo Kỳ thi</h3>
          <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap' }}>
            {exams.slice(0, 6).map(ex => (
              <Link key={ex.id} to={`/exams/${ex.id}/scoreboard`} className="btn btn-secondary btn-sm">
                🏅 {ex.title}
              </Link>
            ))}
          </div>
        </div>
      )}

      {/* Danh sách bài thuật toán ICPC */}
      <div className="card">
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1rem' }}>
          <h3 className="section-heading" style={{ marginBottom: 0 }}>🧩 Kho bài Thuật toán luyện đội tuyển ({icpcProblems.length})</h3>
          <div style={{ display: 'flex', gap: '0.4rem' }}>
            {(['ALL', 'Medium', 'Hard'] as const).map(d => (
              <button
                key={d}
                className={`btn btn-sm ${diffFilter === d ? 'btn-primary' : 'btn-secondary'}`}
                onClick={() => setDiffFilter(d)}
              >
                {d === 'ALL' ? 'Tất cả' : d}
              </button>
            ))}
          </div>
        </div>

        <div style={{ overflowX: 'auto' }}>
          <table className="data-table">
            <thead>
              <tr>
                <th>Mã bài</th>
                <th>Tên bài toán</th>
                <th>Chủ đề</th>
                <th>Độ khó</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {icpcProblems.map((p, idx) => (
                <tr key={p.id}>
                  <td><span className="badge badge-purple mono">{String.fromCharCode(65 + (idx % 26))}{idx >= 26 ? Math.floor(idx / 26) : ''}</span></td>
                  <td style={{ fontWeight: 600 }}>{p.title}</td>
                  <td style={{ color: '#64748b' }}>{p.tags || 'Algorithms'}</td>
                  <td>
                    <span className={`badge ${p.difficulty === 'Easy' ? 'badge-green' : p.difficulty === 'Medium' ? 'badge-yellow' : 'badge-red'}`}>
                      {p.difficulty}
                    </span>
                  </td>
                  <td>
                    <Link to={`/practice?questionId=${p.id}`} className="btn btn-primary btn-sm">⚡ Giải bài</Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}

