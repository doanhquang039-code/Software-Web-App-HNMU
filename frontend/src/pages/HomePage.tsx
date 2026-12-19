import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import api from '../utils/api';
import { getUser } from '../utils/auth';
import { useI18n } from '../utils/i18n';
import StudyCalendarWidget from '../components/StudyCalendarWidget';

interface SummaryData {
  user: { id: number; username: string; fullName: string; email: string; role: string };
  stats: {
    classroomCount: number;
    openExamCount: number;
    bankCount: number;
    submissionCount: number;
    acceptedCount: number;
  };
  activeDays: number[];
  trendingTopics: { topic: string; questionCount: number }[];
}

export default function HomePage() {
  const localUser = getUser();
  const hasUser = Boolean(localUser?.id);
  const { lang, setLang, t } = useI18n();
  const [data, setData] = useState<SummaryData | null>(null);
  const [loaded, setLoaded] = useState(false);
  const loading = hasUser && !loaded;

  useEffect(() => {
    if (!hasUser) return;
    let active = true;
    api.get('/api/dashboard/summary')
      .then(r => { if (active) setData(r.data); })
      .catch(() => {})
      .finally(() => { if (active) setLoaded(true); });
    return () => { active = false; };
  }, [hasUser]);

  const [hour] = useState(() => new Date().getHours());
  const greeting =
    hour < 12 ? t('greetMorning') : hour < 18 ? t('greetAfternoon') : t('greetEvening');

  if (!localUser) {
    return (
      <div className="login-page">
        <div className="login-box" style={{ maxWidth: 560, textAlign: 'center', borderRadius: 20, border: '1px solid #e2e8f0', boxShadow: '0 20px 40px -15px rgba(15,23,42,0.08)', position: 'relative' }}>
          <button
            onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}
            style={{
              position: 'absolute', top: '1rem', right: '1rem',
              border: '1px solid #cbd5e1', background: '#f8fafc', color: '#334155',
              borderRadius: 6, padding: '3px 9px', fontSize: '0.75rem', fontWeight: 700
            }}
          >
            {lang === 'vi' ? 'VI' : 'EN'}
          </button>
          <div style={{ fontSize: '2.5rem', marginBottom: '0.5rem' }}>🎓</div>
          <h1 className="login-title">{t('guestTitle')}</h1>
          <p className="login-subtitle" style={{ marginBottom: '1.5rem' }}>
            {t('guestSubtitle')}
          </p>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: '0.75rem', marginBottom: '1.75rem', textAlign: 'left' }}>
            <div style={{ background: '#f8fafc', padding: '0.85rem', borderRadius: 12, border: '1px solid #e2e8f0' }}>
              <div style={{ fontSize: '1.2rem', marginBottom: '0.25rem' }}>🐳</div>
              <div style={{ fontWeight: 700, fontSize: '0.82rem' }}>{t('guestDockerTitle')}</div>
              <div style={{ fontSize: '0.74rem', color: '#64748b' }}>{t('guestDockerDesc')}</div>
            </div>
            <div style={{ background: '#f8fafc', padding: '0.85rem', borderRadius: 12, border: '1px solid #e2e8f0' }}>
              <div style={{ fontSize: '1.2rem', marginBottom: '0.25rem' }}>⚡</div>
              <div style={{ fontWeight: 700, fontSize: '0.82rem' }}>{t('guestRealtimeTitle')}</div>
              <div style={{ fontSize: '0.74rem', color: '#64748b' }}>{t('guestRealtimeDesc')}</div>
            </div>
            <div style={{ background: '#f8fafc', padding: '0.85rem', borderRadius: 12, border: '1px solid #e2e8f0' }}>
              <div style={{ fontSize: '1.2rem', marginBottom: '0.25rem' }}>🎯</div>
              <div style={{ fontWeight: 700, fontSize: '0.82rem' }}>{t('guestPlanTitle')}</div>
              <div style={{ fontSize: '0.74rem', color: '#64748b' }}>{t('guestPlanDesc')}</div>
            </div>
          </div>
          <div style={{ display: 'flex', gap: '0.75rem', justifyContent: 'center', flexWrap: 'wrap' }}>
            <Link to="/login" className="btn btn-primary" style={{ flex: 1, minWidth: 180, padding: '0.8rem' }}>
              {t('guestLoginBtn')}
            </Link>
            <Link to="/register" className="btn btn-secondary" style={{ padding: '0.8rem 1.25rem' }}>
              {t('guestRegisterBtn')}
            </Link>
          </div>
        </div>
      </div>
    );
  }

  const u = data?.user;
  const st = data?.stats;
  const isTeacher = localUser.role === 'Teacher';
  const isAdmin = localUser.role === 'Admin';
  const isTA = localUser.role === 'TeachingAssistant';
  const canTeach = isTeacher || isAdmin;
  const isStaff = canTeach || isTA;
  const roleLabel = isAdmin
    ? t('roleAdminShort')
    : isTeacher
    ? t('roleTeacherShort')
    : isTA
    ? t('roleTAShort')
    : t('roleStudentShort');
  const passRate = st && st.submissionCount > 0 ? Math.round((st.acceptedCount / st.submissionCount) * 100) : 0;
  const activeDaysCount = data?.activeDays?.length ?? 0;
  const weeklyGoalPct = Math.min(100, Math.round((activeDaysCount / 7) * 100));

  return (
    <div>
      {/* Role-Adaptive Hero Banner */}
      <div className="portal-banner">
        <div style={{ display: 'flex', alignItems: 'center', gap: '1rem' }}>
          <div className="portal-avatar">
            {(u?.fullName || localUser.username || 'U')[0].toUpperCase()}
          </div>
          <div>
            <div style={{ fontSize: '0.82rem', opacity: 0.9, fontWeight: 500 }}>
              {greeting},
            </div>
            <div style={{ fontSize: '1.35rem', fontWeight: 800, letterSpacing: '-0.01em' }}>
              {u?.fullName || localUser.username}
            </div>
            <div className="portal-pills">
              <span className="portal-pill">👤 {localUser.username}</span>
              <span className="portal-pill">🏷️ {roleLabel}</span>
              {u?.email && <span className="portal-pill">✉️ {u.email}</span>}
            </div>
          </div>
        </div>

        <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap', position: 'relative', zIndex: 1 }}>
          {isAdmin ? (
            <>
              <Link to="/admin" className="btn" style={{ background: '#ffffff', color: 'var(--accent)' }}>
                {t('ctaAdminPanel')}
              </Link>
              <Link to="/teacher/grading" className="btn" style={{ background: 'rgba(255,255,255,0.18)', color: '#fff', border: '1px solid rgba(255,255,255,0.35)' }}>
                {t('ctaScoreboard')}
              </Link>
            </>
          ) : isTeacher ? (
            <>
              <Link to="/exams/create" className="btn" style={{ background: '#ffffff', color: 'var(--accent)' }}>
                {t('ctaCreateExam')}
              </Link>
              <Link to="/teacher/grading" className="btn" style={{ background: 'rgba(255,255,255,0.18)', color: '#fff', border: '1px solid rgba(255,255,255,0.35)' }}>
                {t('ctaGradingPlagiarism')}
              </Link>
            </>
          ) : isTA ? (
            <>
              <Link to="/teacher/grading" className="btn" style={{ background: '#ffffff', color: 'var(--accent)' }}>
                {t('ctaGradingPlagiarism')}
              </Link>
              <Link to="/classrooms" className="btn" style={{ background: 'rgba(255,255,255,0.18)', color: '#fff', border: '1px solid rgba(255,255,255,0.35)' }}>
                {t('btnClassrooms')}
              </Link>
            </>
          ) : (
            <>
              <Link to="/practice" className="btn" style={{ background: '#ffffff', color: 'var(--accent)' }}>
                {t('ctaPracticeNow')}
              </Link>
              <Link to="/exams" className="btn" style={{ background: 'rgba(255,255,255,0.18)', color: '#fff', border: '1px solid rgba(255,255,255,0.35)' }}>
                {t('ctaOpenExams')}
              </Link>
            </>
          )}
        </div>
      </div>

      {/* 2-Column Responsive Dashboard */}
      <div className="dashboard-grid">
        <div>
          {/* 3 Stat Cards */}
          <div className="stat-grid">
            <div className="stat-card">
              <div className="stat-icon" style={{ background: 'var(--accent-soft)', color: 'var(--accent)' }}>🏫</div>
              <div>
                <div className="stat-val">{loading ? '—' : (st?.classroomCount ?? 0)}</div>
                <div className="stat-label">{isStaff ? t('statClassesTaught') : t('statClassesJoined')}</div>
              </div>
            </div>
            <div className="stat-card">
              <div className="stat-icon" style={{ background: '#fef3c7', color: '#d97706' }}>📝</div>
              <div>
                <div className="stat-val">{loading ? '—' : (st?.openExamCount ?? 0)}</div>
                <div className="stat-label">{t('statOpenExams')}</div>
              </div>
            </div>
            <div className="stat-card">
              <div className="stat-icon" style={{ background: '#dcfce7', color: '#16a34a' }}>💻</div>
              <div>
                <div className="stat-val">{loading ? '—' : `${st?.bankCount ?? 0} ${t('unitProblems')}`}</div>
                <div className="stat-label">{t('statBank')}</div>
              </div>
            </div>
          </div>

          {/* Interactive Engagement Card — Tailored per Role */}
          {!isStaff ? (
            <div className="card" style={{ marginBottom: '1.25rem', background: 'linear-gradient(135deg, #ffffff 0%, #f8fafc 100%)' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '0.75rem' }}>
                <div>
                  <div style={{ fontWeight: 700, fontSize: '0.98rem', color: 'var(--text-primary)' }}>
                    {t('streakTitle')}
                  </div>
                  <div style={{ fontSize: '0.8rem', color: 'var(--text-muted)' }}>
                    {t('streakSubtitlePrefix')} <strong>{activeDaysCount} {t('daysUnit')}</strong> {t('streakSubtitleSuffix').replace(/^ngày\s*|^days\s*/i, '')}
                  </div>
                </div>
                <Link to="/roadmap" className="btn btn-primary btn-sm">
                  {t('viewStudyPlan')}
                </Link>
              </div>
              <div className="progress-track">
                <div className="progress-fill" style={{ width: `${Math.max(12, weeklyGoalPct)}%` }} />
              </div>
              <div style={{ display: 'flex', justifyContent: 'space-between', marginTop: '0.45rem', fontSize: '0.76rem', color: 'var(--text-muted)' }}>
                <span>{t('weeklyGoalLabel')}: {Math.min(activeDaysCount, 7)}/7 {t('daysUnit')}</span>
                <span>{t('acceptedRateLabel')}: <strong style={{ color: '#16a34a' }}>{passRate}%</strong> ({st?.acceptedCount ?? 0}/{st?.submissionCount ?? 0} {t('problemsUnit')})</span>
              </div>
            </div>
          ) : (
            <div className="card" style={{ marginBottom: '1.25rem', background: 'linear-gradient(135deg, #ffffff 0%, var(--accent-soft) 100%)', borderColor: 'var(--accent-border)' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem' }}>
                <div>
                  <div style={{ fontWeight: 700, fontSize: '0.98rem', color: 'var(--text-primary)' }}>
                    {isAdmin ? t('adminWorkspaceTitle') : isTA ? t('taWorkspaceTitle') : t('teacherWorkspaceTitle')}
                  </div>
                  <div style={{ fontSize: '0.82rem', color: 'var(--text-secondary)', marginTop: 2 }}>
                    {isTA ? t('taWorkspaceDesc') : t('staffWorkspaceDesc')}
                  </div>
                </div>
                <div style={{ display: 'flex', gap: '0.5rem' }}>
                  {canTeach ? (
                    <Link to="/teacher/reviews" className="btn btn-primary btn-sm">{t('btnReviewGrades')}</Link>
                  ) : (
                    <Link to="/teacher/grading" className="btn btn-primary btn-sm">{t('btnGradingTab')}</Link>
                  )}
                  <Link to="/classrooms" className="btn btn-secondary btn-sm">{t('btnClassrooms')}</Link>
                </div>
              </div>
            </div>
          )}

          {/* Personal Overview */}
          <h2 className="section-heading">{t('personalOverview')}</h2>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: '1rem', marginBottom: '1.4rem' }}>
            <div className="card">
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', marginBottom: '0.8rem', fontWeight: 700 }}>
                <span className="badge badge-blue">👤</span> {t('profileTitlePrefix')} {roleLabel.toLowerCase()}
              </div>
              <div className="info-row"><span>{t('accountLabel')}</span><span>{u?.username || localUser.username}</span></div>
              <div className="info-row"><span>{t('fullName')}</span><span>{u?.fullName || '-'}</span></div>
              <div className="info-row"><span>Email</span><span>{u?.email || '-'}</span></div>
              <div className="info-row"><span>{t('roleLabel')}</span><span className="badge badge-teal">{roleLabel}</span></div>
            </div>

            <div className="card">
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', marginBottom: '0.8rem', fontWeight: 700 }}>
                <span className="badge badge-green">📊</span> {t('gradingStatsTitle')}
              </div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginTop: '0.35rem' }}>
                <div style={{ background: 'var(--bg-page)', padding: '0.95rem', borderRadius: 12, textAlign: 'center', border: '1px solid var(--border-color)' }}>
                  <div style={{ fontSize: '1.6rem', fontWeight: 800, color: 'var(--accent)' }}>{st?.submissionCount ?? 0}</div>
                  <div style={{ fontSize: '0.78rem', color: 'var(--text-muted)' }}>{t('totalSubmissions')}</div>
                </div>
                <div style={{ background: 'var(--bg-page)', padding: '0.95rem', borderRadius: 12, textAlign: 'center', border: '1px solid var(--border-color)' }}>
                  <div style={{ fontSize: '1.6rem', fontWeight: 800, color: '#16a34a' }}>{passRate}%</div>
                  <div style={{ fontSize: '0.78rem', color: 'var(--text-muted)' }}>{t('acceptedRateShort')}</div>
                </div>
              </div>
            </div>
          </div>

          {/* Role Quick Actions */}
          <h2 className="section-heading">
            {isAdmin ? t('quickActionsAdmin') : isTeacher ? t('quickActionsTeacher') : isTA ? t('quickActionsTA') : t('quickActionsStudent')}
          </h2>
          <div className="quick-grid">
            {isStaff && (
              <>
                <Link to="/bank" className="quick-card">
                  <span className="quick-card-arrow">→</span>
                  <span className="badge badge-teal" style={{ alignSelf: 'flex-start' }}>{t('badgeBank')}</span>
                  <div className="quick-card-title">{t('cardBankTitle')}</div>
                  <div className="quick-card-desc">{t('cardBankDesc')}</div>
                </Link>
                {canTeach && (
                  <>
                    <Link to="/exams/create" className="quick-card">
                      <span className="quick-card-arrow">→</span>
                      <span className="badge badge-blue" style={{ alignSelf: 'flex-start' }}>{t('badgeExamGen')}</span>
                      <div className="quick-card-title">{t('cardExamGenTitle')}</div>
                      <div className="quick-card-desc">{t('cardExamGenDesc')}</div>
                    </Link>
                    <Link to="/teacher/reviews" className="quick-card">
                      <span className="quick-card-arrow">→</span>
                      <span className="badge badge-yellow" style={{ alignSelf: 'flex-start' }}>{t('badgeAiRubric')}</span>
                      <div className="quick-card-title">{t('cardReviewsTitle')}</div>
                      <div className="quick-card-desc">{t('cardReviewsDesc')}</div>
                    </Link>
                  </>
                )}
                <Link to="/teacher/grading" className="quick-card">
                  <span className="quick-card-arrow">→</span>
                  <span className="badge badge-green" style={{ alignSelf: 'flex-start' }}>{t('badgeStats')}</span>
                  <div className="quick-card-title">{t('cardGradingTitle')}</div>
                  <div className="quick-card-desc">{t('cardGradingDesc')}</div>
                </Link>
              </>
            )}

            {isAdmin && (
              <Link to="/admin" className="quick-card">
                <span className="quick-card-arrow">→</span>
                <span className="badge badge-purple" style={{ alignSelf: 'flex-start' }}>{t('badgeSystem')}</span>
                <div className="quick-card-title">{t('cardAdminTitle')}</div>
                <div className="quick-card-desc">{t('cardAdminDesc')}</div>
              </Link>
            )}

            <Link to="/practice" className="quick-card">
              <span className="quick-card-arrow">→</span>
              <span className="badge badge-blue" style={{ alignSelf: 'flex-start' }}>{t('badgePractice')}</span>
              <div className="quick-card-title">{t('cardPracticeTitle')}</div>
              <div className="quick-card-desc">{t('cardPracticeDesc')}</div>
            </Link>

            <Link to="/roadmap" className="quick-card">
              <span className="quick-card-arrow">→</span>
              <span className="badge badge-yellow" style={{ alignSelf: 'flex-start' }}>{t('badgeRoadmap')}</span>
              <div className="quick-card-title">{t('cardRoadmapTitle')}</div>
              <div className="quick-card-desc">{t('cardRoadmapDesc')}</div>
            </Link>

            <Link to="/exams" className="quick-card">
              <span className="quick-card-arrow">→</span>
              <span className="badge badge-green" style={{ alignSelf: 'flex-start' }}>{t('badgeExams')}</span>
              <div className="quick-card-title">{t('cardExamsTitle')}</div>
              <div className="quick-card-desc">{t('cardExamsDesc')}</div>
            </Link>

            <Link to="/classrooms" className="quick-card">
              <span className="quick-card-arrow">→</span>
              <span className="badge badge-purple" style={{ alignSelf: 'flex-start' }}>{t('badgeClassrooms')}</span>
              <div className="quick-card-title">{isStaff ? t('cardClassTeacherTitle') : t('cardClassStudentTitle')}</div>
              <div className="quick-card-desc">
                {isStaff ? t('cardClassTeacherDesc') : t('cardClassStudentDesc')}
              </div>
            </Link>

            <Link to="/history" className="quick-card">
              <span className="quick-card-arrow">→</span>
              <span className="badge badge-gray" style={{ alignSelf: 'flex-start' }}>{t('badgeHistory')}</span>
              <div className="quick-card-title">{t('cardHistoryTitle')}</div>
              <div className="quick-card-desc">{t('cardHistoryDesc')}</div>
            </Link>
          </div>
        </div>

        <StudyCalendarWidget
          activeDays={data?.activeDays ?? []}
          trendingTopics={data?.trendingTopics ?? []}
        />
      </div>
    </div>
  );
}
