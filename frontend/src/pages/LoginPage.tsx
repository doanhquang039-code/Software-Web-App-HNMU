import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import api from '../utils/api';
import { saveToken } from '../utils/auth';
import { useI18n } from '../utils/i18n';

const API = '';

export default function LoginPage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const sessionExpired = searchParams.get('expired') === '1';
  const { lang, setLang, t } = useI18n();
  const [form, setForm] = useState({ username: '', password: '' });
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  const handleLogin = async (e: React.FormEvent) => {
    e.preventDefault();
    setLoading(true); setError('');
    try {
      const { data } = await api.post('/api/auth/login', form);
      saveToken(data.token);
      navigate('/');
    } catch (err: any) {
      setError(err.response?.data || t('loginErrorDefault'));
    } finally { setLoading(false); }
  };

  const fillDemo = (username: string) => {
    setForm({ username, password: '123456' });
    setError('');
  };

  return (
    <div className="login-page">
      <div className="login-shell animate-fade-up">
        {/* Left Calm Academic Intro */}
        <div className="login-aside">
          <div>
            <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.5rem', background: 'rgba(255,255,255,0.16)', padding: '0.35rem 0.85rem', borderRadius: 999, fontSize: '0.8rem', fontWeight: 600, marginBottom: '1.5rem' }}>
              <span>🎓</span> {t('loginAsideBadge')}
            </div>
            <h2 style={{ fontSize: '1.85rem', fontWeight: 800, lineHeight: 1.25, marginBottom: '0.85rem' }}>
              {t('loginAsideHeading')}
            </h2>
            <p style={{ fontSize: '0.92rem', opacity: 0.9, lineHeight: 1.6 }}>
              {t('loginAsideDesc')}
            </p>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem', marginTop: '2rem' }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', fontSize: '0.86rem' }}>
              <span style={{ background: 'rgba(255,255,255,0.2)', borderRadius: 8, width: 32, height: 32, display: 'flex', alignItems: 'center', justifyContent: 'center' }}>🐳</span>
              <span>{t('loginFeature1')}</span>
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', fontSize: '0.86rem' }}>
              <span style={{ background: 'rgba(255,255,255,0.2)', borderRadius: 8, width: 32, height: 32, display: 'flex', alignItems: 'center', justifyContent: 'center' }}>⚡</span>
              <span>{t('loginFeature2')}</span>
            </div>
            <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', fontSize: '0.86rem' }}>
              <span style={{ background: 'rgba(255,255,255,0.2)', borderRadius: 8, width: 32, height: 32, display: 'flex', alignItems: 'center', justifyContent: 'center' }}>📊</span>
              <span>{t('loginFeature3')}</span>
            </div>
          </div>
        </div>

        {/* Right Login Form */}
        <div className="login-box" style={{ position: 'relative' }}>
          <button
            type="button"
            onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}
            title="Switch Language (VI / EN)"
            style={{
              position: 'absolute', top: '1.1rem', right: '1.25rem',
              border: '1px solid #cbd5e1', background: '#f8fafc', color: '#334155',
              borderRadius: 6, padding: '3px 9px', fontSize: '0.75rem', fontWeight: 700
            }}
          >
            {lang === 'vi' ? 'VI' : 'EN'}
          </button>

          <h1 className="login-title">{t('loginTitle')}</h1>
          <p className="login-subtitle">{t('loginSubtitle')}</p>

          {/* OAuth */}
          <button className="btn-oauth" onClick={() => window.location.href = `${API}/api/oauth/login/Google`}>
            <svg width="18" height="18" viewBox="0 0 48 48"><path fill="#EA4335" d="M24 9.5c3.5 0 6.6 1.2 9.1 3.5l6.8-6.8C35.7 2.3 30.2 0 24 0 14.7 0 6.7 5.5 2.7 13.5l7.9 6.1C12.5 13.3 17.8 9.5 24 9.5z"/><path fill="#4285F4" d="M46.5 24.5c0-1.6-.1-3.1-.4-4.5H24v8.5h12.7c-.6 3-2.3 5.5-4.8 7.2l7.5 5.8c4.4-4.1 7.1-10.1 7.1-17z"/><path fill="#FBBC05" d="M10.6 28.4A14.5 14.5 0 0 1 9.5 24c0-1.5.3-3 .7-4.4l-7.9-6.1A23.9 23.9 0 0 0 0 24c0 3.9.9 7.5 2.7 10.7l7.9-6.3z"/><path fill="#34A853" d="M24 48c6.2 0 11.4-2 15.2-5.5l-7.5-5.8c-2 1.4-4.6 2.3-7.7 2.3-6.2 0-11.4-3.8-13.4-9.2l-7.9 6.3C6.7 42.5 14.7 48 24 48z"/></svg>
            {t('loginGoogle')}
          </button>
          <button className="btn-oauth" onClick={() => window.location.href = `${API}/api/oauth/login/Microsoft`}>
            <svg width="18" height="18" viewBox="0 0 21 21"><rect x="1" y="1" width="9" height="9" fill="#f25022"/><rect x="11" y="1" width="9" height="9" fill="#7fba00"/><rect x="1" y="11" width="9" height="9" fill="#00a4ef"/><rect x="11" y="11" width="9" height="9" fill="#ffb900"/></svg>
            {t('loginMicrosoft')}
          </button>

          <div className="login-divider">{t('loginDivider')}</div>

          {sessionExpired && !error && (
            <div className="alert alert-info">
              Phiên đăng nhập đã hết hạn (quá 2 giờ). Vui lòng đăng nhập lại để tiếp tục.
            </div>
          )}
          {error && <div className="alert alert-error">{error}</div>}
          <form onSubmit={handleLogin}>
            <div className="form-group">
              <label className="form-label">{t('loginUsername')}</label>
              <input className="form-input" placeholder={t('loginUsernamePlaceholder')} value={form.username}
                onChange={e => setForm({ ...form, username: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">{t('loginPassword')}</label>
              <input type="password" className="form-input" placeholder="••••••••" value={form.password}
                onChange={e => setForm({ ...form, password: e.target.value })} required />
            </div>
            <button type="submit" className="btn btn-primary" style={{ width: '100%', padding: '0.7rem' }} disabled={loading}>
              {loading ? <span className="spinner" /> : t('loginSubmit')}
            </button>
          </form>

          {/* Quick Demo Accounts */}
          <div style={{ marginTop: '1.15rem', padding: '0.75rem', background: '#f8fafc', borderRadius: 12, border: '1px solid #e2e8f0' }}>
            <div style={{ fontSize: '0.74rem', fontWeight: 600, color: '#64748b', marginBottom: '0.45rem' }}>
              {t('loginDemoTitle')}
            </div>
            <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
              <button type="button" onClick={() => fillDemo('student')} className="btn btn-secondary btn-sm">👨‍🎓 {t('roleStudentShort')}</button>
              <button type="button" onClick={() => fillDemo('teacher')} className="btn btn-secondary btn-sm">👩‍🏫 {t('roleTeacherShort')}</button>
              <button type="button" onClick={() => fillDemo('admin')} className="btn btn-secondary btn-sm">🛡️ {t('roleAdminShort')}</button>
            </div>
          </div>

          <div style={{ textAlign: 'center', marginTop: '1.15rem', fontSize: '0.86rem', color: '#64748b' }}>
            {t('loginNoAccount')} <Link to="/register" style={{ color: 'var(--accent)', fontWeight: 600 }}>{t('loginRegisterLink')}</Link>
          </div>
        </div>
      </div>
    </div>
  );
}
