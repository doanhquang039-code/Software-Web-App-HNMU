import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import api from '../utils/api';
import { useI18n } from '../utils/i18n';

interface TopicStat {
  topic: string;
  totalQuestions: number;
  solvedQuestions: number;
  masteryPercent: number;
  level: string;
}

interface RecommendedProblem {
  id: number;
  title: string;
  difficulty: string;
  tags?: string;
  maxScore: number;
  reason: string;
}

interface RecentAssessment {
  source: string;
  title: string;
  score: number;
  maxScore: number;
  submittedAt: string;
}

interface RoadmapData {
  goal: string;
  estimatedScore10: number;
  totalBankQuestions: number;
  solvedCount: number;
  studyAdvice: string;
  recentAssessments: RecentAssessment[];
  topics: TopicStat[];
  recommendedProblems: RecommendedProblem[];
}

export default function RoadmapPage() {
  const { t } = useI18n();
  const [goal, setGoal] = useState<'pass' | 'high'>('pass');
  const [data, setData] = useState<RoadmapData | null>(null);
  const [loadedGoal, setLoadedGoal] = useState<'pass' | 'high' | null>(null);

  useEffect(() => {
    let active = true;
    api.get(`/api/roadmap?goal=${goal}`)
      .then(r => { if (active) setData(r.data); })
      .finally(() => { if (active) setLoadedGoal(goal); });
    return () => { active = false; };
  }, [goal]);

  if (loadedGoal !== goal) return <div style={{ textAlign: 'center', padding: '3rem' }}><span className="spinner" /></div>;
  if (!data) return <div className="card">Không tải được lộ trình ôn luyện.</div>;

  const overallPct = data.totalBankQuestions > 0
    ? Math.round((data.solvedCount / data.totalBankQuestions) * 100)
    : 0;

  const diffBadge = (d: string) =>
    d === 'Easy' ? 'badge-green' : d === 'Medium' ? 'badge-yellow' : 'badge-red';

  const targetScore = goal === 'high' ? 8.5 : 5.0;
  const isOnTrack = data.estimatedScore10 >= targetScore;

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1.15rem' }}>
        <h2 className="page-title" style={{ marginBottom: 0 }}>🎯 {t('studyPlanTitle')}</h2>
        <div style={{ display: 'flex', gap: '0.5rem' }}>
          <button
            className={`btn btn-sm ${goal === 'pass' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setGoal('pass')}
          >
            🎓 Mục tiêu Qua môn (≥ 5.0đ)
          </button>
          <button
            className={`btn btn-sm ${goal === 'high' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setGoal('high')}
          >
            🏆 Mục tiêu Điểm cao (≥ 8.5đ)
          </button>
        </div>
      </div>

      {/* Đánh giá năng lực hiện tại + Lời khuyên theo mục tiêu */}
      <div className="stat-grid" style={{ marginBottom: '1.25rem' }}>
        <div className="stat-card">
          <div className="stat-icon" style={{ background: isOnTrack ? '#dcfce7' : '#fef3c7', color: isOnTrack ? '#16a34a' : '#d97706' }}>
            {isOnTrack ? '✅' : '📈'}
          </div>
          <div>
            <div className="stat-val">{data.estimatedScore10} / 10</div>
            <div className="stat-label">Năng lực ước lượng (Mục tiêu ≥ {targetScore})</div>
          </div>
        </div>
        <div className="stat-card">
          <div className="stat-icon" style={{ background: '#eff6ff', color: '#2563eb' }}>💻</div>
          <div>
            <div className="stat-val">{data.solvedCount}/{data.totalBankQuestions}</div>
            <div className="stat-label">Bài tập đã giải ({overallPct}%)</div>
          </div>
        </div>
        <div className="stat-card">
          <div className="stat-icon" style={{ background: '#f0fdfa', color: '#0d9488' }}>🧪</div>
          <div>
            <div className="stat-val">{data.recentAssessments?.length ?? 0}</div>
            <div className="stat-label">Bài thi thử &amp; kiểm tra đã nộp</div>
          </div>
        </div>
      </div>

      <div className="alert alert-info" style={{ marginBottom: '1.25rem' }}>
        <strong>💡 Chiến lược đề xuất:</strong> {data.studyAdvice}
      </div>

      {/* Tiến độ tổng thể + Chủ đề */}
      <div className="card" style={{ marginBottom: '1.25rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.5rem' }}>
          <strong>{t('studyPlanOverall')}</strong>
          <span style={{ fontWeight: 700, color: 'var(--accent)' }}>
            {data.solvedCount}/{data.totalBankQuestions} ({overallPct}%)
          </span>
        </div>
        <div className="progress-track" style={{ marginBottom: '1rem' }}>
          <div className="progress-fill" style={{ width: `${overallPct}%` }} />
        </div>

        <div style={{ fontSize: '0.82rem', fontWeight: 700, color: '#64748b', marginBottom: '0.5rem' }}>
          📊 {t('studyPlanTopics')}
        </div>
        <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.45rem' }}>
          {data.topics.map(tp => {
            const strong = tp.level === 'Strong';
            return (
              <Link
                key={tp.topic}
                to={`/practice?topic=${encodeURIComponent(tp.topic)}`}
                style={{
                  display: 'inline-flex', alignItems: 'center', gap: '0.4rem',
                  padding: '0.3rem 0.7rem', borderRadius: 999, fontSize: '0.78rem', fontWeight: 600,
                  background: strong ? '#dcfce7' : '#fef3c7',
                  color: strong ? '#15803d' : '#b45309',
                  border: `1px solid ${strong ? '#86efac' : '#fde68a'}`
                }}
              >
                <span>{tp.topic}</span>
                <span style={{ opacity: 0.85 }}>{tp.solvedQuestions}/{tp.totalQuestions}</span>
              </Link>
            );
          })}
        </div>
      </div>

      {/* Kết quả Thi thử / Kiểm tra trên lớp / Assignment gần đây */}
      {data.recentAssessments && data.recentAssessments.length > 0 && (
        <div className="card" style={{ marginBottom: '1.25rem' }}>
          <h3 className="section-heading" style={{ marginBottom: '0.75rem' }}>📝 Kết quả Kiểm tra &amp; Thi thử gần đây</h3>
          <div style={{ overflowX: 'auto' }}>
            <table className="data-table">
              <thead>
                <tr>
                  <th>Nguồn bài</th>
                  <th>Tên kỳ thi / Bài tập</th>
                  <th>Điểm đạt được</th>
                  <th>Thời gian nộp</th>
                </tr>
              </thead>
              <tbody>
                {data.recentAssessments.map((a, i) => (
                  <tr key={i}>
                    <td><span className="badge badge-blue">{a.source}</span></td>
                    <td style={{ fontWeight: 600 }}>{a.title}</td>
                    <td style={{ fontWeight: 700, color: a.score >= a.maxScore * 0.5 ? '#16a34a' : '#dc2626' }}>
                      {a.score} / {a.maxScore}
                    </td>
                    <td style={{ color: '#64748b' }}>{new Date(a.submittedAt).toLocaleString('vi-VN')}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {/* Danh sách bài tập đề xuất theo mục tiêu */}
      <div className="card">
        <h3 className="section-heading" style={{ marginBottom: '0.75rem' }}>
          🚀 {t('studyPlanNext')} ({goal === 'high' ? 'Lộ trình Điểm cao' : 'Lộ trình Qua môn'})
        </h3>
        {data.recommendedProblems.length === 0 ? (
          <div style={{ textAlign: 'center', color: '#15803d', fontWeight: 600, padding: '1rem' }}>
            🎉 Tuyệt vời! Bạn đã giải hết toàn bộ bài tập trong Ngân hàng!
          </div>
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column' }}>
            {data.recommendedProblems.map((p, idx) => (
              <div
                key={p.id}
                style={{
                  display: 'flex', alignItems: 'center', justifyContent: 'space-between',
                  gap: '0.75rem', padding: '0.7rem 0.25rem',
                  borderBottom: idx < data.recommendedProblems.length - 1 ? '1px solid #f1f5f9' : 'none',
                  flexWrap: 'wrap'
                }}
              >
                <div style={{ display: 'flex', alignItems: 'center', gap: '0.65rem', flex: 1, minWidth: 220 }}>
                  <span className="badge badge-blue">#{idx + 1}</span>
                  <div>
                    <div style={{ fontWeight: 600, fontSize: '0.92rem', color: '#0f172a' }}>{p.title}</div>
                    <div style={{ fontSize: '0.78rem', color: '#64748b' }}>
                      {p.tags || 'General'} · {p.reason}
                    </div>
                  </div>
                </div>
                <div style={{ display: 'flex', alignItems: 'center', gap: '0.6rem' }}>
                  <span className={`badge ${diffBadge(p.difficulty)}`}>{p.difficulty}</span>
                  <Link to={`/practice?questionId=${p.id}`} className="btn btn-primary btn-sm">
                    {t('practiceNow')}
                  </Link>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
