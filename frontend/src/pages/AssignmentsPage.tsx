import { useEffect, useState } from 'react';
import api from '../utils/api';
import { getUser } from '../utils/auth';

interface Classroom { id: number; code: string; name: string; }
interface Assignment {
  id: number;
  title: string;
  description?: string;
  classroomId: number;
  classroomName?: string;
  opensAt: string;
  dueAt: string;
  lateDueAt?: string;
  latePenaltyPercent: number;
  weight: number;
  isPublished: boolean;
  questionCount: number;
}
interface AssignmentQuestion {
  questionId: number;
  title: string;
  content: string;
  allowedLanguages: string;
  maxScore: number;
  weight: number;
  orderIndex: number;
}
interface GradebookQuestion {
  questionId: number;
  title: string;
  maxScore: number;
  weight: number;
}
interface GradebookCell {
  questionId: number;
  attempts: number;
  bestScore?: number;
  latestScore?: number;
  latestStatus?: string;
  submittedAt?: string;
  isLate: boolean;
  latePenaltyPercent: number;
}
interface GradebookStudent {
  studentId: number;
  username: string;
  fullName: string;
  totalScore: number;
  maxScore: number;
  cells: GradebookCell[];
}
interface Gradebook {
  assignmentId: number;
  title: string;
  dueAt: string;
  latePenaltyPercent: number;
  questions: GradebookQuestion[];
  students: GradebookStudent[];
}

