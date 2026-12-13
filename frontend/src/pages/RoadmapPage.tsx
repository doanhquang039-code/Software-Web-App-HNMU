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

interface RoadmapData {
  totalBankQuestions: number;
  solvedCount: number;
  topics: TopicStat[];
  recommendedProblems: RecommendedProblem[];
}

export default function RoadmapPage() {
  const { t } = useI18n();
  const [data, setData] = useState<RoadmapData | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    api.get('/api/roadmap').then(r => setData(r.data)).finally(() => setLoading(false));
  }, []);

  if (loading) return <div style={{ textAlign: 'center', padding: '3rem' }}><span className="spinner" /></div>;
  if (!data) return <div className="card">Không tải được lộ trình ôn luyện.</div>;

  const overallPct = data.totalBankQuestions > 0
    ? Math.round((data.solvedCount / data.totalBankQuestions) * 100)
    : 0;

  const diffBadge = (d: string) =>
    d === 'Easy' ? 'badge-green' : d === 'Medium' ? 'badge-yellow' : 'badge-red';

  return (
    <div>
      <h2 className="page-title">🎯 {t('studyPlanTitle')}</h2>

      {/* Tiến độ tổng thể + Chủ đề gọn trong 1 card */}
      <div className="card" style={{ marginBottom: '1.25rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.5rem' }}>
          <strong>{t('studyPlanOverall')}</strong>
          <span style={{ fontWeight: 700, color: '#2563eb' }}>
            {data.solvedCount}/{data.totalBankQuestions} ({overallPct}%)
          </span>
        </div>
        <div style={{ height: 9, background: '#e2e8f0', borderRadius: 999, overflow: 'hidden', marginBottom: '1rem' }}>
          <div style={{ width: `${overallPct}%`, height: '100%', background: '#2563eb', transition: 'width .3s' }} />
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

      {/* Danh sách bài tập đề xuất dạng checklist gọn */}
      <div className="card">
        <h3 className="section-heading" style={{ marginBottom: '0.75rem' }}>🚀 {t('studyPlanNext')}</h3>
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
