import { useState, useEffect } from 'react';
import api from '../utils/api';

interface Subject { id: number; code: string; name: string; }
interface User { id: number; username: string; fullName: string; email: string; role: string; }

export default function AdminPage() {
  const [tab, setTab] = useState<'subjects' | 'users'>('subjects');
  const [subjects, setSubjects] = useState<Subject[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [subForm, setSubForm] = useState({ code: '', name: '' });
  const [msg, setMsg] = useState('');

  useEffect(() => {
    if (tab === 'subjects') api.get('/api/admin/subjects').then(r => setSubjects(r.data));
    if (tab === 'users') api.get('/api/admin/users').then(r => setUsers(r.data));
  }, [tab]);

  const addSubject = async (e: React.FormEvent) => {
    e.preventDefault();
    await api.post('/api/admin/subjects', subForm);
    setMsg('Đã thêm môn học!');
    setSubForm({ code: '', name: '' });
    api.get('/api/admin/subjects').then(r => setSubjects(r.data));
  };

  const changeRole = async (userId: number, role: string) => {
    await api.put(`/api/admin/users/${userId}/role`, { role });
    setUsers(prev => prev.map(u => u.id === userId ? { ...u, role } : u));
  };

  return (
    <div>
      <h2 className="page-title">⚙️ Quản trị hệ thống</h2>
      <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '1.5rem' }}>
        {(['subjects', 'users'] as const).map(t => (
          <button key={t} className={`btn ${tab === t ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => { setTab(t); setMsg(''); }}>
            {t === 'subjects' ? '📚 Môn học' : '👥 Người dùng'}
          </button>
        ))}
      </div>

      {msg && <div className="alert alert-info">{msg}</div>}

      {tab === 'subjects' && (
        <>
          <div className="card" style={{ marginBottom: '1rem' }}>
            <h3 style={{ marginBottom: '1rem', fontSize: '1rem' }}>Thêm môn học</h3>
            <form onSubmit={addSubject} style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap' }}>
              <input className="form-input" style={{ width: 120 }} placeholder="Mã (VD: IT101)"
                value={subForm.code} onChange={e => setSubForm({ ...subForm, code: e.target.value })} required />
              <input className="form-input" style={{ flex: 1 }} placeholder="Tên môn học"
                value={subForm.name} onChange={e => setSubForm({ ...subForm, name: e.target.value })} required />
              <button type="submit" className="btn btn-primary">+ Thêm</button>
            </form>
          </div>
          <div className="card">
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.9rem' }}>
              <thead><tr style={{ borderBottom: '1px solid #334155', color: '#64748b' }}>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Mã</th>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Tên môn</th>
              </tr></thead>
              <tbody>{subjects.map(s => (
                <tr key={s.id} style={{ borderBottom: '1px solid #1e293b' }}>
                  <td style={{ padding: '0.5rem' }}><span className="badge badge-blue">{s.code}</span></td>
                  <td style={{ padding: '0.5rem' }}>{s.name}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </>
      )}

      {tab === 'users' && (
        <div className="card">
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.875rem' }}>
            <thead><tr style={{ borderBottom: '1px solid #334155', color: '#64748b' }}>
              <th style={{ padding: '0.5rem', textAlign: 'left' }}>Tên đăng nhập</th>
              <th style={{ padding: '0.5rem', textAlign: 'left' }}>Họ tên</th>
              <th style={{ padding: '0.5rem', textAlign: 'left' }}>Email</th>
              <th style={{ padding: '0.5rem', textAlign: 'left' }}>Role</th>
            </tr></thead>
            <tbody>{users.map(u => (
              <tr key={u.id} style={{ borderBottom: '1px solid #1e293b' }}>
                <td style={{ padding: '0.5rem' }}>{u.username}</td>
                <td style={{ padding: '0.5rem' }}>{u.fullName}</td>
                <td style={{ padding: '0.5rem', color: '#64748b' }}>{u.email}</td>
                <td style={{ padding: '0.5rem' }}>
                  <select className="form-select" style={{ width: 120, padding: '0.3rem 0.5rem', fontSize: '0.8rem' }}
                    value={u.role} onChange={e => changeRole(u.id, e.target.value)}>
                    <option>Student</option>
                    <option>TeachingAssistant</option>
                    <option>Teacher</option>
                    <option>Admin</option>
                  </select>
                </td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      )}
    </div>
  );
}

