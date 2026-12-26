import { useEffect, useState } from 'react';
import api from '../utils/api';
import { getUser } from '../utils/auth';
import { downloadCsv } from '../utils/csv';

interface Classroom {
  id: number;
  code: string;
  name: string;
  joinCode?: string;
  studentCount?: number;
  pendingCount?: number;
  examCount?: number;
  teacherName?: string;
  status?: string;
}

interface StudentItem {
  id: number;
  username: string;
  fullName: string;
  email: string;
  status: string;
  joinedAt: string;
}

interface AssistantItem {
  id: number;
  username: string;
  fullName: string;
  email: string;
  invitedAt: string;
}

export default function ClassroomsPage() {
  const user = getUser();
  const canCreateClass = user?.role === 'Teacher' || user?.role === 'Admin';
  const isStaff = canCreateClass || user?.role === 'TeachingAssistant';
  const [list, setList] = useState<Classroom[]>([]);
  const [form, setForm] = useState({ code: '', name: '' });
  const [joinCode, setJoinCode] = useState('');
  const [selectedClass, setSelectedClass] = useState<Classroom | null>(null);
  const [students, setStudents] = useState<StudentItem[]>([]);
  const [assistants, setAssistants] = useState<AssistantItem[]>([]);
  const [taIdentifier, setTaIdentifier] = useState('');
  const [importText, setImportText] = useState('');
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');

  const load = () => {
    api.get('/api/classrooms/my').then(r => setList(r.data));
  };

  useEffect(() => { load(); }, []);

  const createClass = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg(''); setErr('');
    try {
      const { data } = await api.post('/api/classrooms', form);
      setMsg(`Đã tạo lớp ${data.code} — Mã tham gia: ${data.joinCode}`);
      setForm({ code: '', name: '' });
      load();
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể tạo lớp.');
    }
  };

  const joinClass = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg(''); setErr('');
    try {
      const { data } = await api.post('/api/classrooms/join', { joinCode });
      setMsg(`Đã tham gia lớp ${data.code} - ${data.name}`);
      setJoinCode('');
      load();
    } catch (ex: any) {
      setErr(ex.response?.data || 'Mã tham gia không hợp lệ.');
    }
  };

  const viewStudents = async (c: Classroom) => {
    setSelectedClass(c);
    setErr('');
    const [stuRes, taRes] = await Promise.all([
      api.get(`/api/classrooms/${c.id}/students`),
      api.get(`/api/classrooms/${c.id}/assistants`).catch(() => ({ data: [] }))
    ]);
    setStudents(stuRes.data);
    setAssistants(taRes.data);
  };

  const inviteAssistant = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedClass || !taIdentifier.trim()) return;
    setMsg(''); setErr('');
    try {
      const { data } = await api.post(`/api/classrooms/${selectedClass.id}/invite-assistant`, { identifier: taIdentifier.trim() });
      setMsg(data.message || 'Đã mời trợ giảng.');
      setTaIdentifier('');
      await viewStudents(selectedClass);
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể mời trợ giảng.');
    }
  };

  const removeAssistant = async (userId: number) => {
    if (!selectedClass || !confirm('Gỡ trợ giảng khỏi lớp này?')) return;
    setMsg(''); setErr('');
    try {
      await api.delete(`/api/classrooms/${selectedClass.id}/assistants/${userId}`);
      setMsg('Đã gỡ trợ giảng khỏi lớp.');
      await viewStudents(selectedClass);
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể gỡ trợ giảng.');
    }
  };

  const handleApproval = async (studentId: number, action: 'approve' | 'reject') => {
    if (!selectedClass) return;
    await api.post(`/api/classrooms/${selectedClass.id}/students/${studentId}/${action}`);
    await viewStudents(selectedClass);
    load();
  };

  const importStudents = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedClass) return;
    const identifiers = importText.split(/[\r\n,;]+/).map(x => x.trim()).filter(Boolean);
    if (identifiers.length === 0) return;
    const { data } = await api.post(`/api/classrooms/${selectedClass.id}/import-students`, { identifiers });
    setMsg(`Đã import ${data.addedCount} sinh viên mới (khớp ${data.matchedUsers} tài khoản).`);
    setImportText('');
    await viewStudents(selectedClass);
    load();
  };

  const exportStudentsCsv = () => {
    if (!selectedClass) return;
    downloadCsv(
      `danh-sach-sv-${selectedClass.code}.csv`,
      ['Username', 'FullName', 'Email', 'Status', 'JoinedAt'],
      students.map(s => [s.username, s.fullName || '', s.email || '', s.status, s.joinedAt])
    );
  };

  return (
    <div>
      <h2 className="page-title">🏫 Quản lý Lớp học</h2>
      {msg && <div className="alert alert-info">{msg}</div>}
      {err && <div className="alert alert-error">{err}</div>}

      {canCreateClass ? (
        <div className="card" style={{ marginBottom: '1.25rem' }}>
          <h3 style={{ marginBottom: '0.75rem', fontSize: '1rem' }}>+ Tạo lớp học mới</h3>
          <form onSubmit={createClass} style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap' }}>
            <input className="form-input" style={{ width: 160 }} placeholder="Mã lớp (VD: CTDL-01)"
              value={form.code} onChange={e => setForm({ ...form, code: e.target.value })} required />
            <input className="form-input" style={{ flex: 1 }} placeholder="Tên lớp học"
              value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
            <button type="submit" className="btn btn-primary">Tạo lớp</button>
          </form>
        </div>
      ) : !isStaff && (
        <div className="card" style={{ marginBottom: '1.25rem' }}>
          <h3 style={{ marginBottom: '0.75rem', fontSize: '1rem' }}>🔑 Tham gia lớp học</h3>
          <form onSubmit={joinClass} style={{ display: 'flex', gap: '0.75rem' }}>
            <input className="form-input" style={{ maxWidth: 260 }} placeholder="Nhập mã tham gia (6 ký tự)"
              value={joinCode} onChange={e => setJoinCode(e.target.value)} required />
            <button type="submit" className="btn btn-primary">Tham gia</button>
          </form>
        </div>
      )}

      <div className="exam-grid">
        {list.map(c => (
          <div key={c.id} className="exam-card">
            <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.5rem' }}>
              <span className="badge badge-blue">{c.code}</span>
              {c.joinCode && <span className="badge badge-green">Mã vào: {c.joinCode}</span>}
              {!isStaff && c.status && (
                <span className={`badge ${c.status === 'Approved' ? 'badge-green' : c.status === 'Pending' ? 'badge-yellow' : 'badge-red'}`}>
                  {c.status === 'Approved' ? 'Đã duyệt' : c.status === 'Pending' ? 'Chờ duyệt' : 'Từ chối'}
                </span>
              )}
            </div>
            <div className="exam-card-title">{c.name}</div>
            <div className="exam-card-meta">
              {isStaff ? (
                <>
                  <span>👥 {c.studentCount ?? 0} SV chính thức {(c.pendingCount ?? 0) > 0 && `· ⏳ ${c.pendingCount} chờ duyệt`}</span>
                  <span>📝 {c.examCount ?? 0} đề thi</span>
                </>
              ) : (
                <span>👨‍🏫 Giảng viên: {c.teacherName}</span>
              )}
            </div>
            {isStaff && (
              <button className="btn btn-secondary btn-sm" onClick={() => viewStudents(c)}>
                Xem sinh viên
              </button>
            )}
          </div>
        ))}
      </div>

      {selectedClass && (
        <div className="card" style={{ marginTop: '1.5rem' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem', flexWrap: 'wrap', gap: '0.5rem' }}>
            <h3>👥 Sinh viên lớp {selectedClass.code} ({students.length})</h3>
            <div style={{ display: 'flex', gap: '0.5rem' }}>
              <button className="btn btn-success btn-sm" onClick={exportStudentsCsv} disabled={students.length === 0}>
                📥 Tải danh sách SV (.csv)
              </button>
              <button className="btn btn-secondary btn-sm" onClick={() => setSelectedClass(null)}>Đóng</button>
            </div>
          </div>
          <div style={{ marginBottom: '1rem', padding: '0.85rem', background: '#f0fdfa', borderRadius: 10, border: '1px solid #99f6e4' }}>
            <div style={{ fontWeight: 700, fontSize: '0.88rem', marginBottom: '0.5rem', color: '#0f766e' }}>
              🧑‍🏫 Trợ giảng phụ trách lớp ({assistants.length})
            </div>
            {assistants.length > 0 && (
              <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', marginBottom: canCreateClass ? '0.6rem' : 0 }}>
                {assistants.map(a => (
                  <span key={a.id} className="badge badge-teal" style={{ gap: '0.4rem' }}>
                    {a.fullName || a.username} ({a.username})
                    {canCreateClass && (
                      <button type="button" onClick={() => removeAssistant(a.id)}
                        style={{ border: 'none', background: 'transparent', color: '#991b1b', fontWeight: 800, padding: 0, cursor: 'pointer' }}
                        title="Gỡ trợ giảng">✕</button>
                    )}
                  </span>
                ))}
              </div>
            )}
            {canCreateClass && (
              <form onSubmit={inviteAssistant} style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                <input className="form-input" style={{ maxWidth: 280 }} placeholder="Username hoặc email trợ giảng..."
                  value={taIdentifier} onChange={e => setTaIdentifier(e.target.value)} required />
                <button type="submit" className="btn btn-primary btn-sm">+ Mời trợ giảng (TA)</button>
              </form>
            )}
          </div>

          <form onSubmit={importStudents} style={{ marginBottom: '1rem', padding: '0.85rem', background: '#f8fafc', borderRadius: 10 }}>
            <label className="form-label">📥 Import nhanh sinh viên (nhập username hoặc email, mỗi dòng 1 người hoặc cách nhau bởi dấu phẩy)</label>
            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'flex-start', flexWrap: 'wrap' }}>
              <textarea className="form-input" rows={2} style={{ flex: 1, minWidth: 240 }}
                placeholder="VD: student, doanhquang039@gmail.com"
                value={importText} onChange={e => setImportText(e.target.value)} />
              <div style={{ display: 'flex', flexDirection: 'column', gap: '0.4rem' }}>
                <button type="submit" className="btn btn-primary btn-sm">Import &amp; Duyệt ngay</button>
                <label className="btn btn-secondary btn-sm" style={{ cursor: 'pointer' }}>
                  Chọn file CSV/TXT
                  <input type="file" accept=".csv,.txt" style={{ display: 'none' }}
                    onChange={async e => {
                      const f = e.target.files?.[0];
                      if (f) setImportText(await f.text());
                      e.target.value = '';
                    }} />
                </label>
              </div>
            </div>
          </form>
          {students.length === 0 ? (
            <p style={{ color: '#64748b', fontSize: '0.9rem' }}>Chưa có sinh viên nào tham gia lớp này.</p>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Username</th>
                    <th>Họ tên</th>
                    <th>Email</th>
                    <th>Trạng thái</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {students.map(s => (
                    <tr key={s.id}>
                      <td style={{ fontWeight: 600 }}>{s.username}</td>
                      <td>{s.fullName}</td>
                      <td style={{ color: '#64748b' }}>{s.email}</td>
                      <td>
                        <span className={`badge ${s.status === 'Approved' ? 'badge-green' : s.status === 'Pending' ? 'badge-yellow' : 'badge-red'}`}>
                          {s.status}
                        </span>
                      </td>
                      <td style={{ display: 'flex', gap: '0.4rem' }}>
                        {s.status === 'Pending' && (
                          <>
                            <button className="btn btn-success btn-sm" onClick={() => handleApproval(s.id, 'approve')}>Duyệt</button>
                            <button className="btn btn-danger btn-sm" onClick={() => handleApproval(s.id, 'reject')}>Từ chối</button>
                          </>
                        )}
                      </td>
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

