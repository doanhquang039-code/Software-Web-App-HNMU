import { useEffect, useState } from 'react';
import api from '../utils/api';
import { useI18n } from '../utils/i18n';

export default function SettingsPage() {
  const { lang, setLang, t } = useI18n();
  const [profile, setProfile] = useState({
    username: '', fullName: '', email: '', role: '',
    preferredLanguage: lang, preferredEditorTheme: 'vs-dark', hasPassword: true
  });
  const [passForm, setPassForm] = useState({ currentPassword: '', newPassword: '' });
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');

  useEffect(() => {
    api.get('/api/account/me').then(r => {
      setProfile(r.data);
      if (r.data.preferredLanguage === 'en' || r.data.preferredLanguage === 'vi') {
        setLang(r.data.preferredLanguage);
      }
      localStorage.setItem('editorTheme', r.data.preferredEditorTheme || 'vs-dark');
    });
  }, [setLang]);

  const saveProfile = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg(''); setErr('');
    try {
      await api.put('/api/account/profile', {
        fullName: profile.fullName,
        preferredLanguage: profile.preferredLanguage,
        preferredEditorTheme: profile.preferredEditorTheme
      });
      setLang(profile.preferredLanguage as 'vi' | 'en');
      localStorage.setItem('editorTheme', profile.preferredEditorTheme);
      setMsg('✅ Đã lưu cài đặt cho tài khoản của bạn!');
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể lưu cài đặt.');
    }
  };

  const changePassword = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg(''); setErr('');
    try {
      await api.post('/api/account/change-password', passForm);
      setPassForm({ currentPassword: '', newPassword: '' });
      setMsg('✅ Đổi mật khẩu thành công!');
    } catch (ex: any) {
      setErr(ex.response?.data || 'Đổi mật khẩu thất bại.');
    }
  };

  return (
    <div>
      <h2 className="page-title">⚙️ {t('settingsTitle')}</h2>
      <div className="alert alert-info">{t('settingsNote')}</div>
      {msg && <div className="alert alert-info" style={{ background: '#dcfce7', borderColor: '#86efac', color: '#15803d' }}>{msg}</div>}
      {err && <div className="alert alert-error">{err}</div>}

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(320px, 1fr))', gap: '1.25rem' }}>
        <div className="card">
          <h3 style={{ fontSize: '1rem', marginBottom: '1rem' }}>👤 Hồ sơ &amp; Tùy chọn giao diện</h3>
          <form onSubmit={saveProfile}>
            <div className="form-group">
              <label className="form-label">Username / Role</label>
              <input className="form-input" value={`${profile.username} (${profile.role})`} disabled />
            </div>
            <div className="form-group">
              <label className="form-label">{t('fullName')}</label>
              <input className="form-input" value={profile.fullName}
                onChange={e => setProfile({ ...profile, fullName: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">{t('interfaceLang')}</label>
              <select className="form-select" value={profile.preferredLanguage}
                onChange={e => setProfile({ ...profile, preferredLanguage: e.target.value as 'vi' | 'en' })}>
                <option value="vi">🇻🇳 Tiếng Việt</option>
                <option value="en">🇺🇸 English</option>
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">{t('editorTheme')}</label>
              <select className="form-select" value={profile.preferredEditorTheme}
                onChange={e => setProfile({ ...profile, preferredEditorTheme: e.target.value })}>
                <option value="vs-dark">🌙 Tối (vs-dark)</option>
                <option value="light">☀️ Sáng (light)</option>
              </select>
            </div>
            <button type="submit" className="btn btn-primary">{t('saveProfile')}</button>
          </form>
        </div>

        <div className="card">
          <h3 style={{ fontSize: '1rem', marginBottom: '1rem' }}>🔐 {t('changePassword')}</h3>
          <form onSubmit={changePassword}>
            {profile.hasPassword && (
              <div className="form-group">
                <label className="form-label">{t('currentPass')}</label>
                <input type="password" className="form-input" value={passForm.currentPassword}
                  onChange={e => setPassForm({ ...passForm, currentPassword: e.target.value })} required />
              </div>
            )}
            <div className="form-group">
              <label className="form-label">{t('newPass')}</label>
              <input type="password" className="form-input" value={passForm.newPassword}
                onChange={e => setPassForm({ ...passForm, newPassword: e.target.value })} required minLength={6} />
            </div>
            <button type="submit" className="btn btn-secondary">{t('updatePass')}</button>
          </form>
        </div>
      </div>
    </div>
  );
}

