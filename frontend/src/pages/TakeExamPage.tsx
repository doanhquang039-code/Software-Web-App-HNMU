import { useEffect, useRef, useState } from 'react';
import { useParams } from 'react-router-dom';
import Editor from '@monaco-editor/react';
import * as signalR from '@microsoft/signalr';
import api from '../utils/api';
import { getToken, getUser } from '../utils/auth';
import SubmissionDetailsBox from '../components/SubmissionDetailsBox';

const LANGS = ['cpp', 'python', 'sql', 'java', 'javascript'];

function calcElapsedSeconds(startedAt: number) {
  return Math.max(1, Math.round((Date.now() - startedAt) / 1000));
}
const LANG_LABELS: Record<string, string> = {
  cpp: 'C++ (g++ 17)',
  python: 'Python 3.12',
  sql: 'SQL (SQLite)',
  java: 'Java 21',
  javascript: 'JavaScript (Node 20)'
};

interface TestCase { id: number; input: string; expectedOutput: string; }
interface Question {
  id: number; title: string; content: string; type: string;
  maxScore: number; allowedLanguages?: string; optionsJson?: string; sampleTestCases: TestCase[];
}
interface SubmissionResult {
  status: string; score: number | null; queuePosition?: number;
  executionTimeMs?: number; memoryUsedKb?: number; aiFeedbackJson?: string;
}

