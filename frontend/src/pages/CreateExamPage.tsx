import { useState, useEffect } from 'react';
import { useNavigate } from 'react-router-dom';
import api from '../utils/api';

interface Subject { id: number; code: string; name: string; }
interface Classroom { id: number; code: string; name: string; }

export default function CreateExamPage() {
  const navigate = useNavigate();
  const [subjects, setSubjects] = useState<Subject[]>([]);
  const [classrooms, setClassrooms] = useState<Classroom[]>([]);
  const [form, setForm] = useState({
    title: '', description: '', subjectId: '', classroomId: '',
    startTime: '', endTime: '', durationMinutes: 60
  });
  const [matrix, setMatrix] = useState({ variantCount: 3, easyCount: 1, mediumCount: 1, hardCount: 0 });
  const [questions, setQuestions] = useState<any[]>([]);
  const [step, setStep] = useState<'info' | 'questions'>('info');
  const [examId, setExamId] = useState<number | null>(null);
  const [saving, setSaving] = useState(false);
  const [msg, setMsg] = useState('');

  useEffect(() => {
    api.get('/api/admin/subjects').then(r => setSubjects(r.data)).catch(() => {});
    api.get('/api/classrooms/my').then(r => setClassrooms(r.data)).catch(() => {});
  }, []);

  const saveExam = async (e: React.FormEvent) => {
    e.preventDefault(); setSaving(true);
    const { data } = await api.post('/api/exams', {
      ...form,
      startTime: new Date(form.startTime).toISOString(),
      endTime: new Date(form.endTime).toISOString(),
      subjectId: form.subjectId ? Number(form.subjectId) : null,
      classroomId: form.classroomId ? Number(form.classroomId) : null
    });
    setExamId(data.id);
    setStep('questions');
    setSaving(false);
  };

  const generateFromBank = async () => {
    setSaving(true);
    try {
      const { data } = await api.post(`/api/exams/${examId}/generate-variants`, {
        ...matrix,
        subjectId: form.subjectId ? Number(form.subjectId) : null
      });
      setMsg(`✅ Đã sinh ${data.variants.length} mã đề từ Ngân hàng câu hỏi!`);
      setTimeout(() => navigate('/exams'), 1500);
    } catch (ex: any) {
      alert(ex.response?.data || 'Ngân hàng câu hỏi chưa đủ câu theo ma trận.');
    } finally { setSaving(false); }
  };

  const addQuestion = () => setQuestions(prev => [...prev, {
    title: '', content: '', type: 'MultipleChoice', maxScore: 1,
    optionsJson: '["Chọn A","Chọn B","Chọn C","Chọn D"]', correctOption: 'A',
    rubricJson: '', testCases: []
  }]);

  const updateQ = (i: number, field: string, val: any) =>
    setQuestions(prev => prev.map((q, idx) => idx === i ? { ...q, [field]: val } : q));

  const saveQuestions = async () => {
    setSaving(true);
    for (const q of questions) {
      const { data: qData } = await api.post(`/api/exams/${examId}/questions`, q);
      // Nếu là Code, lưu test cases
      if (q.type === 'Code' && q.testCases?.length) {
        for (const tc of q.testCases) {
          await api.post(`/api/questions/${qData.id}/testcases`, tc);
        }
      }
    }
    setSaving(false);
    setMsg(`✅ Đã lưu ${questions.length} câu hỏi!`);
    setTimeout(() => navigate('/exams'), 1500);
  };

  return (
    <div>
      <h2 className="page-title">📝 Tạo đề thi mới</h2>
      {msg && <div className="alert alert-info">{msg}</div>}

      {step === 'info' && (
        <div className="card">
          <form onSubmit={saveExam}>
            <div className="form-group">
              <label className="form-label">Tiêu đề đề thi</label>
              <input className="form-input" value={form.title}
                onChange={e => setForm({ ...form, title: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">Mô tả</label>
              <textarea className="form-input" rows={2} value={form.description}
                onChange={e => setForm({ ...form, description: e.target.value })} />
            </div>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '1rem' }}>
              <div className="form-group">
                <label className="form-label">Môn học</label>
                <select className="form-select" value={form.subjectId}
                  onChange={e => setForm({ ...form, subjectId: e.target.value })}>
                  <option value="">-- Không chọn --</option>
                  {subjects.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}
                </select>
              </div>
              <div className="form-group">
                <label className="form-label">Lớp học (tùy chọn)</label>
                <select className="form-select" value={form.classroomId}
                  onChange={e => setForm({ ...form, classroomId: e.target.value })}>
                  <option value="">-- Chung toàn trường --</option>
                  {classrooms.map(c => <option key={c.id} value={c.id}>{c.code} - {c.name}</option>)}
                </select>
              </div>
              <div className="form-group">
                <label className="form-label">Thời gian làm bài (phút)</label>
                <input type="number" className="form-input" value={form.durationMinutes}
                  onChange={e => setForm({ ...form, durationMinutes: Number(e.target.value) })} />
              </div>
              <div className="form-group">
                <label className="form-label">Thời gian bắt đầu</label>
                <input type="datetime-local" className="form-input" value={form.startTime}
                  onChange={e => setForm({ ...form, startTime: e.target.value })} required />
              </div>
              <div className="form-group">
                <label className="form-label">Thời gian kết thúc</label>
                <input type="datetime-local" className="form-input" value={form.endTime}
                  onChange={e => setForm({ ...form, endTime: e.target.value })} required />
              </div>
            </div>
            <button type="submit" className="btn btn-primary" disabled={saving}>
              {saving ? <span className="spinner" /> : 'Tiếp theo: Thêm câu hỏi →'}
            </button>
          </form>
        </div>
      )}

      {step === 'questions' && (
        <div>
          {/* Sinh mã đề tự động từ Ngân hàng câu hỏi */}
          <div className="card" style={{ marginBottom: '1.25rem', borderColor: '#3b82f6' }}>
            <h3 style={{ fontSize: '1rem', marginBottom: '0.75rem' }}>🎲 Sinh nhanh nhiều Mã đề từ Ngân hàng câu hỏi</h3>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(4, 1fr)', gap: '0.75rem', marginBottom: '0.75rem' }}>
              <div>
                <label className="form-label">Số mã đề</label>
                <input type="number" className="form-input" value={matrix.variantCount}
                  onChange={e => setMatrix({ ...matrix, variantCount: Number(e.target.value) })} />
              </div>
              <div>
                <label className="form-label">Số câu Easy</label>
                <input type="number" className="form-input" value={matrix.easyCount}
                  onChange={e => setMatrix({ ...matrix, easyCount: Number(e.target.value) })} />
              </div>
              <div>
                <label className="form-label">Số câu Medium</label>
                <input type="number" className="form-input" value={matrix.mediumCount}
                  onChange={e => setMatrix({ ...matrix, mediumCount: Number(e.target.value) })} />
              </div>
              <div>
                <label className="form-label">Số câu Hard</label>
                <input type="number" className="form-input" value={matrix.hardCount}
                  onChange={e => setMatrix({ ...matrix, hardCount: Number(e.target.value) })} />
              </div>
            </div>
            <button className="btn btn-primary btn-sm" onClick={generateFromBank} disabled={saving}>
              ⚡ Sinh mã đề tự động
            </button>
          </div>

          {questions.map((q, i) => (
            <div key={i} className="card" style={{ marginBottom: '1rem' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.75rem' }}>
                <strong>Câu {i + 1}</strong>
                <button className="btn btn-danger btn-sm"
                  onClick={() => setQuestions(prev => prev.filter((_, idx) => idx !== i))}>Xóa</button>
              </div>
              <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr 1fr', gap: '0.75rem', marginBottom: '0.75rem' }}>
                <div className="form-group" style={{ margin: 0 }}>
                  <label className="form-label">Tiêu đề câu</label>
                  <input className="form-input" value={q.title}
                    onChange={e => updateQ(i, 'title', e.target.value)} placeholder="VD: Tính tổng hai số" />
                </div>
                <div className="form-group" style={{ margin: 0 }}>
                  <label className="form-label">Loại</label>
                  <select className="form-select" value={q.type} onChange={e => updateQ(i, 'type', e.target.value)}>
                    <option value="MultipleChoice">Trắc nghiệm</option>
                    <option value="Essay">Tự luận</option>
                    <option value="Code">Lập trình</option>
                  </select>
                </div>
                <div className="form-group" style={{ margin: 0 }}>
                  <label className="form-label">Điểm</label>
                  <input type="number" step="0.5" className="form-input" value={q.maxScore}
                    onChange={e => updateQ(i, 'maxScore', Number(e.target.value))} />
                </div>
              </div>
              <div className="form-group">
                <label className="form-label">Nội dung câu hỏi</label>
                <textarea className="form-input" rows={3} value={q.content}
                  onChange={e => updateQ(i, 'content', e.target.value)} />
              </div>
              {q.type === 'MultipleChoice' && (
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem' }}>
                  <div className="form-group">
                    <label className="form-label">Options JSON (mảng 4 đáp án)</label>
                    <textarea className="form-input" rows={2} value={q.optionsJson}
                      onChange={e => updateQ(i, 'optionsJson', e.target.value)} />
                  </div>
                  <div className="form-group">
                    <label className="form-label">Đáp án đúng</label>
                    <select className="form-select" value={q.correctOption}
                      onChange={e => updateQ(i, 'correctOption', e.target.value)}>
                      {['A','B','C','D'].map(l => <option key={l}>{l}</option>)}
                    </select>
                  </div>
                </div>
              )}
              {q.type === 'Essay' && (
                <div className="form-group">
                  <label className="form-label">Rubric JSON (thang điểm)</label>
                  <textarea className="form-input" rows={2} value={q.rubricJson}
                    placeholder='{"criteria": [{"name":"Ý chính","score":5}]}'
                    onChange={e => updateQ(i, 'rubricJson', e.target.value)} />
                </div>
              )}
              {q.type === 'Code' && (
                <div>
                  <label className="form-label">Test cases</label>
                  {(q.testCases || []).map((tc: any, ti: number) => (
                    <div key={ti} style={{ display: 'grid', gridTemplateColumns: '1fr 1fr auto', gap: '0.5rem', marginBottom: '0.5rem' }}>
                      <input className="form-input" placeholder="Input" value={tc.input}
                        onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, input: e.target.value }; updateQ(i, 'testCases', tcs); }} />
                      <input className="form-input" placeholder="Expected Output" value={tc.expectedOutput}
                        onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, expectedOutput: e.target.value }; updateQ(i, 'testCases', tcs); }} />
                      <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.8rem' }}>
                        <input type="checkbox" checked={tc.isHidden} onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, isHidden: e.target.checked }; updateQ(i, 'testCases', tcs); }} />
                        Ẩn
                      </label>
                    </div>
                  ))}
                  <button className="btn btn-secondary btn-sm"
                    onClick={() => updateQ(i, 'testCases', [...(q.testCases || []), { input: '', expectedOutput: '', isHidden: true, timeLimitMs: 2000, memoryLimitMb: 256 }])}>
                    + Thêm test case
                  </button>
                </div>
              )}
            </div>
          ))}
          <div style={{ display: 'flex', gap: '0.75rem', marginTop: '1rem' }}>
            <button className="btn btn-secondary" onClick={addQuestion}>+ Thêm câu hỏi</button>
            {questions.length > 0 && (
              <button className="btn btn-success" onClick={saveQuestions} disabled={saving}>
                {saving ? <span className="spinner" /> : '💾 Lưu đề thi'}
              </button>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

