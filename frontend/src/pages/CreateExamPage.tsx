import { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import api, { extractApiError } from '../utils/api';

interface Subject { id: number; code: string; name: string; }
interface Classroom { id: number; code: string; name: string; }
interface BankPoolSummary {
  usedSubjectId?: number | null;
  allSubjects: boolean;
  unfilteredTotalCount: number;
  totalCount: number;
  totalEasy: number;
  totalMedium: number;
  totalHard: number;
  excludedByClassCount: number;
  availableCount: number;
  availableEasy: number;
  availableMedium: number;
  availableHard: number;
}
interface BankItem {
  id: number;
  title: string;
  difficulty: string;
  tags?: string;
  maxScore: number;
  allowedLanguages?: string;
  publicTestCount: number;
  hiddenTestCount: number;
  usageCount: number;
  usedInClassBefore?: boolean;
}
interface PreviewVariant {
  variantCode: string;
  questionIds: number[];
  questions: BankItem[];
}
interface ManualTestCase {
  input: string;
  expectedOutput: string;
  isHidden: boolean;
  timeLimitMs: number;
  memoryLimitMb: number;
  weight: number;
}
interface ManualQuestion {
  title: string;
  content: string;
  type: 'MultipleChoice' | 'Essay' | 'Code';
  maxScore: number;
  optionsJson: string;
  correctOption: string;
  rubricJson: string;
  allowedLanguages: string;
  compareMode: string;
  tags: string;
  saveToBank: boolean;
  testCases: ManualTestCase[];
}

export default function CreateExamPage() {
  const navigate = useNavigate();
  const [subjects, setSubjects] = useState<Subject[]>([]);
  const [classrooms, setClassrooms] = useState<Classroom[]>([]);
  const [form, setForm] = useState({
    title: '', description: '', subjectId: '', classroomId: '',
    startTime: '', endTime: '', durationMinutes: 60
  });
  const [step, setStep] = useState<'info' | 'questions'>('info');
  const [activeTab, setActiveTab] = useState<'bank' | 'matrix' | 'manual'>('bank');
  const [examId, setExamId] = useState<number | null>(null);
  const [saving, setSaving] = useState(false);
  const [msg, setMsg] = useState('');
  const [errorMsg, setErrorMsg] = useState('');

  // Tab 1: Smart picker from Question Bank
  const [bankList, setBankList] = useState<BankItem[]>([]);
  const [poolSubjectId, setPoolSubjectId] = useState('');
  const [poolSummary, setPoolSummary] = useState<BankPoolSummary | null>(null);
  const [bankSearch, setBankSearch] = useState('');
  const [bankDiff, setBankDiff] = useState('');
  const [bankTag, setBankTag] = useState('');
  const [basket, setBasket] = useState<BankItem[]>([]);
  const [excludeRecent, setExcludeRecent] = useState(true);
  const [suggestCounts, setSuggestCounts] = useState({ easyCount: 1, mediumCount: 1, hardCount: 0 });
  const [bankWarnings, setBankWarnings] = useState<string[]>([]);

  // Tab 2: Matrix multi-variant generation + preview
  const [matrix, setMatrix] = useState({ variantCount: 3, easyCount: 1, mediumCount: 1, hardCount: 0, tags: '' });
  const [previewVariants, setPreviewVariants] = useState<PreviewVariant[]>([]);
  const [matrixWarnings, setMatrixWarnings] = useState<string[]>([]);

  // Tab 3: Manual questions
  const [questions, setQuestions] = useState<ManualQuestion[]>([]);

  useEffect(() => {
    api.get('/api/exams/subjects').then(r => setSubjects(r.data)).catch(() => {});
    api.get('/api/classrooms/my').then(r => setClassrooms(r.data)).catch(() => {});
  }, []);

  const loadBank = useCallback(() => {
    const params = new URLSearchParams();
    if (poolSubjectId) params.set('subjectId', poolSubjectId);
    if (bankDiff) params.set('difficulty', bankDiff);
    if (bankSearch.trim()) params.set('search', bankSearch.trim());
    if (bankTag.trim()) params.set('tag', bankTag.trim());
    const qs = params.toString() ? `?${params.toString()}` : '';
    api.get(`/api/bank/questions${qs}`).then(r => setBankList(r.data)).catch(() => {});
  }, [poolSubjectId, bankDiff, bankSearch, bankTag]);

  const loadPoolSummary = useCallback(() => {
    if (!examId) return;
    const params = new URLSearchParams();
    if (poolSubjectId) {
      params.set('subjectId', poolSubjectId);
    } else {
      params.set('allSubjects', 'true');
    }
    if (activeTab === 'matrix' && matrix.tags.trim()) {
      params.set('tags', matrix.tags.trim());
    } else if (activeTab === 'bank' && bankTag.trim()) {
      params.set('tags', bankTag.trim());
    }
    params.set('excludeRecent', String(excludeRecent));
    api.get(`/api/exams/${examId}/bank-pool-summary?${params.toString()}`)
      .then(r => setPoolSummary(r.data))
      .catch(() => setPoolSummary(null));
  }, [examId, poolSubjectId, activeTab, matrix.tags, bankTag, excludeRecent]);

  useEffect(() => {
    if (step === 'questions' && activeTab === 'bank') loadBank();
  }, [step, activeTab, loadBank]);

  useEffect(() => {
    if (step === 'questions' && (activeTab === 'bank' || activeTab === 'matrix')) loadPoolSummary();
  }, [step, activeTab, loadPoolSummary]);

  const saveExam = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setMsg('');
    setErrorMsg('');
    try {
      const { data } = await api.post('/api/exams', {
        ...form,
        startTime: new Date(form.startTime).toISOString(),
        endTime: new Date(form.endTime).toISOString(),
        subjectId: form.subjectId ? Number(form.subjectId) : null,
        classroomId: form.classroomId ? Number(form.classroomId) : null
      });
      setExamId(data.id);
      setPoolSubjectId(form.subjectId);
      setStep('questions');
    } catch (ex: any) {
      setErrorMsg(extractApiError(ex, 'Không thể tạo đề thi.'));
    } finally {
      setSaving(false);
    }
  };

  const suggestQuestions = async () => {
    if (!examId) return;
    setMsg('');
    setErrorMsg('');
    setBankWarnings([]);
    try {
      const { data } = await api.post(`/api/exams/${examId}/suggest-questions`, {
        subjectId: poolSubjectId ? Number(poolSubjectId) : null,
        allSubjects: !poolSubjectId,
        easyCount: suggestCounts.easyCount,
        mediumCount: suggestCounts.mediumCount,
        hardCount: suggestCounts.hardCount,
        excludeRecentForClassroom: excludeRecent,
        excludeQuestionIds: basket.map(b => b.id)
      });
      const added: BankItem[] = data.questions || [];
      setBasket(prev => [...prev, ...added.filter(a => !prev.some(p => p.id === a.id))]);
      setBankWarnings(data.warnings || []);
      if (added.length === 0) {
        const extra = data.excludedByClassCount > 0
          ? ` (đã loại trừ ${data.excludedByClassCount} câu từng dùng ở đề khác của lớp này)`
          : '';
        setErrorMsg(`Không tìm thấy thêm câu hỏi phù hợp để gợi ý${extra}. Hãy thử chọn "Tất cả môn học" hoặc bỏ chọn "Loại trừ câu đã dùng".`);
      } else {
        setMsg(`✨ Đã gợi ý thêm ${added.length} câu hỏi cân bằng từ Ngân hàng!`);
      }
    } catch (ex: any) {
      setErrorMsg(extractApiError(ex, 'Không gợi ý được câu hỏi.'));
    }
  };

  const attachBasketToExam = async () => {
    if (!examId || basket.length === 0) return;
    setSaving(true);
    setMsg('');
    setErrorMsg('');
    try {
      const { data } = await api.post(`/api/exams/${examId}/attach-bank-questions`, {
        questionIds: basket.map(b => b.id),
        variantCode: '101'
      });
      setMsg(`✅ Đã gắn ${data.questionCount} câu hỏi vào đề thi (Mã ${data.variantCode})!`);
      setTimeout(() => navigate('/exams'), 1200);
    } catch (ex: any) {
      setErrorMsg(extractApiError(ex, 'Lỗi khi gắn câu hỏi vào đề.'));
    } finally {
      setSaving(false);
    }
  };

  const runGenerate = async (previewOnly: boolean) => {
    if (!examId) return;
    setSaving(true);
    setMsg('');
    setErrorMsg('');
    try {
      const { data } = await api.post(`/api/exams/${examId}/generate-variants`, {
        variantCount: matrix.variantCount,
        easyCount: matrix.easyCount,
        mediumCount: matrix.mediumCount,
        hardCount: matrix.hardCount,
        subjectId: poolSubjectId ? Number(poolSubjectId) : null,
        allSubjects: !poolSubjectId,
        tags: matrix.tags || null,
        excludeRecentForClassroom: excludeRecent,
        previewOnly
      });
      setPreviewVariants(data.variants || []);
      setMatrixWarnings(data.warnings || []);
      if (previewOnly) {
        setMsg(`👁 Đang xem trước ${data.variants?.length || 0} mã đề. Bấm "Chốt & Sinh mã đề" để lưu.`);
      } else {
        setMsg(`✅ Đã sinh ${data.variants.length} mã đề từ Ngân hàng câu hỏi!`);
        setTimeout(() => navigate('/exams'), 1400);
      }
    } catch (ex: any) {
      setPreviewVariants([]);
      setErrorMsg(extractApiError(ex, 'Ngân hàng câu hỏi chưa đủ câu theo ma trận.'));
    } finally {
      setSaving(false);
    }
  };

  const addQuestion = () => setQuestions(prev => [...prev, {
    title: '', content: '', type: 'MultipleChoice', maxScore: 2,
    optionsJson: '["Chọn A","Chọn B","Chọn C","Chọn D"]', correctOption: 'A',
    rubricJson: '', allowedLanguages: 'cpp,python,sql',
    compareMode: 'IgnoreTrailingWhitespace', tags: '', saveToBank: false, testCases: []
  }]);

  const updateQ = <K extends keyof ManualQuestion>(i: number, field: K, val: ManualQuestion[K]) =>
    setQuestions(prev => prev.map((q, idx) => idx === i ? { ...q, [field]: val } : q));

  const saveQuestions = async () => {
    if (!examId) return;
    setSaving(true);
    setErrorMsg('');
    try {
      for (const q of questions) {
        const { data: qData } = await api.post(`/api/exams/${examId}/questions`, {
          title: q.title,
          content: q.content,
          type: q.type,
          maxScore: q.maxScore,
          optionsJson: q.optionsJson,
          correctOption: q.correctOption,
          rubricJson: q.rubricJson,
          saveToBank: q.saveToBank,
          allowedLanguages: q.allowedLanguages,
          compareMode: q.compareMode,
          tags: q.tags,
          subjectId: form.subjectId ? Number(form.subjectId) : null
        });
        if (q.type === 'Code' && q.testCases?.length) {
          for (const tc of q.testCases) {
            await api.post(`/api/questions/${qData.id}/testcases`, tc);
          }
        }
      }
      setMsg(`✅ Đã lưu ${questions.length} câu hỏi!`);
      setTimeout(() => navigate('/exams'), 1200);
    } catch (ex: any) {
      setErrorMsg(ex?.response?.data || 'Lỗi khi lưu câu hỏi thủ công.');
    } finally {
      setSaving(false);
    }
  };

  const diffBadge = (d: string) =>
    d === 'Easy' ? 'badge-green' : d === 'Medium' ? 'badge-yellow' : 'badge-red';

  const basketTotalScore = basket.reduce((s, b) => s + (Number(b.maxScore) || 0), 0);
  const manualTotalScore = questions.reduce((s, q) => s + (Number(q.maxScore) || 0), 0);

  return (
    <div>
      <h2 className="page-title">📝 Tạo đề thi mới</h2>
      {msg && <div className="alert alert-info">{msg}</div>}
      {errorMsg && <div className="alert" style={{ background: '#fee2e2', color: '#991b1b', border: '1px solid #fecaca', marginBottom: '1rem', padding: '0.75rem 1rem', borderRadius: 8 }}>{errorMsg}</div>}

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
          {/* Chọn chế độ soạn đề */}
          <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '1rem', flexWrap: 'wrap' }}>
            <button className={`btn ${activeTab === 'bank' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setActiveTab('bank')}>
              🏦 Chọn & Gợi ý từ Ngân hàng ({basket.length})
            </button>
            <button className={`btn ${activeTab === 'matrix' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setActiveTab('matrix')}>
              🎲 Sinh nhiều Mã đề theo Ma trận
            </button>
            <button className={`btn ${activeTab === 'manual' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setActiveTab('manual')}>
              ✍️ Thêm câu hỏi thủ công ({questions.length})
            </button>
          </div>

          {activeTab === 'bank' && (
            <div style={{ display: 'grid', gridTemplateColumns: '1.35fr 1fr', gap: '1rem', alignItems: 'start' }}>
              <div className="card">
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.75rem', flexWrap: 'wrap', gap: '0.5rem' }}>
                  <h3 style={{ fontSize: '0.95rem', margin: 0 }}>Danh sách Ngân hàng câu hỏi</h3>
                  <div style={{ display: 'flex', gap: '0.35rem', alignItems: 'center', fontSize: '0.78rem' }}>
                    <span>E:</span><input type="number" className="form-input" style={{ width: 52, padding: '0.2rem 0.35rem' }} value={suggestCounts.easyCount}
                      onChange={e => setSuggestCounts({ ...suggestCounts, easyCount: Number(e.target.value) })} />
                    <span>M:</span><input type="number" className="form-input" style={{ width: 52, padding: '0.2rem 0.35rem' }} value={suggestCounts.mediumCount}
                      onChange={e => setSuggestCounts({ ...suggestCounts, mediumCount: Number(e.target.value) })} />
                    <span>H:</span><input type="number" className="form-input" style={{ width: 52, padding: '0.2rem 0.35rem' }} value={suggestCounts.hardCount}
                      onChange={e => setSuggestCounts({ ...suggestCounts, hardCount: Number(e.target.value) })} />
                    <button type="button" className="btn btn-primary btn-sm" onClick={suggestQuestions}>✨ Gợi ý đề</button>
                  </div>
                </div>

                <div style={{ display: 'flex', gap: '0.45rem', marginBottom: '0.65rem', flexWrap: 'wrap', alignItems: 'center' }}>
                  <select className="form-select" style={{ width: 175 }} value={poolSubjectId}
                    onChange={e => setPoolSubjectId(e.target.value)} title="Nguồn môn học từ Ngân hàng">
                    <option value="">-- Tất cả môn học --</option>
                    {subjects.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}
                  </select>
                  <input className="form-input" style={{ flex: 1, minWidth: 140 }} placeholder="🔍 Tìm bài..."
                    value={bankSearch} onChange={e => setBankSearch(e.target.value)} />
                  <input className="form-input" style={{ width: 110 }} placeholder="Tag..."
                    value={bankTag} onChange={e => setBankTag(e.target.value)} />
                  <select className="form-select" style={{ width: 110 }} value={bankDiff} onChange={e => setBankDiff(e.target.value)}>
                    <option value="">Mọi độ khó</option>
                    <option value="Easy">Easy</option>
                    <option value="Medium">Medium</option>
                    <option value="Hard">Hard</option>
                  </select>
                </div>

                <label style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontSize: '0.8rem', color: '#475569', marginBottom: '0.65rem' }}>
                  <input type="checkbox" checked={excludeRecent} onChange={e => setExcludeRecent(e.target.checked)} />
                  Ưu tiên / loại trừ câu đã dùng ở đề thi trước của lớp này
                </label>

                <div style={{ maxHeight: 420, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: '0.45rem' }}>
                  {bankList.map(item => {
                    const selected = basket.some(b => b.id === item.id);
                    return (
                      <div key={item.id} style={{ border: '1px solid #e2e8f0', borderRadius: 8, padding: '0.55rem 0.7rem', display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem', background: selected ? '#f0f9ff' : '#fff' }}>
                        <div>
                          <div style={{ fontWeight: 600, fontSize: '0.86rem' }}>{item.title}</div>
                          <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap', fontSize: '0.73rem', color: '#64748b', marginTop: '0.2rem' }}>
                            <span className={`badge ${diffBadge(item.difficulty)}`}>{item.difficulty}</span>
                            <span>{item.maxScore}đ</span>
                            <span>Test: {item.publicTestCount}/{item.hiddenTestCount}</span>
                            {item.usageCount > 0 && <span>Đã dùng {item.usageCount} lần</span>}
                            {item.hiddenTestCount === 0 && <span style={{ color: '#b45309' }}>⚠ Thiếu test ẩn</span>}
                            {item.tags && <span>[{item.tags}]</span>}
                          </div>
                        </div>
                        <button type="button" className={`btn btn-sm ${selected ? 'btn-secondary' : 'btn-primary'}`}
                          disabled={selected}
                          onClick={() => setBasket(prev => [...prev, item])}>
                          {selected ? 'Đã chọn' : '+ Chọn'}
                        </button>
                      </div>
                    );
                  })}
                </div>
              </div>

              <div className="card">
                <h3 style={{ fontSize: '0.95rem', marginBottom: '0.5rem' }}>🧺 Giỏ câu hỏi đề thi ({basket.length} câu · {basketTotalScore} điểm)</h3>
                {bankWarnings.length > 0 && (
                  <div style={{ background: '#fef3c7', color: '#92400e', padding: '0.45rem 0.65rem', borderRadius: 6, fontSize: '0.78rem', marginBottom: '0.6rem' }}>
                    {bankWarnings.map((w, i) => <div key={i}>⚠️ {w}</div>)}
                  </div>
                )}
                {basket.some(b => b.hiddenTestCount === 0) && (
                  <div style={{ background: '#fef3c7', color: '#92400e', padding: '0.4rem 0.6rem', borderRadius: 6, fontSize: '0.78rem', marginBottom: '0.6rem' }}>
                    ⚠️ Có câu hỏi trong giỏ chưa có test case ẩn (Hidden).
                  </div>
                )}
                {basket.length === 0 ? (
                  <p style={{ color: '#64748b', fontSize: '0.84rem' }}>Chưa chọn câu nào. Bấm "+ Chọn" hoặc "✨ Gợi ý đề".</p>
                ) : (
                  <div style={{ display: 'flex', flexDirection: 'column', gap: '0.45rem', marginBottom: '0.8rem' }}>
                    {basket.map((b, i) => (
                      <div key={b.id} style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', border: '1px solid #e2e8f0', borderRadius: 8, padding: '0.45rem 0.6rem', fontSize: '0.83rem' }}>
                        <span><strong>#{i + 1}</strong> {b.title} <span style={{ color: '#64748b' }}>({b.difficulty} · {b.maxScore}đ)</span></span>
                        <button type="button" className="btn btn-danger btn-sm"
                          onClick={() => setBasket(prev => prev.filter(x => x.id !== b.id))}>✕</button>
                      </div>
                    ))}
                  </div>
                )}
                <button type="button" className="btn btn-success" disabled={saving || basket.length === 0} onClick={attachBasketToExam}>
                  {saving ? <span className="spinner" /> : '💾 Gắn vào đề thi (Mã đề 101)'}
                </button>
              </div>
            </div>
          )}

          {activeTab === 'matrix' && (
            <div className="card" style={{ borderColor: '#3b82f6' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem', marginBottom: '0.75rem' }}>
                <h3 style={{ fontSize: '1rem', margin: 0 }}>🎲 Sinh nhanh nhiều Mã đề từ Ngân hàng câu hỏi</h3>
                <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', fontSize: '0.82rem' }}>
                  <span style={{ color: '#475569' }}>Nguồn môn học:</span>
                  <select className="form-select" style={{ width: 220 }} value={poolSubjectId}
                    onChange={e => setPoolSubjectId(e.target.value)}>
                    <option value="">-- Tất cả môn học --</option>
                    {subjects.map(s => <option key={s.id} value={s.id}>{s.code} - {s.name}</option>)}
                  </select>
                </div>
              </div>

              {poolSummary && (
                <div style={{
                  padding: '0.6rem 0.85rem',
                  borderRadius: 8,
                  marginBottom: '0.8rem',
                  fontSize: '0.82rem',
                  background: (poolSummary.availableEasy >= matrix.easyCount && poolSummary.availableMedium >= matrix.mediumCount && poolSummary.availableHard >= matrix.hardCount) ? '#ecfdf5' : '#fef2f2',
                  border: `1px solid ${(poolSummary.availableEasy >= matrix.easyCount && poolSummary.availableMedium >= matrix.mediumCount && poolSummary.availableHard >= matrix.hardCount) ? '#a7f3d0' : '#fecaca'}`,
                  color: (poolSummary.availableEasy >= matrix.easyCount && poolSummary.availableMedium >= matrix.mediumCount && poolSummary.availableHard >= matrix.hardCount) ? '#065f46' : '#991b1b',
                  display: 'flex',
                  justifyContent: 'space-between',
                  alignItems: 'center',
                  flexWrap: 'wrap',
                  gap: '0.5rem'
                }}>
                  <div>
                    <strong>Kho câu hỏi khả dụng:</strong>{' '}
                    {poolSummary.availableEasy} Easy · {poolSummary.availableMedium} Medium · {poolSummary.availableHard} Hard
                    {' '}({poolSummary.availableCount} câu)
                    {poolSummary.excludedByClassCount > 0 && (
                      <span> · đã loại trừ <strong>{poolSummary.excludedByClassCount}</strong> câu từng dùng ở đề khác của lớp này</span>
                    )}
                    {poolSummary.totalCount === 0 && poolSummary.unfilteredTotalCount > 0 && poolSubjectId && (
                      <span> · Môn này chưa có câu nào (toàn Ngân hàng có {poolSummary.unfilteredTotalCount} câu)</span>
                    )}
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem' }}>
                    {poolSubjectId && poolSummary.totalCount === 0 && poolSummary.unfilteredTotalCount > 0 && (
                      <button type="button" className="btn btn-secondary btn-sm" onClick={() => setPoolSubjectId('')}>
                        Chuyển sang Tất cả môn học
                      </button>
                    )}
                    {excludeRecent && poolSummary.excludedByClassCount > 0 && (
                      <button type="button" className="btn btn-secondary btn-sm" onClick={() => setExcludeRecent(false)}>
                        Cho phép dùng lại câu cũ
                      </button>
                    )}
                  </div>
                </div>
              )}

              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(5, 1fr)', gap: '0.75rem', marginBottom: '0.75rem' }}>
                <div>
                  <label className="form-label">Số mã đề</label>
                  <input type="number" min={1} max={20} className="form-input" value={matrix.variantCount}
                    onChange={e => setMatrix({ ...matrix, variantCount: Number(e.target.value) })} />
                </div>
                <div>
                  <label className="form-label">Số câu Easy</label>
                  <input type="number" min={0} className="form-input" value={matrix.easyCount}
                    onChange={e => setMatrix({ ...matrix, easyCount: Number(e.target.value) })} />
                </div>
                <div>
                  <label className="form-label">Số câu Medium</label>
                  <input type="number" min={0} className="form-input" value={matrix.mediumCount}
                    onChange={e => setMatrix({ ...matrix, mediumCount: Number(e.target.value) })} />
                </div>
                <div>
                  <label className="form-label">Số câu Hard</label>
                  <input type="number" min={0} className="form-input" value={matrix.hardCount}
                    onChange={e => setMatrix({ ...matrix, hardCount: Number(e.target.value) })} />
                </div>
                <div>
                  <label className="form-label">Lọc Tags (tùy chọn)</label>
                  <input className="form-input" placeholder="Array,SQL..." value={matrix.tags}
                    onChange={e => setMatrix({ ...matrix, tags: e.target.value })} />
                </div>
              </div>
              <label style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontSize: '0.82rem', marginBottom: '0.75rem' }}>
                <input type="checkbox" checked={excludeRecent} onChange={e => setExcludeRecent(e.target.checked)} />
                Loại trừ các câu đã ra ở đề thi trước của cùng lớp học
              </label>
              <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                <button type="button" className="btn btn-secondary btn-sm" onClick={() => runGenerate(true)} disabled={saving}>
                  👁 Xem trước mã đề
                </button>
                <button type="button" className="btn btn-primary btn-sm" onClick={() => runGenerate(false)} disabled={saving}>
                  ⚡ Chốt & Sinh mã đề
                </button>
              </div>

              {matrixWarnings.length > 0 && (
                <div style={{ background: '#fef3c7', color: '#92400e', padding: '0.55rem 0.75rem', borderRadius: 6, fontSize: '0.8rem', marginTop: '0.75rem' }}>
                  {matrixWarnings.map((w, i) => <div key={i}>⚠️ {w}</div>)}
                </div>
              )}

              {previewVariants.length > 0 && (
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: '0.75rem', marginTop: '0.9rem' }}>
                  {previewVariants.map(v => (
                    <div key={v.variantCode} style={{ border: '1px solid #cbd5e1', borderRadius: 8, padding: '0.65rem', background: '#f8fafc' }}>
                      <strong style={{ fontSize: '0.9rem' }}>Mã đề {v.variantCode}</strong>
                      <ul style={{ margin: '0.45rem 0 0', paddingLeft: '1.1rem', fontSize: '0.82rem' }}>
                        {v.questions.map(q => (
                          <li key={q.id} style={{ marginBottom: '0.25rem' }}>
                            {q.title} <span className={`badge ${diffBadge(q.difficulty)}`}>{q.difficulty}</span>
                            {q.hiddenTestCount === 0 && <span style={{ color: '#b45309' }}> (thiếu test ẩn)</span>}
                          </li>
                        ))}
                      </ul>
                    </div>
                  ))}
                </div>
              )}
            </div>
          )}

          {activeTab === 'manual' && (
            <div>
              {questions.length > 0 && (
                <div style={{ marginBottom: '0.75rem', fontSize: '0.84rem', color: '#475569' }}>
                  Tổng điểm hiện tại: <strong>{manualTotalScore}</strong>
                </div>
              )}
              {questions.map((q, i) => (
                <div key={i} className="card" style={{ marginBottom: '1rem' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.75rem', alignItems: 'center' }}>
                    <strong>Câu {i + 1}</strong>
                    <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center' }}>
                      <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.8rem' }}>
                        <input type="checkbox" checked={q.saveToBank} onChange={e => updateQ(i, 'saveToBank', e.target.checked)} />
                        Lưu vào Ngân hàng
                      </label>
                      <button className="btn btn-danger btn-sm"
                        onClick={() => setQuestions(prev => prev.filter((_, idx) => idx !== i))}>Xóa</button>
                    </div>
                  </div>
                  <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr 1fr', gap: '0.75rem', marginBottom: '0.75rem' }}>
                    <div className="form-group" style={{ margin: 0 }}>
                      <label className="form-label">Tiêu đề câu</label>
                      <input className="form-input" value={q.title}
                        onChange={e => updateQ(i, 'title', e.target.value)} placeholder="VD: Tính tổng hai số" />
                    </div>
                    <div className="form-group" style={{ margin: 0 }}>
                      <label className="form-label">Loại</label>
                      <select className="form-select" value={q.type} onChange={e => updateQ(i, 'type', e.target.value as ManualQuestion['type'])}>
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
                          {['A', 'B', 'C', 'D'].map(l => <option key={l}>{l}</option>)}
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
                      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: '0.6rem', marginBottom: '0.6rem' }}>
                        <input className="form-input" placeholder="Ngôn ngữ (cpp,python,sql)" value={q.allowedLanguages}
                          onChange={e => updateQ(i, 'allowedLanguages', e.target.value)} />
                        <input className="form-input" placeholder="Tags (Array,SQL...)" value={q.tags}
                          onChange={e => updateQ(i, 'tags', e.target.value)} />
                        <select className="form-select" value={q.compareMode} onChange={e => updateQ(i, 'compareMode', e.target.value)}>
                          <option value="IgnoreTrailingWhitespace">Chuẩn (Bỏ khoảng trắng)</option>
                          <option value="FloatTolerance">Số thực (Sai số 1e-6)</option>
                          <option value="CustomChecker">Custom Checker (Python)</option>
                        </select>
                      </div>
                      <label className="form-label">Test cases</label>
                      {q.testCases.map((tc, ti) => (
                        <div key={ti} style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 75px 80px auto', gap: '0.45rem', marginBottom: '0.5rem', alignItems: 'center' }}>
                          <input className="form-input" placeholder="Input" value={tc.input}
                            onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, input: e.target.value }; updateQ(i, 'testCases', tcs); }} />
                          <input className="form-input" placeholder="Expected Output" value={tc.expectedOutput}
                            onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, expectedOutput: e.target.value }; updateQ(i, 'testCases', tcs); }} />
                          <input type="number" step="0.5" className="form-input" title="Weight" value={tc.weight}
                            onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, weight: Number(e.target.value) }; updateQ(i, 'testCases', tcs); }} />
                          <input type="number" className="form-input" title="Time Limit (ms)" value={tc.timeLimitMs}
                            onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, timeLimitMs: Number(e.target.value) }; updateQ(i, 'testCases', tcs); }} />
                          <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.8rem' }}>
                            <input type="checkbox" checked={tc.isHidden} onChange={e => { const tcs = [...q.testCases]; tcs[ti] = { ...tc, isHidden: e.target.checked }; updateQ(i, 'testCases', tcs); }} />
                            Ẩn
                          </label>
                        </div>
                      ))}
                      <button type="button" className="btn btn-secondary btn-sm"
                        onClick={() => updateQ(i, 'testCases', [...q.testCases, { input: '', expectedOutput: '', isHidden: true, timeLimitMs: 2000, memoryLimitMb: 256, weight: 1 }])}>
                        + Thêm test case
                      </button>
                    </div>
                  )}
                </div>
              ))}
              <div style={{ display: 'flex', gap: '0.75rem', marginTop: '1rem' }}>
                <button type="button" className="btn btn-secondary" onClick={addQuestion}>+ Thêm câu hỏi</button>
                {questions.length > 0 && (
                  <button type="button" className="btn btn-success" onClick={saveQuestions} disabled={saving}>
                    {saving ? <span className="spinner" /> : '💾 Lưu đề thi'}
                  </button>
                )}
              </div>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
