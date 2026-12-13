import { useState } from 'react';
import { Link } from 'react-router-dom';

interface TrendingTopic {
  topic: string;
  questionCount: number;
}

interface Props {
  activeDays: number[];
  trendingTopics: TrendingTopic[];
}

export default function StudyCalendarWidget({ activeDays, trendingTopics }: Props) {
  const [search, setSearch] = useState('');
  const now = new Date();
  const year = now.getFullYear();
  const month = now.getMonth();
  const today = now.getDate();

  const daysInMonth = new Date(year, month + 1, 0).getDate();
  const firstDayOfWeek = new Date(year, month, 1).getDay(); // 0=CN..6=T7
  const activeSet = new Set(activeDays);

  const cells: (number | null)[] = [
    ...Array(firstDayOfWeek).fill(null),
    ...Array.from({ length: daysInMonth }, (_, i) => i + 1)
  ];

  const monthNames = ['Tháng 1', 'Tháng 2', 'Tháng 3', 'Tháng 4', 'Tháng 5', 'Tháng 6',
    'Tháng 7', 'Tháng 8', 'Tháng 9', 'Tháng 10', 'Tháng 11', 'Tháng 12'];

  const filteredTopics = trendingTopics.filter(t =>
    t.topic.toLowerCase().includes(search.toLowerCase())
  );

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      {/* Daily Streak Calendar */}
      <div className="card" style={{ padding: '1.15rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.85rem' }}>
          <div>
            <div style={{ fontWeight: 700, fontSize: '0.95rem', color: '#0f172a' }}>
              Day {today} <span style={{ fontSize: '0.75rem', fontWeight: 500, color: '#64748b' }}>· {monthNames[month]}</span>
            </div>
            <div style={{ fontSize: '0.75rem', color: '#64748b' }}>Chuỗi luyện tập tháng này</div>
          </div>
          <div style={{
            background: 'linear-gradient(135deg, #2563eb, #0ea5e9)',
            color: '#fff', borderRadius: 10, padding: '0.35rem 0.65rem',
            fontWeight: 800, fontSize: '0.8rem'
          }}>
            {activeDays.length} ngày
          </div>
        </div>

        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(7, 1fr)', gap: '4px', textAlign: 'center', fontSize: '0.75rem' }}>
          {['S', 'M', 'T', 'W', 'T', 'F', 'S'].map((d, i) => (
            <div key={i} style={{ color: '#94a3b8', fontWeight: 600, paddingBottom: 4 }}>{d}</div>
          ))}
          {cells.map((day, idx) => {
            if (!day) return <div key={idx} />;
            const isToday = day === today;
            const isActive = activeSet.has(day);
            return (
              <div key={idx} style={{
                height: 28, display: 'flex', alignItems: 'center', justifyContent: 'center',
                borderRadius: '50%', fontWeight: isToday || isActive ? 700 : 500,
                background: isToday ? '#10b981' : isActive ? '#dcfce7' : 'transparent',
                color: isToday ? '#ffffff' : isActive ? '#15803d' : '#475569',
                border: isToday ? '2px solid #059669' : 'none'
              }}>
                {day}
              </div>
            );
          })}
        </div>

        <div style={{
          marginTop: '0.85rem', padding: '0.6rem 0.75rem', borderRadius: 10,
          background: '#fef3c7', display: 'flex', justifyContent: 'space-between', alignItems: 'center',
          fontSize: '0.78rem', color: '#b45309', fontWeight: 600
        }}>
          <span>🔥 Mục tiêu tuần</span>
          <div style={{ display: 'flex', gap: '0.35rem' }}>
            <span style={{ background: '#f59e0b', color: '#fff', padding: '2px 7px', borderRadius: 999 }}>W1</span>
            <span style={{ opacity: 0.6 }}>W2</span>
            <span style={{ opacity: 0.6 }}>W3</span>
            <span style={{ opacity: 0.6 }}>W4</span>
          </div>
        </div>
      </div>

      {/* Trending Topics */}
      <div className="card" style={{ padding: '1.15rem' }}>
        <div style={{ fontWeight: 700, fontSize: '0.95rem', marginBottom: '0.75rem', color: '#0f172a' }}>
          🔥 Chủ đề luyện tập
        </div>
        <input
          className="form-input"
          style={{ marginBottom: '0.75rem', fontSize: '0.82rem', padding: '0.45rem 0.75rem' }}
          placeholder="Tìm chủ đề (VD: SQL, Array...)"
          value={search}
          onChange={e => setSearch(e.target.value)}
        />
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.45rem' }}>
          {filteredTopics.length === 0 ? (
            <div style={{ fontSize: '0.8rem', color: '#94a3b8', textAlign: 'center' }}>Không có chủ đề phù hợp</div>
          ) : (
            filteredTopics.map(t => (
              <Link
                key={t.topic}
                to={`/practice?topic=${encodeURIComponent(t.topic)}`}
                style={{
                  display: 'flex', justifyContent: 'space-between', alignItems: 'center',
                  padding: '0.45rem 0.65rem', borderRadius: 8, background: '#f8fafc',
                  fontSize: '0.84rem', transition: 'background 0.15s'
                }}
              >
                <span style={{ fontWeight: 600, color: '#1e293b' }}>{t.topic}</span>
                <span className="badge badge-blue">{t.questionCount} bài</span>
              </Link>
            ))
          )}
        </div>
      </div>
    </div>
  );
}

