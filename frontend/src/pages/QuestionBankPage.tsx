import { useCallback, useEffect, useState } from 'react';
import api, { extractApiError } from '../utils/api';
import { getUser } from '../utils/auth';
import { downloadCsv } from '../utils/csv';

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
  publicTestCount: number;
  hiddenTestCount: number;
  usageCount: number;
  lastUsedAt?: string;
  totalSubmissions: number;
  acRatePercent?: number | null;
}

interface TestCaseForm {
  input: string;
  expectedOutput: string;
  isHidden: boolean;
  timeLimitMs: number;
  memoryLimitMb: number;
  weight: number;
  category?: string;
  reason?: string;
}

interface SuggestResult {
  source: string;
  detectedPattern: string;
  suggestedTags: string;
  suggestedDifficulty: string;
  warnings: string[];
  testCases: TestCaseForm[];
}

interface ValidationRow {
  index: number;
  passed?: boolean;
  status: string;
  actualOutput?: string;
  expectedOutput?: string;
  error?: string | null;
  elapsedMs: number;
}

const emptyTc = (isHidden = false): TestCaseForm => ({
  input: '', expectedOutput: '', isHidden, timeLimitMs: 2000, memoryLimitMb: 256, weight: 1
});

const categoryLabel = (cat?: string) => {
  switch (cat) {
    case 'sample': return 'Mẫu';
    case 'edge': return 'Biên nhỏ';
    case 'boundary': return 'Biên lớn';
    case 'stress': return 'Hiệu năng';
    case 'sql_empty': return 'Bảng rỗng';
    case 'sql_threshold': return 'Sát ngưỡng';
    case 'sql_null_dup': return 'NULL / Trùng';
    default: return cat || 'Gợi ý';
  }
};

