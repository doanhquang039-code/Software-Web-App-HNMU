import { useState, useEffect, useCallback } from 'react';
import api from '../utils/api';
import { useI18n } from '../utils/i18n';
import { downloadCsv } from '../utils/csv';

interface Subject { id: number; code: string; name: string; }
interface User { id: number; username: string; fullName: string; email: string; role: string; createdAt?: string; }
interface AuditItem { id: number; actor: string; action: string; targetEntity: string; targetId: number; details?: string; createdAt: string; }
interface Overview {
  totalUsers: number; students: number; teachingAssistants: number; teachers: number; admins: number;
  subjects: number; classrooms: number; exams: number; bankQuestions: number; assignments: number;
  submissions: number; pendingAiReviews: number; auditLogs: number;
}

export default function AdminPage() {
  const { t } = useI18n();
  const [tab, setTab] = useState<'overview' | 'subjects' | 'users' | 'audit'>('overview');
  const [overview, setOverview] = useState<Overview | null>(null);
  const [subjects, setSubjects] = useState<Subject[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [auditLogs, setAuditLogs] = useState<AuditItem[]>([]);
  const [subForm, setSubForm] = useState({ code: '', name: '' });
  const [editingSubjectId, setEditingSubjectId] = useState<number | null>(null);
  const [userSearch, setUserSearch] = useState('');
  const [roleFilter, setRoleFilter] = useState('');
  const [auditSearch, setAuditSearch] = useState('');
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');

  const loadTab = useCallback((activeTab: typeof tab, search: string) => {
    if (activeTab === 'overview') api.get('/api/admin/overview').then(r => setOverview(r.data)).catch(() => setErr('Không tải được tổng quan hệ thống.'));
    if (activeTab === 'subjects') api.get('/api/admin/subjects').then(r => setSubjects(r.data)).catch(() => setErr('Không tải được danh sách môn học.'));
    if (activeTab === 'users') api.get('/api/admin/users').then(r => setUsers(r.data)).catch(() => setErr('Không tải được danh sách tài khoản.'));
    if (activeTab === 'audit') {
      const qs = search.trim() ? `?search=${encodeURIComponent(search.trim())}` : '';
      api.get(`/api/teacher/grading/audit-logs${qs}`).then(r => setAuditLogs(r.data)).catch(() => setErr('Không tải được AuditLog.'));
    }
  }, []);

  useEffect(() => {
    loadTab(tab, auditSearch);
  }, [tab, auditSearch, loadTab]);

  const saveSubject = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg(''); setErr('');
    try {
      if (editingSubjectId) {
        await api.put(`/api/admin/subjects/${editingSubjectId}`, subForm);
        setMsg(`✅ Đã cập nhật môn học #${editingSubjectId}!`);
      } else {
        await api.post('/api/admin/subjects', subForm);
        setMsg(t('adminSubjectAdded'));
      }
      setSubForm({ code: '', name: '' });
      setEditingSubjectId(null);
      loadTab('subjects', auditSearch);
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể lưu môn học.');
    }
  };

  const deleteSubject = async (s: Subject) => {
    if (!confirm(`Xóa môn học ${s.code} - ${s.name}?`)) return;
    setMsg(''); setErr('');
    try {
      await api.delete(`/api/admin/subjects/${s.id}`);
      setMsg(`🗑️ Đã xóa môn ${s.code}.`);
      loadTab('subjects', auditSearch);
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể xóa môn học đang được sử dụng.');
    }
  };

  const changeRole = async (userId: number, role: string) => {
    setMsg(''); setErr('');
    try {
      await api.put(`/api/admin/users/${userId}/role`, { role });
      setUsers(prev => prev.map(u => u.id === userId ? { ...u, role } : u));
      setMsg(`${t('adminRoleUpdated')} #${userId} → ${role}`);
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể cập nhật quyền tài khoản.');
    }
  };

  const filteredUsers = users.filter(u =>
    (!roleFilter || u.role === roleFilter) &&
    `${u.username} ${u.fullName} ${u.email} ${u.role}`.toLowerCase().includes(userSearch.toLowerCase())
  );

  const exportSubjectsCsv = () => {
    downloadCsv('danh-muc-mon-hoc.csv', ['ID', 'Code', 'Name'], subjects.map(s => [s.id, s.code, s.name]));
  };

  const exportUsersCsv = () => {
    downloadCsv(
      'danh-sach-nguoi-dung.csv',
      ['ID', 'Username', 'FullName', 'Email', 'Role', 'CreatedAt'],
      filteredUsers.map(u => [u.id, u.username, u.fullName || '', u.email || '', u.role, u.createdAt || ''])
    );
  };

  const exportAuditCsv = () => {
    downloadCsv(
      'audit-logs-he-thong.csv',
      ['ID', 'Actor', 'Action', 'TargetEntity', 'TargetId', 'Details', 'CreatedAt'],
      auditLogs.map(l => [l.id, l.actor, l.action, l.targetEntity, l.targetId, l.details || '', l.createdAt])
    );
  };

  const roleBadgeClass = (role: string) => {
    if (role === 'Admin') return 'badge-purple';
    if (role === 'Teacher') return 'badge-teal';
    if (role === 'TeachingAssistant') return 'badge-yellow';
    return 'badge-blue';
  };

  return (
    <div>
      <h2 className="page-title">{t('adminTitle')}</h2>
      <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '1.25rem', flexWrap: 'wrap' }}>
        <button className={`btn ${tab === 'overview' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => { setTab('overview'); setMsg(''); setErr(''); }}>
          📊 Tổng quan
        </button>
        <button className={`btn ${tab === 'subjects' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => { setTab('subjects'); setMsg(''); setErr(''); }}>
          {t('adminTabSubjects')} ({subjects.length || overview?.subjects || 0})
        </button>
        <button className={`btn ${tab === 'users' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => { setTab('users'); setMsg(''); setErr(''); }}>
          {t('adminTabUsers')} ({users.length || overview?.totalUsers || 0})
        </button>
        <button className={`btn ${tab === 'audit' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => { setTab('audit'); setMsg(''); setErr(''); }}>
          📜 AuditLog ({auditLogs.length || overview?.auditLogs || 0})
        </button>
      </div>

      {msg && <div className="alert alert-info">{msg}</div>}
      {err && <div className="alert alert-error">{err}</div>}

      {tab === 'overview' && overview && (
        <div className="stat-grid">
          <div className="stat-card"><div className="stat-icon" style={{ background: '#ede9fe', color: '#6d28d9' }}>👥</div><div><div className="stat-val">{overview.totalUsers}</div><div className="stat-label">Users (SV: {overview.students} · TA: {overview.teachingAssistants} · GV: {overview.teachers} · AD: {overview.admins})</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#dbeafe', color: '#1d4ed8' }}>📚</div><div><div className="stat-val">{overview.subjects}</div><div className="stat-label">Môn học</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#ccfbf1', color: '#0f766e' }}>🏫</div><div><div className="stat-val">{overview.classrooms}</div><div className="stat-label">Lớp học</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#fef3c7', color: '#b45309' }}>📋</div><div><div className="stat-val">{overview.exams}</div><div className="stat-label">Kỳ thi chính thức</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#dcfce7', color: '#15803d' }}>🏦</div><div><div className="stat-val">{overview.bankQuestions}</div><div className="stat-label">Câu hỏi Ngân hàng</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#e0f2fe', color: '#0369a1' }}>📝</div><div><div className="stat-val">{overview.assignments}</div><div className="stat-label">Assignments / Lab</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#f1f5f9', color: '#334155' }}>📤</div><div><div className="stat-val">{overview.submissions}</div><div className="stat-label">Tổng bài nộp</div></div></div>
          <div className="stat-card"><div className="stat-icon" style={{ background: '#fee2e2', color: '#b91c1c' }}>🤖</div><div><div className="stat-val">{overview.pendingAiReviews}</div><div className="stat-label">Bài tự luận AI chờ duyệt</div></div></div>
        </div>
      )}

      {tab === 'subjects' && (
        <>
          <div className="card" style={{ marginBottom: '1rem' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.85rem', flexWrap: 'wrap', gap: '0.5rem' }}>
              <h3 style={{ margin: 0, fontSize: '1rem', fontWeight: 700 }}>
                {editingSubjectId ? `✏️ Sửa môn học #${editingSubjectId}` : t('adminAddSubjectTitle')}
              </h3>
              <div style={{ display: 'flex', gap: '0.5rem' }}>
                {editingSubjectId && (
                  <button type="button" className="btn btn-secondary btn-sm" onClick={() => { setEditingSubjectId(null); setSubForm({ code: '', name: '' }); }}>Hủy sửa</button>
                )}
                <button type="button" className="btn btn-success btn-sm" onClick={exportSubjectsCsv} disabled={subjects.length === 0}>📥 Xuất CSV</button>
              </div>
            </div>
            <form onSubmit={saveSubject} style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap' }}>
              <input className="form-input" style={{ width: 140 }} placeholder={t('adminSubjectCodePlaceholder')}
                value={subForm.code} onChange={e => setSubForm({ ...subForm, code: e.target.value })} required />
              <input className="form-input" style={{ flex: 1, minWidth: 220 }} placeholder={t('adminSubjectNamePlaceholder')}
                value={subForm.name} onChange={e => setSubForm({ ...subForm, name: e.target.value })} required />
              <button type="submit" className="btn btn-primary">{editingSubjectId ? '💾 Cập nhật' : t('adminAddSubjectBtn')}</button>
            </form>
          </div>
          <div className="card" style={{ overflowX: 'auto', padding: 0 }}>
            <table className="data-table">
              <thead>
                <tr>
                  <th>{t('adminColCode')}</th>
                  <th>{t('adminColSubjectName')}</th>
                  <th>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {subjects.map(s => (
                  <tr key={s.id}>
                    <td><span className="badge badge-blue">{s.code}</span></td>
                    <td style={{ fontWeight: 600 }}>{s.name}</td>
                    <td style={{ display: 'flex', gap: '0.4rem' }}>
                      <button className="btn btn-secondary btn-sm" onClick={() => { setEditingSubjectId(s.id); setSubForm({ code: s.code, name: s.name }); }}>✏️ Sửa</button>
                      <button className="btn btn-danger btn-sm" onClick={() => deleteSubject(s)}>🗑️</button>
                    </td>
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
            <div style={{ fontWeight: 700, fontSize: '0.95rem' }}>{t('adminUsersTitle')} ({filteredUsers.length})</div>
            <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
              <select className="form-select" style={{ width: 165 }} value={roleFilter} onChange={e => setRoleFilter(e.target.value)}>
                <option value="">Tất cả vai trò</option>
                <option value="Student">Student</option>
                <option value="TeachingAssistant">TeachingAssistant</option>
                <option value="Teacher">Teacher</option>
                <option value="Admin">Admin</option>
              </select>
              <input className="form-input" style={{ maxWidth: 240 }} placeholder={t('adminUserSearchPlaceholder')}
                value={userSearch} onChange={e => setUserSearch(e.target.value)} />
              <button className="btn btn-success btn-sm" onClick={exportUsersCsv} disabled={filteredUsers.length === 0}>
                📥 Xuất CSV
              </button>
            </div>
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
                      <select className="form-select" style={{ width: 165, padding: '0.35rem 0.6rem', fontSize: '0.82rem' }}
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

      {tab === 'audit' && (
        <div className="card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1rem' }}>
            <input className="form-input" style={{ maxWidth: 320 }} placeholder="🔍 Lọc hành động, user, chi tiết..."
              value={auditSearch} onChange={e => setAuditSearch(e.target.value)} />
            <button className="btn btn-success btn-sm" onClick={exportAuditCsv} disabled={auditLogs.length === 0}>
              📥 Xuất AuditLog CSV
            </button>
          </div>
          {auditLogs.length === 0 ? (
            <div style={{ color: '#64748b' }}>Không có nhật ký thao tác phù hợp.</div>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Người thực hiện</th>
                    <th>Hành động</th>
                    <th>Đối tượng</th>
                    <th>Chi tiết</th>
                    <th>Thời gian</th>
                  </tr>
                </thead>
                <tbody>
                  {auditLogs.map(l => (
                    <tr key={l.id}>
                      <td style={{ fontWeight: 600 }}>{l.actor}</td>
                      <td><span className="badge badge-blue">{l.action}</span></td>
                      <td>{l.targetEntity} #{l.targetId}</td>
                      <td style={{ color: '#475569' }}>{l.details || '-'}</td>
                      <td style={{ color: '#64748b' }}>{new Date(l.createdAt).toLocaleString('vi-VN')}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
