import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import api from '../utils/api';

interface Exam {
  id: number; title: string; description: string;
  startTime: string; endTime: string; durationMinutes: number;
  subjectName?: string; classroomId?: number; classroomName?: string;
}

export default function ExamListPage() {
  const navigate = useNavigate();
  const [exams, setExams] = useState<Exam[]>([]);
  const [classrooms, setClassrooms] = useState<{ id: number; code: string; name: string }[]>([]);
  const [subjects, setSubjects] = useState<{ id: number; code: string; name: string }[]>([]);
  const [selectedClass, setSelectedClass] = useState('');
  const [mockSubId, setMockSubId] = useState('');
  const [mockDuration, setMockDuration] = useState(45);
  const [mockCount, setMockCount] = useState(3);
  const [creatingMock, setCreatingMock] = useState(false);
  const [loadedClass, setLoadedClass] = useState<string | null>(null);
  const loading = loadedClass !== selectedClass;

  useEffect(() => {
    api.get('/api/classrooms/my').then(r => setClassrooms(r.data)).catch(() => {});
    api.get('/api/exams/subjects').then(r => setSubjects(r.data)).catch(() => {});
  }, []);

  useEffect(() => {
    let active = true;
    const q = selectedClass ? `?classroomId=${selectedClass}` : '';
    api.get(`/api/exams${q}`)
      .then(r => { if (active) setExams(r.data); })
      .finally(() => { if (active) setLoadedClass(selectedClass); });
    return () => { active = false; };
  }, [selectedClass]);

  const startMockExam = async () => {
    setCreatingMock(true);
    try {
      const { data } = await api.post('/api/exams/mock', {
        subjectId: mockSubId ? Number(mockSubId) : null,
        questionCount: mockCount,
        durationMinutes: mockDuration
      });
      navigate(`/exams/${data.id}/take`);
    } catch (ex: any) {
      alert(ex.response?.data || 'Không tạo được đề thi thử.');
    } finally { setCreatingMock(false); }
  };

  const statusOf = (exam: Exam) => {
    const now = new Date();
    if (new Date(exam.startTime) > now) return { label: 'Sắp diễn ra', cls: 'badge-blue' };
    if (new Date(exam.endTime) < now) return { label: 'Đã kết thúc', cls: 'badge-gray' };
    return { label: 'Đang mở', cls: 'badge-green' };
  };

  return (
    <div>
      {/* Khối tự tạo Đề thi thử Ôn tập */}
      <div className="card" style={{ marginBottom: '1.25rem', borderColor: '#bfdbfe', background: '#f8fafc' }}>
        <div style={{ fontWeight: 700, fontSize: '1rem', marginBottom: '0.65rem', color: '#1e3a8a' }}>
          🎯 Tự tạo Đề thi thử Ôn tập Cuối kỳ (Mock Exam)
        </div>
        <div style={{ display: 'flex', gap: '0.75rem', flexWrap: 'wrap', alignItems: 'center' }}>
          <select className="form-select" style={{ width: 230 }} value={mockSubId} onChange={e => setMockSubId(e.target.value)}>
            <option value="">Tất cả môn học</option>
            {subjects.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}
          </select>
          <select className="form-select" style={{ width: 130 }} value={mockCount} onChange={e => setMockCount(Number(e.target.value))}>
            <option value={2}>2 câu</option>
            <option value={3}>3 câu</option>
            <option value={4}>4 câu</option>
          </select>
          <select className="form-select" style={{ width: 140 }} value={mockDuration} onChange={e => setMockDuration(Number(e.target.value))}>
            <option value={30}>30 phút</option>
            <option value={45}>45 phút</option>
            <option value={60}>60 phút</option>
          </select>
          <button className="btn btn-primary btn-sm" onClick={startMockExam} disabled={creatingMock}>
            {creatingMock ? <span className="spinner" /> : '🚀 Bắt đầu thi thử'}
          </button>
        </div>
      </div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '1rem', marginBottom: '1.25rem' }}>
        <h2 className="page-title" style={{ marginBottom: 0 }}>📋 Kỳ thi theo Môn học &amp; Lớp học</h2>
        <select className="form-select" style={{ width: 260 }} value={selectedClass} onChange={e => setSelectedClass(e.target.value)}>
          <option value="">-- Tất cả lớp học --</option>
          {classrooms.map(c => <option key={c.id} value={c.id}>{c.code} - {c.name}</option>)}
        </select>
      </div>
      {loading ? (
        <div style={{ textAlign: 'center', padding: '3rem' }}><span className="spinner" /></div>
      ) : exams.length === 0 ? (
        <div className="card" style={{ textAlign: 'center', color: '#64748b' }}>Chưa có đề thi nào.</div>
      ) : (
        <div className="exam-grid">
          {exams.map(exam => {
            const st = statusOf(exam);
            return (
              <div key={exam.id} className="exam-card">
                <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: '0.35rem', marginBottom: '0.5rem' }}>
                  <span className={`badge ${st.cls}`}>{st.label}</span>
                  {exam.subjectName && <span className="badge badge-blue">{exam.subjectName}</span>}
                </div>
                <div className="exam-card-title">{exam.title}</div>
                <div className="exam-card-meta">
                  {exam.classroomName && <span>🏫 {exam.classroomName}</span>}
                  <span>⏱ {exam.durationMinutes} phút</span>
                  <span>🕐 {new Date(exam.startTime).toLocaleString('vi-VN')}</span>
                </div>
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                  {st.label === 'Đang mở' && (
                    <Link to={`/exams/${exam.id}/take`} className="btn btn-primary btn-sm">Vào thi →</Link>
                  )}
                  <Link to={`/exams/${exam.id}/scoreboard`} className="btn btn-secondary btn-sm">🏆 Bảng xếp hạng</Link>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}

