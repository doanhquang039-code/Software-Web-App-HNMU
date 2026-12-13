import { NavLink, useNavigate } from 'react-router-dom';
import { getUser, removeToken } from '../utils/auth';
import { useI18n } from '../utils/i18n';

export default function SidebarLayout({ children }: { children: React.ReactNode }) {
  const user = getUser();
  const navigate = useNavigate();
  const { lang, setLang, t } = useI18n();

  const logout = () => {
    removeToken();
    navigate('/login');
  };

  if (!user) return <>{children}</>;

  const isTeacher = user.role === 'Teacher' || user.role === 'Admin';
  const roleHeader =
    user.role === 'Admin'
      ? t('roleAdmin')
      : user.role === 'Teacher'
      ? t('roleTeacher')
      : t('roleStudent');

  return (
    <div className="portal-shell">
      <aside className="sidebar">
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

        <div className="sidebar-section">{roleHeader}</div>
        <nav className="sidebar-nav">
          <NavLink to="/" end className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🏠</span> {t('navHome')}
          </NavLink>
          <NavLink to="/practice" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>💻</span> {t('navPractice')}
          </NavLink>
          <NavLink to="/roadmap" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🎯</span> {t('navStudyPlan')}
          </NavLink>
          <NavLink to="/history" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>📜</span> {t('navHistory')}
          </NavLink>
          <NavLink to="/classrooms" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>🏫</span> {t('navClassrooms')}
          </NavLink>
          <NavLink to="/exams" end className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>📋</span> {t('navExams')}
          </NavLink>

          {isTeacher && (
            <>
              <div className="sidebar-section" style={{ marginTop: '0.75rem' }}>{t('sectionTeaching')}</div>
              <NavLink to="/bank" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>🏦</span> {t('navBank')}
              </NavLink>
              <NavLink to="/exams/create" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>📝</span> {t('navCreateExam')}
              </NavLink>
              <NavLink to="/teacher/reviews" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>✅</span> {t('navReviews')}
              </NavLink>
              <NavLink to="/teacher/grading" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>📊</span> Bảng điểm &amp; Đạo văn
              </NavLink>
            </>
          )}

          {user.role === 'Admin' && (
            <>
              <div className="sidebar-section" style={{ marginTop: '0.75rem' }}>{t('sectionSystem')}</div>
              <NavLink to="/admin" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
                <span>⚙️</span> {t('navAdmin')}
              </NavLink>
            </>
          )}
        </nav>

        <div className="sidebar-footer">
          <NavLink to="/settings" className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}>
            <span>⚙️</span> {t('navSettings')}
          </NavLink>
          <button onClick={logout} className="sidebar-link" style={{ width: '100%', background: 'none', border: 'none', color: '#ef4444' }}>
            <span>🚪</span> {t('logout')}
          </button>
        </div>
      </aside>

      <main className="portal-main">{children}</main>
    </div>
  );
}
