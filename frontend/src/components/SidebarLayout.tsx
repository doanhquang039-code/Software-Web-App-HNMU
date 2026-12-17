import { useState } from 'react';
import { NavLink, useNavigate } from 'react-router-dom';
import { getUser, removeToken } from '../utils/auth';
import { useI18n } from '../utils/i18n';

export default function SidebarLayout({ children }: { children: React.ReactNode }) {
  const user = getUser();
  const navigate = useNavigate();
  const { lang, setLang, t } = useI18n();
  const [mobileOpen, setMobileOpen] = useState(false);

  const logout = () => {
    removeToken();
    navigate('/login');
  };

  if (!user) return <>{children}</>;

  const canTeach = user.role === 'Teacher' || user.role === 'Admin';
  const isStaff = canTeach || user.role === 'TeachingAssistant';
  const roleHeader =
    user.role === 'Admin'
      ? t('roleAdmin')
      : user.role === 'Teacher'
      ? t('roleTeacher')
      : user.role === 'TeachingAssistant'
      ? t('roleTA')
      : t('roleStudent');

  const roleBadgeText =
    user.role === 'Admin'
      ? t('roleAdminShort')
      : user.role === 'Teacher'
      ? t('roleTeacherShort')
      : user.role === 'TeachingAssistant'
      ? t('roleTAShort')
      : t('roleStudentShort');

  const closeMobile = () => setMobileOpen(false);

  return (
    <div className="portal-shell" data-role={user.role}>
      {/* Mobile Topbar */}
      <header className="mobile-topbar">
        <button
          onClick={() => setMobileOpen(true)}
          aria-label="Menu"
          style={{
            border: '1px solid var(--border-color)',
            background: '#fff',
            borderRadius: 8,
            padding: '0.35rem 0.6rem',
            fontSize: '1.1rem',
            color: 'var(--text-primary)'
          }}
        >
          ☰
        </button>
        <div style={{ fontWeight: 800, color: 'var(--accent)', display: 'flex', alignItems: 'center', gap: '0.4rem' }}>
          <span>🎓</span>
          <span>{t('brand')}</span>
        </div>
        <button
          onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}
          style={{
            border: '1px solid var(--border-strong)', background: '#f8fafc', color: '#334155',
            borderRadius: 6, padding: '2px 8px', fontSize: '0.72rem', fontWeight: 700
          }}
        >
          {lang === 'vi' ? 'VI' : 'EN'}
        </button>
      </header>

      <div className={`sidebar-backdrop ${mobileOpen ? 'open' : ''}`} onClick={closeMobile} />

      <aside className={`sidebar ${mobileOpen ? 'open' : ''}`}>
        <div className="sidebar-brand" style={{ justifyContent: 'space-between' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <span>🎓</span>
            <span>{t('brand')}</span>
          </div>
          <button
            onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}
            title="Switch Language (VI / EN)"
            style={{
              border: '1px solid #cbd5e1', background: '#f8fafc', color: '#334155',
              borderRadius: 6, padding: '2px 7px', fontSize: '0.72rem', fontWeight: 700
            }}
          >
            {lang === 'vi' ? 'VI' : 'EN'}
          </button>
        </div>

        {/* User Profile Chip */}
        <div className="sidebar-user-card">
          <div className="sidebar-user-avatar">
            {(user.username || 'U')[0].toUpperCase()}
          </div>
          <div style={{ minWidth: 0, flex: 1 }}>
            <div style={{ fontWeight: 700, fontSize: '0.85rem', color: 'var(--text-primary)', whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>
              {user.username}
            </div>
            <div style={{ fontSize: '0.72rem', color: 'var(--accent)', fontWeight: 600 }}>
              ● {roleBadgeText}
            </div>
          </div>
        </div>

        <div className="sidebar-section">{roleHeader}</div>
        <nav className="sidebar-nav" onClick={closeMobile}>
          <NavLink to="/" end className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🏠</span> {t('navHome')}
          </NavLink>
          <NavLink to="/practice" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>💻</span> {t('navPractice')}
          </NavLink>
          <NavLink to="/roadmap" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🎯</span> {t('navStudyPlan')}
          </NavLink>
          <NavLink to="/icpc" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🏆</span> Đấu trường ICPC
          </NavLink>
          <NavLink to="/history" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>📜</span> {t('navHistory')}
          </NavLink>
          <NavLink to="/classrooms" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🏫</span> {t('navClassrooms')}
          </NavLink>
          <NavLink to="/assignments" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>📝</span> {t('navAssignments')}
          </NavLink>
          <NavLink to="/exams" end className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>📋</span> {t('navExams')}
          </NavLink>

          {isStaff && (
            <>
              <div className="sidebar-section" style={{ marginTop: '0.65rem' }}>{t('sectionTeaching')}</div>
              <NavLink to="/bank" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>🏦</span> {t('navBank')}
              </NavLink>
              {canTeach && (
                <>
                  <NavLink to="/exams/create" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                    <span>🎲</span> {t('navCreateExam')}
                  </NavLink>
                  <NavLink to="/teacher/reviews" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                    <span>✅</span> {t('navReviews')}
                  </NavLink>
                </>
              )}
              <NavLink to="/teacher/grading" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>📊</span> {t('navGrading')}
              </NavLink>
            </>
          )}

          {user.role === 'Admin' && (
            <>
              <div className="sidebar-section" style={{ marginTop: '0.65rem' }}>{t('sectionSystem')}</div>
              <NavLink to="/admin" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>⚙️</span> {t('navAdmin')}
              </NavLink>
            </>
          )}
        </nav>

        <div className="sidebar-footer" onClick={closeMobile}>
          <NavLink to="/settings" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>⚙️</span> {t('navSettings')}
          </NavLink>
          <button onClick={logout} className="sidebar-link" style={{ width: '100%', background: 'none', border: 'none', color: '#dc2626' }}>
            <span>🚪</span> {t('logout')}
          </button>
        </div>
      </aside>

      <main className="portal-main animate-fade-up">{children}</main>
    </div>
  );
}
