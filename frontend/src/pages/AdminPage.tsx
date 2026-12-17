import { useState, useEffect } from 'react';
import api from '../utils/api';
import { useI18n } from '../utils/i18n';

interface Subject { id: number; code: string; name: string; }
interface User { id: number; username: string; fullName: string; email: string; role: string; }

export default function AdminPage() {
  const { t } = useI18n();
  const [tab, setTab] = useState<'subjects' | 'users'>('subjects');
  const [subjects, setSubjects] = useState<Subject[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [subForm, setSubForm] = useState({ code: '', name: '' });
  const [userSearch, setUserSearch] = useState('');
  const [msg, setMsg] = useState('');

  useEffect(() => {
    if (tab === 'subjects') api.get('/api/admin/subjects').then(r => setSubjects(r.data));
    if (tab === 'users') api.get('/api/admin/users').then(r => setUsers(r.data));
  }, [tab]);

  const addSubject = async (e: React.FormEvent) => {
    e.preventDefault();
    await api.post('/api/admin/subjects', subForm);
    setMsg(t('adminSubjectAdded'));
    setSubForm({ code: '', name: '' });
    api.get('/api/admin/subjects').then(r => setSubjects(r.data));
  };

  const changeRole = async (userId: number, role: string) => {
    await api.put(`/api/admin/users/${userId}/role`, { role });
    setUsers(prev => prev.map(u => u.id === userId ? { ...u, role } : u));
    setMsg(`${t('adminRoleUpdated')} #${userId} → ${role}`);
  };

  const filteredUsers = users.filter(u =>
    `${u.username} ${u.fullName} ${u.email} ${u.role}`.toLowerCase().includes(userSearch.toLowerCase())
  );

  const roleBadgeClass = (role: string) => {
    if (role === 'Admin') return 'badge-purple';
    if (role === 'Teacher') return 'badge-teal';
    if (role === 'TeachingAssistant') return 'badge-yellow';
    return 'badge-blue';
  };

  return (
    <div>
      <h2 className="page-title">{t('adminTitle')}</h2>
      <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '1.25rem' }}>
        {(['subjects', 'users'] as const).map(item => (
          <button key={item} className={`btn ${tab === item ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => { setTab(item); setMsg(''); }}>
            {item === 'subjects' ? `${t('adminTabSubjects')} (${subjects.length})` : `${t('adminTabUsers')} (${users.length})`}
          </button>
        ))}
      </div>

      {msg && <div className="alert alert-info">{msg}</div>}

      {tab === 'subjects' && (
        <>
          <div className="card" style={{ marginBottom: '1rem' }}>
            <h3 style={{ marginBottom: '0.85rem', fontSize: '1rem', fontWeight: 700 }}>{t('adminAddSubjectTitle')}</h3>
            <form onSubmit={addSubject} style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap' }}>
              <input className="form-input" style={{ width: 140 }} placeholder={t('adminSubjectCodePlaceholder')}
                value={subForm.code} onChange={e => setSubForm({ ...subForm, code: e.target.value })} required />
              <input className="form-input" style={{ flex: 1, minWidth: 220 }} placeholder={t('adminSubjectNamePlaceholder')}
                value={subForm.name} onChange={e => setSubForm({ ...subForm, name: e.target.value })} required />
              <button type="submit" className="btn btn-primary">{t('adminAddSubjectBtn')}</button>
            </form>
          </div>
          <div className="card" style={{ overflowX: 'auto', padding: 0 }}>
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t('adminColCode')}</th>
                  <th>{t('adminColSubjectName')}</th>
                </tr>
              </thead>
              <tbody>
                {subjects.map(s => (
                  <tr key={s.id}>
                    <td><span className="badge badge-blue">{s.code}</span></td>
                    <td style={{ fontWeight: 600 }}>{s.name}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {tab === 'users' && (
        <div className="card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1rem' }}>
            <div style={{ fontWeight: 700, fontSize: '0.95rem' }}>{t('adminUsersTitle')}</div>
            <input
              className="form-input"
              style={{ maxWidth: 280 }}
              placeholder={t('adminUserSearchPlaceholder')}
              value={userSearch}
              onChange={e => setUserSearch(e.target.value)}
            />
          </div>
          <div style={{ overflowX: 'auto' }}>
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t('adminColUsername')}</th>
                  <th>{t('fullName')}</th>
                  <th>Email</th>
                  <th>{t('adminColCurrentRole')}</th>
                  <th>{t('adminColChangeRole')}</th>
                </tr>
              </thead>
              <tbody>
                {filteredUsers.map(u => (
                  <tr key={u.id}>
                    <td style={{ fontWeight: 600 }}>{u.username}</td>
                    <td>{u.fullName || '-'}</td>
                    <td style={{ color: 'var(--text-muted)' }}>{u.email || '-'}</td>
                    <td><span className={`badge ${roleBadgeClass(u.role)}`}>{u.role}</span></td>
                    <td>
                      <select className="form-select" style={{ width: 155, padding: '0.35rem 0.6rem', fontSize: '0.82rem' }}
                        value={u.role} onChange={e => changeRole(u.id, e.target.value)}>
                        <option value="Student">Student</option>
                        <option value="TeachingAssistant">TeachingAssistant</option>
                        <option value="Teacher">Teacher</option>
                        <option value="Admin">Admin</option>
                      </select>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
}