export default function TakeExamPage() {
  const { id } = useParams();
  const [questions, setQuestions] = useState<Question[]>([]);
  const [current, setCurrent] = useState(0);
  const [code, setCode] = useState('');
  const [lang, setLang] = useState('cpp');
  const [essayAnswer, setEssayAnswer] = useState('');
  const [mcqAnswer, setMcqAnswer] = useState('');
  const [results, setResults] = useState<Record<number, SubmissionResult>>({});
  const [submitting, setSubmitting] = useState(false);
  const [examTitle, setExamTitle] = useState('');
  const [isPractice, setIsPractice] = useState(false);
  const [variantCode, setVariantCode] = useState<string | null>(null);
  const [secondsLeft, setSecondsLeft] = useState<number | null>(null);
  const [tabSwitches, setTabSwitches] = useState(0);
  const [isLocked, setIsLocked] = useState(false);
  const lastLogRef = useRef<number>(0);
  const telemetryRef = useRef({
    totalKeystrokes: 0,
    backspaceCount: 0,
    burstInserts: 0,
    startedAt: 0
  });
  const prevCodeLenRef = useRef<number>(0);

  useEffect(() => {
    telemetryRef.current.startedAt = Date.now();
  }, []);
  const user = getUser();
  const hubRef = useRef<signalR.HubConnection | null>(null);

  useEffect(() => {
    api.get(`/api/exams/${id}/take`).then(r => {
      setExamTitle(r.data.title);
      setIsPractice(!!r.data.isPractice);
      setVariantCode(r.data.variantCode || null);
      setQuestions(r.data.questions);
      if (r.data.durationMinutes > 0) setSecondsLeft(r.data.durationMinutes * 60);
    });
    // Setup SignalR
    const hub = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/grading', {
        accessTokenFactory: () => getToken() || ''
      })
      .withAutomaticReconnect()
      .build();
    hub.on('SubmissionUpdated', (data) => {
      setResults(prev => ({ ...prev, [data.id]: data }));
    });
    hub.start().catch(console.error);
    hubRef.current = hub;
    return () => { hub.stop(); };
  }, [id]);

  // Đồng hồ đếm ngược
  const isTimerRunning = secondsLeft !== null && secondsLeft > 0;
  useEffect(() => {
    if (!isTimerRunning) return;
    const timer = setInterval(() => {
      setSecondsLeft(s => (s && s > 0 ? s - 1 : 0));
    }, 1000);
    return () => clearInterval(timer);
  }, [isTimerRunning]);

  // Chống gian lận khi thi chính thức: bắt chuyển tab, Alt+Tab, thoát Fullscreen, chặn Paste
  useEffect(() => {
    if (isPractice || !id) return;

    const recordEvent = async (eventType: string, details?: string) => {
      const now = Date.now();
      if (now - lastLogRef.current < 1200) return; // chống đếm trùng blur + visibilitychange
      lastLogRef.current = now;
      try {
        const { data } = await api.post(`/api/exams/${id}/proctor-event`, { eventType, details });
        setTabSwitches(data.totalViolations);
        if (data.isLocked) setIsLocked(true);
      } catch {
        setTabSwitches(c => c + 1);
      }
    };

    const onVis = () => { if (document.hidden) recordEvent('TabSwitch', 'Chuyển tab trình duyệt'); };
    const onBlur = () => { recordEvent('WindowBlur', 'Mất tiêu điểm cửa sổ (Alt+Tab)'); };
    const onFs = () => { if (!document.fullscreenElement) recordEvent('ExitFullscreen', 'Thoát toàn màn hình'); };
    const onPaste = (e: ClipboardEvent) => {
      e.preventDefault();
      recordEvent('PasteAttempt', 'Cố gắng dán nội dung trong lúc thi');
    };
    const onDrop = (e: DragEvent) => {
      e.preventDefault();
      recordEvent('DropAttempt', 'Cố gắng kéo thả văn bản vào bài thi');
    };

    document.addEventListener('visibilitychange', onVis);
    window.addEventListener('blur', onBlur);
    document.addEventListener('fullscreenchange', onFs);
    document.addEventListener('paste', onPaste);
    document.addEventListener('drop', onDrop);
    return () => {
      document.removeEventListener('visibilitychange', onVis);
      window.removeEventListener('blur', onBlur);
      document.removeEventListener('fullscreenchange', onFs);
      document.removeEventListener('paste', onPaste);
      document.removeEventListener('drop', onDrop);
    };
  }, [isPractice, id]);

  const submit = async (q: Question) => {
    if (secondsLeft === 0) return alert('Đã hết thời gian làm bài!');
    setSubmitting(true);
    try {
      const payload: any = { questionId: q.id, studentId: Number(user?.id) };
      if (q.type === 'Code') {
        payload.language = activeLang;
        payload.sourceCode = code;
        payload.telemetry = {
          totalKeystrokes: telemetryRef.current.totalKeystrokes,
          backspaceCount: telemetryRef.current.backspaceCount,
          burstInserts: telemetryRef.current.burstInserts,
          elapsedSeconds: calcElapsedSeconds(telemetryRef.current.startedAt)
        };
      }
      else if (q.type === 'Essay') { payload.essayAnswer = essayAnswer; }
      else { payload.essayAnswer = mcqAnswer; }

      const { data } = await api.post('/api/submissions', payload);
      await hubRef.current?.invoke('JoinSubmissionGroup', data.id);
      setResults(prev => ({ ...prev, [data.id]: { status: 'Pending', score: null, queuePosition: data.queuePosition } }));
    } catch (ex: any) {
      alert(ex.response?.data || 'Nộp bài thất bại.');
    } finally { setSubmitting(false); }
  };

  const q = questions[current];
  const allowedLangs = q?.allowedLanguages
    ? q.allowedLanguages.split(',').map(s => s.trim().toLowerCase()).filter(s => LANGS.includes(s))
    : [];
  const availableLangs = allowedLangs.length > 0 ? allowedLangs : LANGS;
  const activeLang = availableLangs.includes(lang) ? lang : availableLangs[0];
  const statusBadge = (s: string) => {
    const map: Record<string, string> = {
      Pending: 'badge-gray', Grading: 'badge-blue', Accepted: 'badge-green',
      WrongAnswer: 'badge-red', TimeLimitExceeded: 'badge-yellow',
      MemoryLimitExceeded: 'badge-yellow', RuntimeError: 'badge-red',
      CompileError: 'badge-red', AiGradedPendingReview: 'badge-yellow', Completed: 'badge-green'
    };
    return map[s] || 'badge-gray';
  };

  const fmtTime = (sec: number) => `${String(Math.floor(sec / 60)).padStart(2, '0')}:${String(sec % 60).padStart(2, '0')}`;

  return (
    <div>
      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: '0.75rem', marginBottom: '1rem' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem' }}>
          <h2 className="page-title" style={{ marginBottom: 0 }}>📝 {examTitle}</h2>
          {variantCode && <span className="badge badge-yellow">Mã đề: {variantCode}</span>}
        </div>
        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
          {!isPractice && (
            <button className="btn btn-secondary btn-sm" onClick={() => document.documentElement.requestFullscreen?.()}>
              🖥️ Toàn màn hình
            </button>
          )}
          {secondsLeft !== null && (
            <div className={`badge ${secondsLeft < 300 ? 'badge-red' : 'badge-blue'}`} style={{ fontSize: '0.95rem', padding: '0.4rem 0.9rem' }}>
              ⏱ Còn lại: {fmtTime(secondsLeft)}
            </div>
          )}
        </div>
      </div>
      {isLocked && (
        <div className="alert alert-error">
          🚫 Bài thi của bạn đã bị tạm khóa do vi phạm quy chế quá 5 lần!
        </div>
      )}
      {!isLocked && tabSwitches > 0 && (
        <div className="alert alert-error">
          ⚠️ Cảnh báo: Hệ thống đã ghi nhận <strong>{tabSwitches}/5</strong> lần vi phạm (rời tab / Alt+Tab / dán code). Đạt 5 lần bài thi sẽ bị khóa!
        </div>
      )}
      <div style={{ display: 'flex', gap: '1rem' }}>
        {/* Danh sách câu */}
        <div style={{ width: 220, flexShrink: 0 }}>
          {questions.map((qq, i) => (
            <button key={qq.id} onClick={() => setCurrent(i)}
              className="btn btn-secondary"
              style={{ display: 'block', width: '100%', marginBottom: 8, textAlign: 'left',
                borderColor: i === current ? '#3b82f6' : 'transparent', border: '1px solid' }}>
              Câu {i + 1} · {qq.maxScore}đ
            </button>
          ))}
        </div>

        {/* Nội dung câu hỏi */}
        {q && (
          <div style={{ flex: 1 }}>
            <div className="card" style={{ marginBottom: '1rem' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.5rem' }}>
                <strong>Câu {current + 1}: {q.title}</strong>
                <span className="badge badge-blue">{q.type} · {q.maxScore}đ</span>
              </div>
              <p style={{ color: '#94a3b8', fontSize: '0.9rem', whiteSpace: 'pre-wrap' }}>{q.content}</p>
            </div>

            {/* Code editor */}
            {q.type === 'Code' && (
              <div className="card">
                <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '0.75rem', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
                  <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                    <label className="form-label" style={{ margin: 0 }}>Ngôn ngữ:</label>
                    <select className="form-select" style={{ width: 'auto' }} value={activeLang} onChange={e => setLang(e.target.value)}>
                      {availableLangs.map(l => <option key={l} value={l}>{LANG_LABELS[l] || l}</option>)}
                    </select>
                  </div>
                  {isPractice && (
                    <label className="btn btn-secondary btn-sm" style={{ cursor: 'pointer' }}>
                      📁 Tải file code lên (tối đa 1GB)
                      <input type="file" accept=".cpp,.cc,.py,.sql,.java,.js,.txt" style={{ display: 'none' }}
                        onChange={async e => {
                          const file = e.target.files?.[0];
                          if (!file) return;
                          if (file.size > 1024 * 1024 * 1024) return alert('File vượt quá 1GB!');
                          const ext = file.name.split('.').pop()?.toLowerCase();
                          const detected = ext === 'py' ? 'python'
                            : ext === 'sql' ? 'sql'
                            : ext === 'java' ? 'java'
                            : ext === 'js' ? 'javascript'
                            : ext === 'cpp' || ext === 'cc' ? 'cpp'
                            : activeLang;
                          setLang(detected);
                          if (file.size <= 2 * 1024 * 1024) setCode(await file.text());
                          else {
                            const fd = new FormData();
                            fd.append('QuestionId', String(q.id));
                            fd.append('Language', detected);
                            fd.append('File', file);
                            const { data } = await api.post('/api/submissions/upload', fd);
                            await hubRef.current?.invoke('JoinSubmissionGroup', data.id);
                            setResults(prev => ({ ...prev, [data.id]: { status: 'Pending', score: null } }));
                          }
                          e.target.value = '';
                        }} />
                    </label>
                  )}
                </div>
                <Editor height="350px" theme="vs-dark" language={activeLang}
                  value={code}
                  onChange={v => {
                    const next = v || '';
                    const diff = next.length - prevCodeLenRef.current;
                    if (diff > 35) {
                      telemetryRef.current.burstInserts += 1;
                    } else if (diff > 0) {
                      telemetryRef.current.totalKeystrokes += diff;
                    } else if (diff < 0) {
                      telemetryRef.current.backspaceCount += 1;
                    }
                    prevCodeLenRef.current = next.length;
                    setCode(next);
                  }}
                  options={{ fontSize: 14, minimap: { enabled: false } }} />
                {q.sampleTestCases.length > 0 && (
                  <div style={{ marginTop: '1rem' }}>
                    <div style={{ fontSize: '0.8rem', color: '#64748b', marginBottom: '0.5rem' }}>📌 Test case mẫu (công khai)</div>
                    {q.sampleTestCases.map(tc => (
                      <div key={tc.id} style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem', marginBottom: '0.5rem' }}>
                        <div>
                          <div style={{ fontSize: '0.75rem', color: '#64748b' }}>Input</div>
                          <pre className="form-input" style={{ fontSize: '0.8rem' }}>{tc.input}</pre>
                        </div>
                        <div>
                          <div style={{ fontSize: '0.75rem', color: '#64748b' }}>Output</div>
                          <pre className="form-input" style={{ fontSize: '0.8rem' }}>{tc.expectedOutput}</pre>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            )}

            {/* Essay */}
            {q.type === 'Essay' && (
              <div className="card">
                <textarea className="form-input" rows={10} style={{ resize: 'vertical' }}
                  placeholder="Nhập câu trả lời tự luận của bạn..."
                  value={essayAnswer} onChange={e => setEssayAnswer(e.target.value)} />
              </div>
            )}

            {/* MCQ */}
            {q.type === 'MultipleChoice' && (
              <div className="card">
                {(JSON.parse(q.optionsJson || '[]') as string[]).map((opt, i) => {
                  const letter = ['A','B','C','D'][i];
                  return (
                    <label key={letter} style={{ display: 'flex', gap: '0.75rem', padding: '0.75rem',
                      borderRadius: 8, border: `1px solid ${mcqAnswer === letter ? '#3b82f6' : '#334155'}`,
                      marginBottom: '0.5rem', cursor: 'pointer', background: mcqAnswer === letter ? '#1e3a5f' : 'transparent' }}>
                      <input type="radio" name={`q${q.id}`} value={letter}
                        checked={mcqAnswer === letter} onChange={() => setMcqAnswer(letter)} />
                      <span style={{ fontWeight: 600, color: '#60a5fa' }}>{letter}.</span>
                      <span>{opt}</span>
                    </label>
                  );
                })}
              </div>
            )}

            <div style={{ marginTop: '1rem' }}>
              <div style={{ display: 'flex', gap: '1rem', alignItems: 'center', flexWrap: 'wrap' }}>
                <button className="btn btn-success" disabled={submitting || secondsLeft === 0 || isLocked} onClick={() => submit(q)}>
                  {submitting ? <><span className="spinner" /> Đang nộp...</> : '📤 Nộp bài'}
                </button>
                {Object.entries(results).slice(-1).map(([sid, res]) => (
                  <div key={sid}>
                    <span className={`badge ${statusBadge(res.status)}`}>{res.status}</span>
                    {res.status === 'Pending' && res.queuePosition && (
                      <span style={{ marginLeft: 8, fontSize: '0.82rem', color: '#64748b' }}>
                        (Vị trí hàng đợi: #{res.queuePosition})
                      </span>
                    )}
                    {res.score !== null && <span style={{ marginLeft: 8, fontWeight: 700 }}>{res.score}đ</span>}
                    {res.executionTimeMs && <span style={{ color: '#64748b', fontSize: '0.8rem', marginLeft: 8 }}>⏱{res.executionTimeMs}ms</span>}
                  </div>
                ))}
              </div>
              {Object.entries(results).slice(-1).map(([sid, res]) =>
                res.status !== 'Pending' && res.status !== 'Grading' ? (
                  <SubmissionDetailsBox key={`det-${sid}`} submissionId={Number(sid)} />
                ) : null
              )}
            </div>
          </div>
        )}
      </div>
    </div>
  );
}