export default function AssignmentsPage() {
  const user = getUser();
  const canManage = user?.role === 'Teacher' || user?.role === 'TeachingAssistant' || user?.role === 'Admin';
  const [assignments, setAssignments] = useState<Assignment[]>([]);
  const [classrooms, setClassrooms] = useState<Classroom[]>([]);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [detail, setDetail] = useState<{ questions: AssignmentQuestion[]; isPublished?: boolean } | null>(null);
  const [gradebook, setGradebook] = useState<Gradebook | null>(null);
  const [bankOptions, setBankOptions] = useState<{ id: number; title: string; difficulty: string }[]>([]);
  const [pickBankId, setPickBankId] = useState('');
  const [questionIds, setQuestionIds] = useState('');
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');
  const [form, setForm] = useState({
    title: '',
    description: '',
    classroomId: '',
    opensAt: '',
    dueAt: '',
    lateDueAt: '',
    latePenaltyPercent: 10,
    weight: 1,
    isPublished: true
  });

  const loadAssignments = async () => {
    const { data } = await api.get('/api/assignments');
    setAssignments(data);
  };

  useEffect(() => {
    let active = true;
    api.get('/api/assignments').then(r => { if (active) setAssignments(r.data); });
    if (canManage) {
      api.get('/api/classrooms/my').then(r => { if (active) setClassrooms(r.data); });
      api.get('/api/bank/questions').then(r => { if (active) setBankOptions(r.data); }).catch(() => {});
    }
    return () => { active = false; };
  }, [canManage]);

  const selectAssignment = async (id: number) => {
    setSelectedId(id);
    setMsg('');
    setErr('');
    setDetail(null);
    setGradebook(null);
    try {
      const { data } = await api.get(`/api/assignments/${id}`);
      setDetail(data);
      if (canManage) {
        const grade = await api.get(`/api/assignments/${id}/gradebook`);
        setGradebook(grade.data);
      }
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể tải assignment.');
    }
  };

  const createAssignment = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg('');
    setErr('');
    try {
      await api.post('/api/assignments', {
        title: form.title,
        description: form.description || null,
        classroomId: Number(form.classroomId),
        subjectId: null,
        opensAt: new Date(form.opensAt).toISOString(),
        dueAt: new Date(form.dueAt).toISOString(),
        lateDueAt: form.lateDueAt ? new Date(form.lateDueAt).toISOString() : null,
        latePenaltyPercent: form.latePenaltyPercent,
        weight: form.weight,
        isPublished: form.isPublished
      });
      setMsg('Đã tạo assignment.');
      setForm({ ...form, title: '', description: '', opensAt: '', dueAt: '', lateDueAt: '' });
      await loadAssignments();
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể tạo assignment.');
    }
  };

  const attachQuestions = async () => {
    if (!selectedId) return;
    const ids = questionIds.split(/[,\s]+/).map(x => Number(x)).filter(Number.isInteger);
    if (ids.length === 0) return setErr('Nhập ít nhất một Question ID.');
    try {
      await api.put(`/api/assignments/${selectedId}/questions`, {
        questions: ids.map(questionId => ({ questionId, weight: 1 }))
      });
      setMsg('Đã gắn câu hỏi vào assignment.');
      await selectAssignment(selectedId);
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không thể gắn câu hỏi.');
    }
  };

  const togglePublish = async (publish: boolean) => {
    if (!selectedId) return;
    setMsg(''); setErr('');
    try {
      await api.put(`/api/assignments/${selectedId}/publish?publish=${publish}`);
      setMsg(publish ? 'Đã công bố assignment cho sinh viên.' : 'Đã chuyển assignment về bản nháp.');
      await loadAssignments();
      await selectAssignment(selectedId);
    } catch (ex: any) {
      setErr(ex.response?.data || 'Không cập nhật được trạng thái công bố.');
    }
  };

  const exportCsv = async () => {
    if (!selectedId) return;
    const response = await api.get(`/api/assignments/${selectedId}/gradebook/export`, {
      responseType: 'blob'
    });
    const url = URL.createObjectURL(response.data);
    const link = document.createElement('a');
    link.href = url;
    link.download = `assignment-${selectedId}-gradebook.csv`;
    link.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div>
      <h2 className="page-title">📝 Assignment / Lab theo lớp</h2>
      {msg && <div className="alert alert-info">{msg}</div>}
      {err && <div className="alert alert-error">{err}</div>}

      {canManage && (
        <div className="card" style={{ marginBottom: '1.25rem' }}>
          <h3>Tạo assignment mới</h3>
          <form onSubmit={createAssignment} style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit,minmax(220px,1fr))', gap: '0.75rem', marginTop: '0.75rem' }}>
            <div>
              <label className="form-label">Tên assignment</label>
              <input className="form-input" placeholder="VD: Lab 1 - Vòng lặp" value={form.title}
                onChange={e => setForm({ ...form, title: e.target.value })} required />
            </div>
            <div>
              <label className="form-label">Lớp học</label>
              <select className="form-select" value={form.classroomId}
                onChange={e => setForm({ ...form, classroomId: e.target.value })} required>
                <option value="">Chọn lớp</option>
                {classrooms.map(c => <option key={c.id} value={c.id}>{c.code} - {c.name}</option>)}
              </select>
            </div>
            <div>
              <label className="form-label">Thời điểm mở bài</label>
              <input className="form-input" type="datetime-local" value={form.opensAt}
                onChange={e => setForm({ ...form, opensAt: e.target.value })} required />
            </div>
            <div>
              <label className="form-label">Deadline nộp đúng hạn</label>
              <input className="form-input" type="datetime-local" value={form.dueAt}
                onChange={e => setForm({ ...form, dueAt: e.target.value })} required />
            </div>
            <div>
              <label className="form-label">Hạn nộp muộn (tùy chọn)</label>
              <input className="form-input" type="datetime-local" value={form.lateDueAt}
                onChange={e => setForm({ ...form, lateDueAt: e.target.value })} />
            </div>
            <div>
              <label className="form-label">% phạt nộp muộn</label>
              <input className="form-input" type="number" min="0" max="100" value={form.latePenaltyPercent}
                onChange={e => setForm({ ...form, latePenaltyPercent: Number(e.target.value) })} />
            </div>
            <div>
              <label className="form-label">Trọng số assignment</label>
              <input className="form-input" type="number" min="0.01" step="0.01" value={form.weight}
                onChange={e => setForm({ ...form, weight: Number(e.target.value) })} />
            </div>
            <label style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', alignSelf: 'end', paddingBottom: '0.55rem' }}>
              <input type="checkbox" checked={form.isPublished}
                onChange={e => setForm({ ...form, isPublished: e.target.checked })} />
              Công bố cho sinh viên
            </label>
            <div style={{ gridColumn: '1 / -1' }}>
              <label className="form-label">Mô tả</label>
              <textarea className="form-input" placeholder="Hướng dẫn, yêu cầu nộp bài..." value={form.description}
                onChange={e => setForm({ ...form, description: e.target.value })} />
            </div>
            <button type="submit" className="btn btn-primary" style={{ justifySelf: 'start' }}>+ Tạo assignment</button>
          </form>
        </div>
      )}

      <div className="exam-grid">
        {assignments.map(a => (
          <button key={a.id} className="exam-card" onClick={() => selectAssignment(a.id)} style={{ textAlign: 'left' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', gap: '0.5rem' }}>
              <span className="badge badge-blue">{a.classroomName || `Lớp #${a.classroomId}`}</span>
              <span className={`badge ${a.isPublished ? 'badge-green' : 'badge-yellow'}`}>
                {a.isPublished ? 'Đã công bố' : 'Nháp'}
              </span>
            </div>
            <div className="exam-card-title">{a.title}</div>
            <div className="exam-card-meta">
              <span>Deadline: {new Date(a.dueAt).toLocaleString()}</span>
              <span>{a.questionCount} câu hỏi · trọng số {a.weight}</span>
            </div>
          </button>
        ))}
      </div>

      {selectedId && detail && (
        <div className="card" style={{ marginTop: '1.25rem' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem', marginBottom: '0.5rem' }}>
            <h3 style={{ margin: 0 }}>Câu hỏi assignment</h3>
            {canManage && (
              <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                <span className={`badge ${detail.isPublished ? 'badge-green' : 'badge-yellow'}`}>
                  {detail.isPublished ? 'Đã công bố' : 'Bản nháp'}
                </span>
                <button type="button" className="btn btn-secondary btn-sm"
                  onClick={() => togglePublish(!detail.isPublished)}>
                  {detail.isPublished ? 'Chuyển về nháp' : '📢 Công bố ngay'}
                </button>
              </div>
            )}
          </div>
          {detail.questions.map(q => (
            <div key={q.questionId} style={{ padding: '0.75rem', borderBottom: '1px solid #e2e8f0' }}>
              <strong>{q.orderIndex}. {q.title}</strong>
              <div style={{ color: '#64748b', fontSize: '0.85rem', marginTop: '0.25rem' }}>
                {q.content}
              </div>
              {!canManage && (
                <a className="btn btn-primary btn-sm" style={{ marginTop: '0.5rem' }}
                  href={`/practice?questionId=${q.questionId}&assignmentId=${selectedId}`}>
                  Làm bài
                </a>
              )}
            </div>
          ))}

          {canManage && (
            <div style={{ display: 'flex', gap: '0.5rem', marginTop: '1rem', flexWrap: 'wrap' }}>
              <select className="form-select" style={{ maxWidth: 280 }} value={pickBankId}
                onChange={e => {
                  const val = e.target.value;
                  setPickBankId(val);
                  if (val) {
                    setQuestionIds(prev => {
                      const parts = prev.split(/[,\s]+/).map(x => x.trim()).filter(Boolean);
                      return parts.includes(val) ? prev : [...parts, val].join(',');
                    });
                    setPickBankId('');
                  }
                }}>
                <option value="">+ Chọn nhanh từ Ngân hàng...</option>
                {bankOptions.map(b => <option key={b.id} value={b.id}>#{b.id} — {b.title} ({b.difficulty})</option>)}
              </select>
              <input className="form-input" style={{ flex: 1, minWidth: 180 }} placeholder="Question IDs, VD: 1,2,3"
                value={questionIds} onChange={e => setQuestionIds(e.target.value)} />
              <button className="btn btn-secondary" onClick={attachQuestions}>Gắn câu hỏi</button>
            </div>
          )}
        </div>
      )}

      {gradebook && (
        <div className="card" style={{ marginTop: '1.25rem', overflowX: 'auto' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem' }}>
            <h3>Gradebook: {gradebook.title}</h3>
            <button className="btn btn-success btn-sm" onClick={exportCsv}>Xuất CSV</button>
          </div>
          <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
            <thead>
              <tr>
                <th style={{ padding: '0.5rem', textAlign: 'left' }}>Sinh viên</th>
                {gradebook.questions.map(q => <th key={q.questionId} style={{ padding: '0.5rem' }}>{q.title}</th>)}
                <th style={{ padding: '0.5rem' }}>Tổng</th>
              </tr>
            </thead>
            <tbody>
              {gradebook.students.map(s => (
                <tr key={s.studentId}>
                  <td style={{ padding: '0.5rem' }}>{s.fullName} ({s.username})</td>
                  {gradebook.questions.map(q => {
                    const cell = s.cells.find(c => c.questionId === q.questionId);
                    return <td key={q.questionId} style={{ padding: '0.5rem', textAlign: 'center' }}>
                      {cell?.bestScore ?? '-'} <small>({cell?.attempts ?? 0} lần)</small>
                    </td>;
                  })}
                  <td style={{ padding: '0.5rem', textAlign: 'center', fontWeight: 700 }}>
                    {s.totalScore}/{s.maxScore}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
