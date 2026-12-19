import { useCallback, useEffect, useState } from 'react';
import api from '../utils/api';
import { getUser } from '../utils/auth';

interface BankQuestion {
  id: number;
  title: string;
  subjectId?: number;
  subjectName?: string;
  type: string;
  difficulty: string;
  tags?: string;
  maxScore: number;
  allowedLanguages?: string;
  maxSubmissions?: number;
  compareMode?: string;
  testVersion: number;
  testCaseCount: number;
}

interface TestCaseForm {
  input: string;
  expectedOutput: string;
  isHidden: boolean;
  timeLimitMs: number;
  memoryLimitMb: number;
  weight: number;
}

const emptyTc = (isHidden = false): TestCaseForm => ({
  input: '', expectedOutput: '', isHidden, timeLimitMs: 2000, memoryLimitMb: 256, weight: 1
});

export default function QuestionBankPage() {
  const user = getUser();
  const canModify = user?.role === 'Teacher' || user?.role === 'Admin';
  const [list, setList] = useState<BankQuestion[]>([]);
  const [subjects, setSubjects] = useState<{ id: number; code: string; name: string }[]>([]);
  const [filterDiff, setFilterDiff] = useState('');
  const [filterSubId, setFilterSubId] = useState('');
  const [editingId, setEditingId] = useState<number | null>(null);

  const [form, setForm] = useState({
    title: '', content: '', subjectId: '', difficulty: 'Easy', tags: '', maxScore: 10,
    allowedLanguages: 'cpp,python,sql', maxSubmissions: '', dueAt: '',
    compareMode: 'IgnoreTrailingWhitespace', checkerScript: ''
  });
  const [testCases, setTestCases] = useState<TestCaseForm[]>([emptyTc(false)]);
  const [msg, setMsg] = useState('');

  const load = useCallback(() => {
    const params = new URLSearchParams();
    if (filterDiff) params.set('difficulty', filterDiff);
    if (filterSubId) params.set('subjectId', filterSubId);
    const qs = params.toString() ? `?${params.toString()}` : '';
    api.get(`/api/bank/questions${qs}`).then(r => setList(r.data));
  }, [filterDiff, filterSubId]);

  useEffect(() => {
    api.get('/api/exams/subjects').then(r => setSubjects(r.data)).catch(() => {});
  }, []);

  useEffect(() => { load(); }, [load]);

  const resetForm = () => {
    setEditingId(null);
    setForm({
      title: '', content: '', subjectId: '', difficulty: 'Easy', tags: '', maxScore: 10,
      allowedLanguages: 'cpp,python,sql', maxSubmissions: '', dueAt: '',
      compareMode: 'IgnoreTrailingWhitespace', checkerScript: ''
    });
    setTestCases([emptyTc(false)]);
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg('');
    const payload = {
      ...form,
      subjectId: form.subjectId ? Number(form.subjectId) : null,
      maxSubmissions: form.maxSubmissions ? Number(form.maxSubmissions) : null,
      dueAt: form.dueAt ? new Date(form.dueAt).toISOString() : null,
      testCases
    };

    if (editingId) {
      await api.put(`/api/bank/questions/${editingId}`, payload);
      setMsg(`✅ Đã cập nhật bài #${editingId} (tăng TestVersion)!`);
    } else {
      await api.post('/api/bank/questions', payload);
      setMsg('✅ Đã thêm bài vào Ngân hàng câu hỏi!');
    }
    resetForm();
    load();
  };

  const startEdit = async (id: number) => {
    const { data } = await api.get(`/api/bank/questions/${id}`);
    setEditingId(id);
    setForm({
      title: data.title,
      content: data.content,
      subjectId: data.subjectId ? String(data.subjectId) : '',
      difficulty: data.difficulty,
      tags: data.tags || '',
      maxScore: data.maxScore,
      allowedLanguages: data.allowedLanguages || 'cpp,python,sql',
      maxSubmissions: data.maxSubmissions ? String(data.maxSubmissions) : '',
      dueAt: data.dueAt ? data.dueAt.slice(0, 16) : '',
      compareMode: data.compareMode || 'IgnoreTrailingWhitespace',
      checkerScript: data.checkerScript || ''
    });
    setTestCases(data.testCases?.length ? data.testCases : [emptyTc(false)]);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  };

  const deleteQuestion = async (id: number) => {
    if (!confirm(`Xóa bài tập #${id} khỏi Ngân hàng câu hỏi?`)) return;
    await api.delete(`/api/bank/questions/${id}`);
    setMsg(`🗑️ Đã xóa bài #${id}.`);
    load();
  };

  const rejudgeQuestion = async (id: number) => {
    const reason = prompt(`Lý do chấm lại (Rejudge) câu hỏi #${id}:`, 'Cập nhật test case');
    if (reason === null) return;
    const { data } = await api.post(`/api/teacher/grading/rejudge/${id}`, { reason });
    setMsg(`🔄 Đã đẩy ${data.requeuedCount} bài vào hàng đợi Rejudge (v${data.testVersion}).`);
    load();
  };

  const diffBadge = (d: string) =>
    d === 'Easy' ? 'badge-green' : d === 'Medium' ? 'badge-yellow' : 'badge-red';

  const downloadSampleCsv = () => {
    const csv = '\uFEFFTitle,Content,Difficulty,Tags,MaxScore,AllowedLanguages,SampleInput,SampleOutput,HiddenInput,HiddenOutput\n'
      + '"Tính tổng hai số","Nhập 2 số nguyên a, b và in ra a + b",Easy,"Basic,Math",10,"cpp,python","3 5","8","100 250","350"\n'
      + '"Kiểm tra số nguyên tố","Nhập n, in YES nếu là số nguyên tố ngược lại NO",Medium,"Math,Loop",10,"cpp,python","7","YES","12","NO"\n';
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'mau-ngan-hang-cau-hoi.csv';
    a.click();
    URL.revokeObjectURL(url);
  };

  const parseCsvLine = (line: string) => {
    const out: string[] = [];
    let cur = '';
    let inQuotes = false;
    for (let i = 0; i < line.length; i++) {
      const ch = line[i];
      if (ch === '"') {
        if (inQuotes && line[i + 1] === '"') { cur += '"'; i++; }
        else inQuotes = !inQuotes;
      } else if (ch === ',' && !inQuotes) {
        out.push(cur); cur = '';
      } else {
        cur += ch;
      }
    }
    out.push(cur);
    return out.map(x => x.trim());
  };

  const handleBulkImportFile = async (file: File) => {
    setMsg('');
    const text = await file.text();
    let payload: any[] = [];

    if (file.name.toLowerCase().endsWith('.json')) {
      const parsed = JSON.parse(text);
      payload = Array.isArray(parsed) ? parsed : [parsed];
    } else {
      const lines = text.replace(/^\uFEFF/, '').split(/\r?\n/).filter(l => l.trim().length > 0);
      if (lines.length < 2) return alert('File CSV cần có dòng tiêu đề và ít nhất 1 dòng dữ liệu.');
      for (let i = 1; i < lines.length; i++) {
        const cols = parseCsvLine(lines[i]);
        if (!cols[0]) continue;
        const tcs: TestCaseForm[] = [];
        if (cols[6] !== undefined || cols[7] !== undefined) {
          tcs.push({ input: cols[6] || '', expectedOutput: cols[7] || '', isHidden: false, timeLimitMs: 2000, memoryLimitMb: 256, weight: 1 });
        }
        if (cols[8] !== undefined || cols[9] !== undefined) {
          tcs.push({ input: cols[8] || '', expectedOutput: cols[9] || '', isHidden: true, timeLimitMs: 2000, memoryLimitMb: 256, weight: 1 });
        }
        payload.push({
          title: cols[0],
          content: cols[1] || cols[0],
          subjectId: form.subjectId ? Number(form.subjectId) : null,
          difficulty: cols[2] || 'Easy',
          tags: cols[3] || 'General',
          maxScore: Number(cols[4]) || 10,
          allowedLanguages: cols[5] || 'cpp,python,sql',
          testCases: tcs
        });
      }
    }

    if (payload.length === 0) return alert('Không đọc được câu hỏi nào từ file.');
    const { data } = await api.post('/api/bank/import', payload);
    setMsg(`📥 Đã import thành công ${data.importedCount} câu hỏi vào Ngân hàng!`);
    load();
  };

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1rem' }}>
        <h2 className="page-title" style={{ marginBottom: 0 }}>🏦 Ngân hàng câu hỏi Code / SQL</h2>
        {canModify && (
          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <button type="button" className="btn btn-secondary btn-sm" onClick={downloadSampleCsv}>
              📄 Tải file mẫu CSV (Excel)
            </button>
            <label className="btn btn-primary btn-sm" style={{ cursor: 'pointer' }}>
              📥 Import hàng loạt (CSV / JSON)
              <input type="file" accept=".csv,.json" style={{ display: 'none' }}
                onChange={async e => {
                  const f = e.target.files?.[0];
                  if (f) await handleBulkImportFile(f).catch(err => alert(err?.response?.data || 'Lỗi định dạng file import!'));
                  e.target.value = '';
                }} />
            </label>
          </div>
        )}
      </div>
      {msg && <div className="alert alert-info">{msg}</div>}

      {canModify && (
      <div className="card" style={{ marginBottom: '1.5rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem' }}>
          <h3 style={{ fontSize: '1rem' }}>
            {editingId ? `✏️ Đang sửa bài #${editingId}` : '+ Thêm bài tập vào Ngân hàng'}
          </h3>
          {editingId && (
            <button type="button" className="btn btn-secondary btn-sm" onClick={resetForm}>Hủy sửa</button>
          )}
        </div>

        <form onSubmit={submit}>
          <div style={{ display: 'grid', gridTemplateColumns: '2fr 1.2fr 1fr 1fr 0.8fr', gap: '0.65rem', marginBottom: '0.75rem' }}>
            <input className="form-input" placeholder="Tiêu đề bài (VD: Tổng 2 số)"
              value={form.title} onChange={e => setForm({ ...form, title: e.target.value })} required />
            <select className="form-select" value={form.subjectId}
              onChange={e => setForm({ ...form, subjectId: e.target.value })}>
              <option value="">-- Chọn môn học --</option>
              {subjects.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}
            </select>
            <select className="form-select" value={form.difficulty}
              onChange={e => setForm({ ...form, difficulty: e.target.value })}>
              <option value="Easy">Easy</option>
              <option value="Medium">Medium</option>
              <option value="Hard">Hard</option>
            </select>
            <input className="form-input" placeholder="Tags (Array,SQL...)"
              value={form.tags} onChange={e => setForm({ ...form, tags: e.target.value })} />
            <input type="number" className="form-input" placeholder="Điểm"
              value={form.maxScore} onChange={e => setForm({ ...form, maxScore: Number(e.target.value) })} />
          </div>

          <div className="form-group">
            <textarea className="form-input" rows={3} placeholder="Đề bài chi tiết (Input / Output / Ràng buộc)..."
              value={form.content} onChange={e => setForm({ ...form, content: e.target.value })} required />
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr 1.2fr', gap: '0.65rem', marginBottom: '0.75rem' }}>
            <div>
              <label className="form-label">Ngôn ngữ cho phép</label>
              <input className="form-input" placeholder="cpp,python,sql,java,javascript"
                value={form.allowedLanguages} onChange={e => setForm({ ...form, allowedLanguages: e.target.value })} />
            </div>
            <div>
              <label className="form-label">Số lần nộp tối đa</label>
              <input type="number" className="form-input" placeholder="Không giới hạn"
                value={form.maxSubmissions} onChange={e => setForm({ ...form, maxSubmissions: e.target.value })} />
            </div>
            <div>
              <label className="form-label">Hạn nộp (tùy chọn)</label>
              <input type="datetime-local" className="form-input"
                value={form.dueAt} onChange={e => setForm({ ...form, dueAt: e.target.value })} />
            </div>
            <div>
              <label className="form-label">Chế độ chấm Output</label>
              <select className="form-select" value={form.compareMode}
                onChange={e => setForm({ ...form, compareMode: e.target.value })}>
                <option value="IgnoreTrailingWhitespace">Chuẩn (Bỏ khoảng trắng)</option>
                <option value="FloatTolerance">Số thực (Sai số 1e-6)</option>
                <option value="CustomChecker">Custom Checker (Python)</option>
              </select>
            </div>
          </div>

          {form.compareMode === 'CustomChecker' && (
            <div className="form-group">
              <label className="form-label">Script checker.py (exit 0 = AC; argv[1..3] = input, expected, actual)</label>
              <textarea className="form-input" rows={2}
                placeholder="import sys; # doc sys.argv[1], sys.argv[3], sys.exit(0)"
                value={form.checkerScript} onChange={e => setForm({ ...form, checkerScript: e.target.value })} />
            </div>
          )}

          <div style={{ marginBottom: '0.75rem' }}>
            <label className="form-label">Test Cases (Input/Output &gt; 4KB tự động lưu ra file Storage)</label>
            {testCases.map((tc, i) => (
              <div key={i} style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 80px 85px auto auto', gap: '0.45rem', marginBottom: '0.5rem', alignItems: 'center' }}>
                <textarea className="form-input" rows={2} placeholder="Input" value={tc.input}
                  onChange={e => setTestCases(prev => prev.map((x, idx) => idx === i ? { ...x, input: e.target.value } : x))} />
                <textarea className="form-input" rows={2} placeholder="Expected Output" value={tc.expectedOutput}
                  onChange={e => setTestCases(prev => prev.map((x, idx) => idx === i ? { ...x, expectedOutput: e.target.value } : x))} />
                <input type="number" step="0.5" className="form-input" title="Trọng số điểm" placeholder="Weight" value={tc.weight}
                  onChange={e => setTestCases(prev => prev.map((x, idx) => idx === i ? { ...x, weight: Number(e.target.value) } : x))} />
                <input type="number" className="form-input" title="Time Limit (ms)" placeholder="ms" value={tc.timeLimitMs}
                  onChange={e => setTestCases(prev => prev.map((x, idx) => idx === i ? { ...x, timeLimitMs: Number(e.target.value) } : x))} />
                <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.8rem' }}>
                  <input type="checkbox" checked={tc.isHidden}
                    onChange={e => setTestCases(prev => prev.map((x, idx) => idx === i ? { ...x, isHidden: e.target.checked } : x))} />
                  Ẩn
                </label>
                {testCases.length > 1 && (
                  <button type="button" className="btn btn-danger btn-sm"
                    onClick={() => setTestCases(prev => prev.filter((_, idx) => idx !== i))}>✕</button>
                )}
              </div>
            ))}
            <button type="button" className="btn btn-secondary btn-sm"
              onClick={() => setTestCases(prev => [...prev, emptyTc(true)])}>
              + Thêm test case
            </button>
          </div>

          <button type="submit" className="btn btn-primary">
            {editingId ? '💾 Cập nhật bài tập' : '💾 Lưu vào Ngân hàng'}
          </button>
        </form>
      </div>
      )}

      {/* Thanh lọc theo Môn học & Độ khó */}
      <div style={{ display: 'flex', gap: '0.75rem', marginBottom: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
        <select className="form-select" style={{ width: 240 }} value={filterSubId} onChange={e => setFilterSubId(e.target.value)}>
          <option value="">-- Tất cả môn học --</option>
          {subjects.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}
        </select>
        {['', 'Easy', 'Medium', 'Hard'].map(d => (
          <button key={d} className={`btn btn-sm ${filterDiff === d ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setFilterDiff(d)}>
            {d || 'Tất cả'}
          </button>
        ))}
      </div>

      <div className="card">
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.86rem' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Bài tập</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Môn học</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Độ khó</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Ngôn ngữ</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Tests (Ver)</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {list.map(q => (
              <tr key={q.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                <td style={{ padding: '0.55rem', fontWeight: 600 }}>{q.title}</td>
                <td style={{ padding: '0.55rem', color: '#475569' }}>{q.subjectName || '-'}</td>
                <td style={{ padding: '0.55rem' }}><span className={`badge ${diffBadge(q.difficulty)}`}>{q.difficulty}</span></td>
                <td style={{ padding: '0.55rem', color: '#64748b' }}>{q.allowedLanguages || '-'}</td>
                <td style={{ padding: '0.55rem' }}>{q.testCaseCount} (v{q.testVersion})</td>
                <td style={{ padding: '0.55rem', display: 'flex', gap: '0.35rem' }}>
                  {canModify && <button className="btn btn-secondary btn-sm" onClick={() => startEdit(q.id)}>✏️ Sửa</button>}
                  <button className="btn btn-secondary btn-sm" onClick={() => rejudgeQuestion(q.id)}>🔄 Rejudge</button>
                  {canModify && <button className="btn btn-danger btn-sm" onClick={() => deleteQuestion(q.id)}>🗑️</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