export default function QuestionBankPage() {
  const user = getUser();
  const canModify = user?.role === 'Teacher' || user?.role === 'Admin';
  const [list, setList] = useState<BankQuestion[]>([]);
  const [subjects, setSubjects] = useState<{ id: number; code: string; name: string }[]>([]);
  const [filterDiff, setFilterDiff] = useState('');
  const [filterSubId, setFilterSubId] = useState('');
  const [filterSearch, setFilterSearch] = useState('');
  const [filterTag, setFilterTag] = useState('');
  const [editingId, setEditingId] = useState<number | null>(null);

  const [form, setForm] = useState({
    title: '', content: '', subjectId: '', difficulty: 'Easy', tags: '', maxScore: 10,
    allowedLanguages: 'cpp,python,sql', maxSubmissions: '', dueAt: '',
    compareMode: 'IgnoreTrailingWhitespace', checkerScript: ''
  });
  const [testCases, setTestCases] = useState<TestCaseForm[]>([emptyTc(false)]);
  const [msg, setMsg] = useState('');
  const [errorMsg, setErrorMsg] = useState('');

  // Auto-suggest & Reference solution state
  const [useAiSuggest, setUseAiSuggest] = useState(false);
  const [suggestLoading, setSuggestLoading] = useState(false);
  const [suggestResult, setSuggestResult] = useState<SuggestResult | null>(null);
  const [showRefPanel, setShowRefPanel] = useState(false);
  const [refLang, setRefLang] = useState('python');
  const [refCode, setRefCode] = useState('');
  const [refLoading, setRefLoading] = useState(false);
  const [refRecommendedTl, setRefRecommendedTl] = useState<number | null>(null);
  const [validationRows, setValidationRows] = useState<ValidationRow[]>([]);
  const [validationWarnings, setValidationWarnings] = useState<string[]>([]);

  const load = useCallback(() => {
    const params = new URLSearchParams();
    if (filterDiff) params.set('difficulty', filterDiff);
    if (filterSubId) params.set('subjectId', filterSubId);
    if (filterSearch.trim()) params.set('search', filterSearch.trim());
    if (filterTag.trim()) params.set('tag', filterTag.trim());
    const qs = params.toString() ? `?${params.toString()}` : '';
    api.get(`/api/bank/questions${qs}`).then(r => setList(r.data)).catch(() => {});
  }, [filterDiff, filterSubId, filterSearch, filterTag]);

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
    setSuggestResult(null);
    setValidationRows([]);
    setValidationWarnings([]);
    setRefRecommendedTl(null);
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setMsg('');
    setErrorMsg('');
    const payload = {
      ...form,
      subjectId: form.subjectId ? Number(form.subjectId) : null,
      maxSubmissions: form.maxSubmissions ? Number(form.maxSubmissions) : null,
      dueAt: form.dueAt ? new Date(form.dueAt).toISOString() : null,
      testCases: testCases.map(tc => ({
        input: tc.input,
        expectedOutput: tc.expectedOutput,
        isHidden: tc.isHidden,
        timeLimitMs: Number(tc.timeLimitMs) || 2000,
        memoryLimitMb: Number(tc.memoryLimitMb) || 256,
        weight: Number(tc.weight) > 0 ? Number(tc.weight) : 1
      }))
    };

    try {
      if (editingId) {
        await api.put(`/api/bank/questions/${editingId}`, payload);
        setMsg(`✅ Đã cập nhật bài #${editingId} (tăng TestVersion)!`);
      } else {
        await api.post('/api/bank/questions', payload);
        setMsg('✅ Đã thêm bài vào Ngân hàng câu hỏi!');
      }
      resetForm();
      load();
    } catch (err: any) {
      setErrorMsg(err?.response?.data || 'Không thể lưu câu hỏi.');
    }
  };

  const populateFormFromDetail = async (id: number, asClone: boolean) => {
    const { data } = await api.get(`/api/bank/questions/${id}`);
    setEditingId(asClone ? null : id);
    setForm({
      title: asClone ? `${data.title} (Bản sao)` : data.title,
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
    setSuggestResult(null);
    setValidationRows([]);
    setValidationWarnings([]);
    if ((data.allowedLanguages || '').trim().toLowerCase() === 'sql') setRefLang('sql');
    window.scrollTo({ top: 0, behavior: 'smooth' });
  };

  const deleteQuestion = async (id: number) => {
    if (!confirm(`Xóa bài tập #${id} khỏi Ngân hàng câu hỏi?`)) return;
    setErrorMsg('');
    try {
      await api.delete(`/api/bank/questions/${id}`);
      setMsg(`🗑️ Đã xóa bài #${id}.`);
      load();
    } catch (err: any) {
      setErrorMsg(err?.response?.data || 'Không thể xóa bài tập (có thể đang được dùng trong đề thi).');
    }
  };

  const rejudgeQuestion = async (id: number) => {
    const reason = prompt(`Lý do chấm lại (Rejudge) câu hỏi #${id}:`, 'Cập nhật test case');
    if (reason === null) return;
    const { data } = await api.post(`/api/teacher/grading/rejudge/${id}`, { reason });
    setMsg(`🔄 Đã đẩy ${data.requeuedCount} bài vào hàng đợi Rejudge (v${data.testVersion}).`);
    load();
  };

  const updateSuggestedCase = <K extends keyof TestCaseForm>(idx: number, field: K, value: TestCaseForm[K]) => {
    setSuggestResult(prev => prev
      ? { ...prev, testCases: prev.testCases.map((tc, i) => i === idx ? { ...tc, [field]: value } : tc) }
      : prev);
  };

  const removeSuggestedCase = (idx: number) => {
    setSuggestResult(prev => prev
      ? { ...prev, testCases: prev.testCases.filter((_, i) => i !== idx) }
      : prev);
  };

  const addSuggestedCase = () => {
    setSuggestResult(prev => prev
      ? { ...prev, testCases: [...prev.testCases, { ...emptyTc(true), category: 'edge', reason: 'Test case do giảng viên tự thêm.' }] }
      : prev);
  };

  const handleSuggestTestCases = async () => {
    setErrorMsg('');
    setSuggestLoading(true);
    try {
      const { data } = await api.post('/api/bank/suggest-testcases', {
        title: form.title,
        content: form.content,
        tags: form.tags,
        difficulty: form.difficulty,
        allowedLanguages: form.allowedLanguages,
        useAi: useAiSuggest,
        targetCount: 10
      });
      setSuggestResult(data);
      if (data.detectedPattern === 'SQL') setRefLang('sql');
      setShowRefPanel(true);
    } catch (err: any) {
      setErrorMsg(extractApiError(err, 'Không thể gợi ý test case.'));
    } finally {
      setSuggestLoading(false);
    }
  };

  const applySuggestedCases = (mode: 'replace' | 'append') => {
    if (!suggestResult) return;
    const mapped = suggestResult.testCases.map(tc => ({
      input: tc.input,
      expectedOutput: tc.expectedOutput || '',
      isHidden: tc.isHidden,
      timeLimitMs: tc.timeLimitMs || 2000,
      memoryLimitMb: tc.memoryLimitMb || 256,
      weight: tc.weight || 1,
      category: tc.category,
      reason: tc.reason
    }));
    setTestCases(prev => mode === 'replace' ? mapped : [...prev.filter(x => x.input.trim() || x.expectedOutput.trim()), ...mapped]);
    setMsg(`✨ Đã ${mode === 'replace' ? 'áp dụng' : 'bổ sung'} ${mapped.length} test case gợi ý.`);
  };

  const handleGenerateOutputs = async () => {
    setErrorMsg('');
    setMsg('');
    setRefLoading(true);
    try {
      const { data } = await api.post('/api/bank/generate-outputs', {
        language: refLang,
        referenceCode: refCode,
        testCases: testCases.map(tc => ({
          input: tc.input,
          expectedOutput: tc.expectedOutput,
          isHidden: tc.isHidden,
          timeLimitMs: Number(tc.timeLimitMs) || 2000,
          memoryLimitMb: Number(tc.memoryLimitMb) || 256,
          weight: Number(tc.weight) || 1
        })),
        compareMode: form.compareMode
      });
      setRefRecommendedTl(data.recommendedTimeLimitMs);
      setValidationRows(data.results || []);
      setTestCases(prev => prev.map((tc, idx) => {
        const res = data.results?.find((r: ValidationRow) => r.index === idx);
        if (res && res.status === 'Success' && res.expectedOutput !== undefined) {
          return { ...tc, expectedOutput: res.expectedOutput };
        }
        return tc;
      }));
      setMsg(`⚡ Đã chạy lời giải mẫu: thành công ${data.successCount}/${data.total} test (max ${data.maxElapsedMs}ms, gợi ý TimeLimit ${data.recommendedTimeLimitMs}ms).`);
    } catch (err: any) {
      setErrorMsg(extractApiError(err, 'Lỗi khi chạy lời giải mẫu.'));
    } finally {
      setRefLoading(false);
    }
  };

  const handleValidateTests = async () => {
    setErrorMsg('');
    setRefLoading(true);
    try {
      const { data } = await api.post('/api/bank/validate-tests', {
        language: refLang,
        referenceCode: refCode,
        testCases: testCases.map(tc => ({
          input: tc.input,
          expectedOutput: tc.expectedOutput,
          isHidden: tc.isHidden,
          timeLimitMs: Number(tc.timeLimitMs) || 2000,
          memoryLimitMb: Number(tc.memoryLimitMb) || 256,
          weight: Number(tc.weight) || 1
        })),
        compareMode: form.compareMode
      });
      setValidationWarnings(data.warnings || []);
      setValidationRows(data.results || []);
      if (data.ranReference) {
        setMsg(`✓ Kiểm chứng bộ test: ${data.passedCount}/${data.totalCount} test case AC.`);
      } else {
        setMsg('ℹ️ Đã kiểm tra chất lượng cấu trúc bộ test (chưa chạy lời giải mẫu).');
      }
    } catch (err: any) {
      setErrorMsg(extractApiError(err, 'Lỗi khi kiểm tra bộ test.'));
    } finally {
      setRefLoading(false);
    }
  };

  const diffBadge = (d: string) =>
    d === 'Easy' ? 'badge-green' : d === 'Medium' ? 'badge-yellow' : 'badge-red';

  const exportBankCsv = () => {
    downloadCsv(
      'ngan-hang-cau-hoi.csv',
      ['ID', 'Title', 'Subject', 'Difficulty', 'Tags', 'MaxScore', 'AllowedLanguages', 'PublicTests', 'HiddenTests', 'TestVersion', 'UsageCount', 'TotalSubmissions', 'AcRatePercent'],
      list.map(q => [
        q.id, q.title, q.subjectName || '', q.difficulty, q.tags || '', q.maxScore,
        q.allowedLanguages || '', q.publicTestCount, q.hiddenTestCount, q.testVersion,
        q.usageCount, q.totalSubmissions, q.acRatePercent ?? ''
      ])
    );
  };

  const exportBankJson = () => {
    const blob = new Blob([JSON.stringify(list, null, 2)], { type: 'application/json;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'ngan-hang-cau-hoi.json';
    a.click();
    URL.revokeObjectURL(url);
  };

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
    let payload: Record<string, unknown>[] = [];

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

  // Kiểm tra nhanh chất lượng bộ test ngay trên UI
  const publicCount = testCases.filter(t => !t.isHidden).length;
  const hiddenCount = testCases.filter(t => t.isHidden).length;
  const emptyOutputCount = testCases.filter(t => !t.expectedOutput.trim()).length;

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1rem' }}>
        <h2 className="page-title" style={{ marginBottom: 0 }}>🏦 Ngân hàng câu hỏi Code / SQL</h2>
        <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
          <button type="button" className="btn btn-success btn-sm" onClick={exportBankCsv} disabled={list.length === 0}>
            📥 Xuất CSV
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={exportBankJson}>
            📤 Xuất JSON
          </button>
          {canModify && (
            <>
              <button type="button" className="btn btn-secondary btn-sm" onClick={downloadSampleCsv}>
                📄 File mẫu CSV
              </button>
              <label className="btn btn-primary btn-sm" style={{ cursor: 'pointer' }}>
                📥 Import CSV / JSON
                <input type="file" accept=".csv,.json" style={{ display: 'none' }}
                  onChange={async e => {
                    const f = e.target.files?.[0];
                    if (f) await handleBulkImportFile(f).catch(err => alert(err?.response?.data || 'Lỗi định dạng file import!'));
                    e.target.value = '';
                  }} />
              </label>
            </>
          )}
        </div>
      </div>

      {msg && <div className="alert alert-info">{msg}</div>}
      {errorMsg && <div className="alert" style={{ background: '#fee2e2', color: '#991b1b', border: '1px solid #fecaca', marginBottom: '1rem', padding: '0.75rem 1rem', borderRadius: 8 }}>{errorMsg}</div>}

      {canModify && (
        <div className="card" style={{ marginBottom: '1.5rem' }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem', flexWrap: 'wrap', gap: '0.5rem' }}>
            <h3 style={{ fontSize: '1rem', margin: 0 }}>
              {editingId ? `✏️ Đang sửa bài #${editingId}` : '+ Thêm bài tập vào Ngân hàng'}
            </h3>
            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
              <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.8rem', color: '#475569' }}>
                <input type="checkbox" checked={useAiSuggest} onChange={e => setUseAiSuggest(e.target.checked)} />
                Dùng AI (Gemini nếu cấu hình)
              </label>
              <button type="button" className="btn btn-secondary btn-sm" onClick={handleSuggestTestCases} disabled={suggestLoading}>
                {suggestLoading ? '⏳ Đang phân tích...' : '✨ Gợi ý Test Case'}
              </button>
              {editingId && (
                <button type="button" className="btn btn-secondary btn-sm" onClick={resetForm}>Hủy sửa</button>
              )}
            </div>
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
              <textarea className="form-input" rows={3} placeholder="Đề bài chi tiết (Input / Output / Ràng buộc / Schema bảng SQL)..."
                value={form.content} onChange={e => setForm({ ...form, content: e.target.value })} required />
            </div>

            {/* Khung kết quả gợi ý test case (cho phép chỉnh sửa trực tiếp trước khi áp dụng) */}
            {suggestResult && (
              <div style={{ background: '#eff6ff', border: '1px solid #bfdbfe', borderRadius: 10, padding: '0.85rem', marginBottom: '0.9rem' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem', marginBottom: '0.5rem' }}>
                  <div style={{ fontSize: '0.85rem' }}>
                    <strong>✨ Đề xuất ({suggestResult.detectedPattern})</strong> —{' '}
                    <span className="badge badge-green">
                      {suggestResult.testCases.length} test case ({suggestResult.testCases.filter(t => !t.isHidden).length} mẫu / {suggestResult.testCases.filter(t => t.isHidden).length} ẩn)
                    </span>
                    {' · '}nguồn: <code>{suggestResult.source}</code>
                    {' · '}Tags: <strong>{suggestResult.suggestedTags}</strong>
                    {' · '}Độ khó: <strong>{suggestResult.suggestedDifficulty}</strong>
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                    <button type="button" className="btn btn-secondary btn-sm"
                      onClick={() => setForm(prev => ({ ...prev, tags: suggestResult.suggestedTags, difficulty: suggestResult.suggestedDifficulty }))}>
                      Áp dụng Tag & Độ khó
                    </button>
                    <button type="button" className="btn btn-primary btn-sm" disabled={suggestResult.testCases.length === 0}
                      onClick={() => applySuggestedCases('replace')}>
                      Thay thế bộ test
                    </button>
                    <button type="button" className="btn btn-secondary btn-sm" disabled={suggestResult.testCases.length === 0}
                      onClick={() => applySuggestedCases('append')}>
                      + Nối thêm
                    </button>
                    <button type="button" className="btn btn-secondary btn-sm" onClick={addSuggestedCase}>
                      + Thêm dòng
                    </button>
                    <button type="button" className="btn btn-secondary btn-sm" onClick={() => setSuggestResult(null)}>
                      Đóng
                    </button>
                  </div>
                </div>
                {suggestResult.warnings.map((w, idx) => (
                  <div key={idx} style={{ fontSize: '0.78rem', color: '#1e40af', marginBottom: '0.35rem' }}>ℹ️ {w}</div>
                ))}
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem', marginTop: '0.5rem', maxHeight: 460, overflowY: 'auto', paddingRight: '0.2rem' }}>
                  {suggestResult.testCases.map((st, idx) => (
                    <div key={idx} style={{ background: '#fff', border: '1px solid #dbeafe', borderRadius: 8, padding: '0.55rem', fontSize: '0.78rem' }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.35rem', flexWrap: 'wrap', gap: '0.4rem' }}>
                        <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', flexWrap: 'wrap' }}>
                          <strong>#{idx + 1}</strong>
                          <span className={`badge ${st.isHidden ? 'badge-yellow' : 'badge-green'}`}>
                            {categoryLabel(st.category)} ({st.isHidden ? 'Ẩn' : 'Mẫu'})
                          </span>
                          <span style={{ color: '#475569' }}>{st.reason}</span>
                        </div>
                        <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                          <label style={{ display: 'flex', alignItems: 'center', gap: '0.2rem', fontSize: '0.75rem' }}>
                            <span>w=</span>
                            <input type="number" step="0.5" min="0.5" className="form-input"
                              style={{ width: 58, padding: '0.15rem 0.3rem', fontSize: '0.75rem' }}
                              value={st.weight}
                              onChange={e => updateSuggestedCase(idx, 'weight', Number(e.target.value))} />
                          </label>
                          <label style={{ display: 'flex', alignItems: 'center', gap: '0.2rem', fontSize: '0.75rem' }}>
                            <span>ms=</span>
                            <input type="number" step="100" min="100" className="form-input"
                              style={{ width: 68, padding: '0.15rem 0.3rem', fontSize: '0.75rem' }}
                              value={st.timeLimitMs}
                              onChange={e => updateSuggestedCase(idx, 'timeLimitMs', Number(e.target.value))} />
                          </label>
                          <label style={{ display: 'flex', alignItems: 'center', gap: '0.25rem', fontSize: '0.75rem' }}>
                            <input type="checkbox" checked={st.isHidden}
                              onChange={e => updateSuggestedCase(idx, 'isHidden', e.target.checked)} />
                            Ẩn
                          </label>
                          <button type="button" className="btn btn-danger btn-sm" style={{ padding: '0.15rem 0.45rem' }}
                            title="Xóa test gợi ý này" onClick={() => removeSuggestedCase(idx)}>✕</button>
                        </div>
                      </div>
                      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.45rem' }}>
                        <textarea className="form-input" rows={2}
                          style={{ fontFamily: 'monospace', fontSize: '0.74rem', padding: '0.35rem' }}
                          placeholder={`Input #${idx + 1}`}
                          value={st.input}
                          onChange={e => updateSuggestedCase(idx, 'input', e.target.value)} />
                        <textarea className="form-input" rows={2}
                          style={{ fontFamily: 'monospace', fontSize: '0.74rem', padding: '0.35rem' }}
                          placeholder="Expected Output (tự nhập hoặc để trống rồi bấm 'Tự sinh Output')"
                          value={st.expectedOutput}
                          onChange={e => updateSuggestedCase(idx, 'expectedOutput', e.target.value)} />
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            )}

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

            {/* Panel lời giải mẫu: tự sinh ExpectedOutput + kiểm chứng bộ test */}
            <div style={{ border: '1px solid #cbd5e1', borderRadius: 8, padding: '0.65rem', marginBottom: '0.75rem', background: '#f8fafc' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', cursor: 'pointer' }}
                onClick={() => setShowRefPanel(s => !s)}>
                <strong style={{ fontSize: '0.85rem' }}>
                  {showRefPanel ? '▾' : '▸'} 🧪 Lời giải mẫu (tự sinh Expected Output & kiểm tra bộ test)
                </strong>
                <span style={{ fontSize: '0.75rem', color: '#64748b' }}>Chạy trực tiếp qua SQL / Docker Sandbox</span>
              </div>
              {showRefPanel && (
                <div style={{ marginTop: '0.65rem' }}>
                  <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '0.5rem', flexWrap: 'wrap', alignItems: 'center' }}>
                    <select className="form-select" style={{ width: 160 }} value={refLang} onChange={e => setRefLang(e.target.value)}>
                      <option value="python">Python 3</option>
                      <option value="cpp">C++ 17</option>
                      <option value="java">Java</option>
                      <option value="javascript">JavaScript</option>
                      <option value="sql">SQL (SQLite)</option>
                    </select>
                    <button type="button" className="btn btn-primary btn-sm" onClick={handleGenerateOutputs} disabled={refLoading}>
                      {refLoading ? '⏳ Đang chạy...' : '⚡ Tự sinh Expected Output'}
                    </button>
                    <button type="button" className="btn btn-secondary btn-sm" onClick={handleValidateTests} disabled={refLoading}>
                      ✓ Kiểm tra bộ test
                    </button>
                    {refRecommendedTl && (
                      <button type="button" className="btn btn-secondary btn-sm"
                        onClick={() => setTestCases(prev => prev.map(tc => ({ ...tc, timeLimitMs: refRecommendedTl })))}>
                        Áp dụng TL gợi ý ({refRecommendedTl}ms)
                      </button>
                    )}
                  </div>
                  <textarea className="form-input" rows={4}
                    style={{ fontFamily: 'monospace', fontSize: '0.8rem' }}
                    placeholder="Dán code lời giải chuẩn (VD: print(sum(map(int, input().split()))) hoặc SELECT ...)"
                    value={refCode} onChange={e => setRefCode(e.target.value)} />
                  {validationWarnings.length > 0 && (
                    <div style={{ marginTop: '0.45rem', fontSize: '0.78rem', color: '#92400e', background: '#fef3c7', padding: '0.45rem 0.65rem', borderRadius: 6 }}>
                      {validationWarnings.map((w, i) => <div key={i}>⚠️ {w}</div>)}
                    </div>
                  )}
                </div>
              )}
            </div>

            <div style={{ marginBottom: '0.75rem' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.35rem', flexWrap: 'wrap', gap: '0.4rem' }}>
                <label className="form-label" style={{ margin: 0 }}>
                  Test Cases ({publicCount} mẫu / {hiddenCount} ẩn · Input/Output &gt; 4KB tự lưu Storage)
                </label>
                <div style={{ display: 'flex', gap: '0.4rem', fontSize: '0.75rem' }}>
                  {publicCount === 0 && <span className="badge badge-yellow">Thiếu test mẫu</span>}
                  {hiddenCount === 0 && <span className="badge badge-yellow">Thiếu test ẩn</span>}
                  {emptyOutputCount > 0 && <span className="badge badge-red">{emptyOutputCount} test trống Output</span>}
                </div>
              </div>
              {testCases.map((tc, i) => {
                const vRow = validationRows.find(r => r.index === i);
                return (
                  <div key={i} style={{ marginBottom: '0.55rem' }}>
                    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 75px 80px auto auto', gap: '0.45rem', alignItems: 'center' }}>
                      <textarea className="form-input" rows={2} placeholder={`Input #${i + 1}`} value={tc.input}
                        onChange={e => setTestCases(prev => prev.map((x, idx) => idx === i ? { ...x, input: e.target.value } : x))} />
                      <textarea className="form-input" rows={2} placeholder={`Expected Output #${i + 1}`} value={tc.expectedOutput}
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
                    {(tc.reason || vRow) && (
                      <div style={{ display: 'flex', gap: '0.6rem', fontSize: '0.73rem', color: '#475569', marginTop: '0.15rem', flexWrap: 'wrap' }}>
                        {tc.category && <span style={{ color: '#2563eb' }}>[{categoryLabel(tc.category)}]</span>}
                        {tc.reason && <span>{tc.reason}</span>}
                        {vRow && (
                          <span style={{ color: vRow.status === 'Accepted' || vRow.status === 'Success' ? '#15803d' : '#b91c1c', fontWeight: 600 }}>
                            • {vRow.status} ({vRow.elapsedMs}ms){vRow.error ? ` — ${vRow.error}` : ''}
                          </span>
                        )}
                      </div>
                    )}
                  </div>
                );
              })}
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

      {/* Thanh tìm kiếm & lọc */}
      <div style={{ display: 'flex', gap: '0.6rem', marginBottom: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
        <input className="form-input" style={{ width: 220 }} placeholder="🔍 Tìm tiêu đề / đề bài..."
          value={filterSearch} onChange={e => setFilterSearch(e.target.value)} />
        <input className="form-input" style={{ width: 150 }} placeholder="Tag (SQL,Array...)"
          value={filterTag} onChange={e => setFilterTag(e.target.value)} />
        <select className="form-select" style={{ width: 220 }} value={filterSubId} onChange={e => setFilterSubId(e.target.value)}>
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

      <div className="card" style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.84rem' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Bài tập</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Môn học</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Độ khó</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Tests (M/Ẩn)</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Đã dùng</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Tỉ lệ AC</th>
              <th style={{ padding: '0.55rem', textAlign: 'left' }}>Thao tác</th>
            </tr>
          </thead>
          <tbody>
            {list.map(q => (
              <tr key={q.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                <td style={{ padding: '0.55rem' }}>
                  <div style={{ fontWeight: 600 }}>{q.title}</div>
                  {q.tags && <div style={{ fontSize: '0.73rem', color: '#64748b' }}>{q.tags}</div>}
                </td>
                <td style={{ padding: '0.55rem', color: '#475569' }}>{q.subjectName || '-'}</td>
                <td style={{ padding: '0.55rem' }}><span className={`badge ${diffBadge(q.difficulty)}`}>{q.difficulty}</span></td>
                <td style={{ padding: '0.55rem' }}>
                  <span>{q.publicTestCount}/{q.hiddenTestCount} (v{q.testVersion})</span>
                  {q.hiddenTestCount === 0 && <div style={{ fontSize: '0.7rem', color: '#b45309' }}>⚠ Thiếu test ẩn</div>}
                </td>
                <td style={{ padding: '0.55rem', color: '#475569' }}>{q.usageCount} lần</td>
                <td style={{ padding: '0.55rem' }}>
                  {q.acRatePercent != null ? (
                    <span className={`badge ${q.acRatePercent >= 60 ? 'badge-green' : q.acRatePercent >= 30 ? 'badge-yellow' : 'badge-red'}`}>
                      {q.acRatePercent}% ({q.totalSubmissions})
                    </span>
                  ) : <span style={{ color: '#94a3b8' }}>—</span>}
                </td>
                <td style={{ padding: '0.55rem', display: 'flex', gap: '0.3rem', flexWrap: 'wrap' }}>
                  {canModify && <button className="btn btn-secondary btn-sm" onClick={() => populateFormFromDetail(q.id, false)}>✏️ Sửa</button>}
                  {canModify && <button className="btn btn-secondary btn-sm" title="Nhân bản" onClick={() => populateFormFromDetail(q.id, true)}>📋</button>}
                  <button className="btn btn-secondary btn-sm" onClick={() => rejudgeQuestion(q.id)}>🔄</button>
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
