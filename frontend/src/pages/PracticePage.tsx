import { useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import Editor from '@monaco-editor/react';
import * as signalR from '@microsoft/signalr';
import api from '../utils/api';
import { getToken, getUser } from '../utils/auth';
import SubmissionDetailsBox from '../components/SubmissionDetailsBox';

interface PracticeProblem {
  id: number;
  title: string;
  content: string;
  difficulty: string;
  tags?: string;
  maxScore: number;
  subjectCode?: string;
  subjectName?: string;
  sampleTestCases: { id: number; input: string; expectedOutput: string }[];
}

const CATEGORIES = [
  { key: 'ALL', label: 'Tất cả', icon: '📚' },
  { key: 'CS101', label: 'Lập trình cơ bản', icon: '⚡' },
  { key: 'OOP201', label: 'OOP (Hướng đối tượng)', icon: '🧩' },
  { key: 'IT101', label: 'DSA (CTDL & Giải thuật)', icon: '🌲' },
  { key: 'DB101', label: 'SQL (Cơ sở dữ liệu)', icon: '🗄️' },
];

export default function PracticePage() {
  const [searchParams] = useSearchParams();
  const [allProblems, setAllProblems] = useState<PracticeProblem[]>([]);
  const [selectedCategory, setSelectedCategory] = useState('ALL');
  const [selectedTag, setSelectedTag] = useState<string>(searchParams.get('topic') || '');
  const [expandTags, setExpandTags] = useState(false);

  const [selected, setSelected] = useState<PracticeProblem | null>(null);
  const [lang, setLang] = useState('cpp');
  const [code, setCode] = useState('#include <iostream>\nusing namespace std;\nint main() {\n    \n    return 0;\n}');
  const [customInput, setCustomInput] = useState('');
  const [runOut, setRunOut] = useState<{ status: string; output: string; error?: string; elapsedMs: number } | null>(null);
  const [running, setRunning] = useState(false);
  const [result, setResult] = useState<any>(null);
  const [submitting, setSubmitting] = useState(false);
  const hubRef = useRef<signalR.HubConnection | null>(null);
  const initialQidRef = useRef<number>(Number(searchParams.get('questionId')));
  const user = getUser();

  useEffect(() => {
    api.get('/api/bank/practice').then(r => {
      setAllProblems(r.data);
      const qid = initialQidRef.current;
      const found = qid ? r.data.find((x: PracticeProblem) => x.id === qid) : null;
      if (found) setSelected(found);
      else if (r.data.length > 0) setSelected(r.data[0]);
    });

    const hub = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/grading', { accessTokenFactory: () => getToken() || '' })
      .withAutomaticReconnect()
      .build();
    hub.on('SubmissionUpdated', data => setResult(data));
    hub.start().catch(console.error);
    hubRef.current = hub;
    return () => { hub.stop(); };
  }, []);

  // Tính Tag Cloud kèm số lượng bài
  const tagCounts = useMemo(() => {
    const map = new Map<string, number>();
    const source = selectedCategory === 'ALL'
      ? allProblems
      : allProblems.filter(p => p.subjectCode === selectedCategory || (selectedCategory === 'DB101' && p.tags?.toLowerCase().includes('sql')));

    for (const p of source) {
      if (!p.tags) continue;
      for (const t of p.tags.split(',').map(x => x.trim()).filter(Boolean)) {
        map.set(t, (map.get(t) || 0) + 1);
      }
    }
    return Array.from(map.entries())
      .map(([tag, count]) => ({ tag, count }))
      .sort((a, b) => b.count - a.count);
  }, [allProblems, selectedCategory]);

  // Lọc danh sách bài theo Category + Tag
  const problems = useMemo(() => {
    return allProblems.filter(p => {
      if (selectedCategory !== 'ALL') {
        const matchCat =
          p.subjectCode === selectedCategory ||
          (selectedCategory === 'CS101' && p.tags?.toLowerCase().includes('basic')) ||
          (selectedCategory === 'OOP201' && p.tags?.toLowerCase().includes('oop')) ||
          (selectedCategory === 'IT101' && (p.tags?.toLowerCase().includes('dsa') || p.tags?.toLowerCase().includes('array') || p.tags?.toLowerCase().includes('math'))) ||
          (selectedCategory === 'DB101' && p.tags?.toLowerCase().includes('sql'));
        if (!matchCat) return false;
      }
      if (selectedTag) {
        const tags = (p.tags || '').split(',').map(t => t.trim().toLowerCase());
        if (!tags.includes(selectedTag.toLowerCase())) return false;
      }
      return true;
    });
  }, [allProblems, selectedCategory, selectedTag]);

  const STARTER: Record<string, string> = {
    cpp: '#include <iostream>\nusing namespace std;\nint main() {\n    \n    return 0;\n}',
    python: 'def main():\n    pass\n\nif __name__ == "__main__":\n    main()\n',
    java: 'import java.util.*;\n\npublic class Main {\n    public static void main(String[] args) {\n        Scanner sc = new Scanner(System.in);\n        \n    }\n}\n',
    javascript: 'const fs = require("fs");\nconst input = fs.readFileSync(0, "utf8").trim();\n\n',
    sql: 'SELECT * FROM Students;\n'
  };

  const handleLangChange = (nextLang: string) => {
    const prevStarter = STARTER[lang]?.trim();
    setLang(nextLang);
    if (!code.trim() || code.trim() === prevStarter) {
      setCode(STARTER[nextLang] || '');
    }
  };

  const selectProblem = (p: PracticeProblem) => {
    setSelected(p);
    setResult(null);
    setRunOut(null);
    setCustomInput(p.sampleTestCases?.[0]?.input || '');
    if (p.tags?.toLowerCase().includes('sql') || p.subjectCode === 'DB101') {
      handleLangChange('sql');
    } else if (lang === 'sql') {
      handleLangChange('cpp');
    }
  };

  const runCustom = async () => {
    if (!selected) return;
    setRunning(true);
    setRunOut(null);
    try {
      const { data } = await api.post('/api/submissions/run-custom', {
        language: lang,
        sourceCode: code,
        customInput,
        questionId: selected.id
      });
      setRunOut(data);
    } catch (ex: any) {
      alert(ex.response?.data || 'Chạy thử thất bại.');
    } finally { setRunning(false); }
  };

  const submit = async () => {
    if (!selected) return;
    setSubmitting(true);
    try {
      const assignmentId = Number(searchParams.get('assignmentId'));
      const { data } = await api.post('/api/submissions', {
        questionId: selected.id,
        studentId: Number(user?.id),
        language: lang,
        sourceCode: code,
        assignmentId: assignmentId > 0 ? assignmentId : null
      });
      await hubRef.current?.invoke('JoinSubmissionGroup', data.id);
      setResult({ id: data.id, status: 'Pending', score: null, queuePosition: data.queuePosition });
    } catch (ex: any) {
      alert(ex.response?.data || 'Nộp bài thất bại.');
    } finally { setSubmitting(false); }
  };

  const diffBadge = (d: string) =>
    d === 'Easy' ? 'badge-green' : d === 'Medium' ? 'badge-yellow' : 'badge-red';

  const visibleTags = expandTags ? tagCounts : tagCounts.slice(0, 12);

  return (
    <div>
      <h2 className="page-title">💻 Khu Ôn Luyện Lập Trình &amp; SQL</h2>

      {/* Category Pills + Tag Cloud giống LeetCode */}
      <div className="card" style={{ marginBottom: '1.25rem', padding: '1rem 1.25rem' }}>
        <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.5rem', marginBottom: '0.85rem' }}>
          {CATEGORIES.map(c => (
            <button
              key={c.key}
              onClick={() => { setSelectedCategory(c.key); setSelectedTag(''); }}
              className={`btn btn-sm ${selectedCategory === c.key ? 'btn-primary' : 'btn-secondary'}`}
              style={{ borderRadius: 999 }}
            >
              <span>{c.icon}</span> {c.label}
            </button>
          ))}
        </div>

        <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.45rem', alignItems: 'center' }}>
          {visibleTags.map(t => {
            const active = selectedTag.toLowerCase() === t.tag.toLowerCase();
            return (
              <button
                key={t.tag}
                onClick={() => setSelectedTag(active ? '' : t.tag)}
                style={{
                  border: active ? '1px solid #2563eb' : '1px solid #e2e8f0',
                  background: active ? '#eff6ff' : '#f8fafc',
                  color: active ? '#2563eb' : '#475569',
                  padding: '0.28rem 0.7rem',
                  borderRadius: 999,
                  fontSize: '0.78rem',
                  fontWeight: 600,
                  display: 'inline-flex',
                  alignItems: 'center',
                  gap: '0.4rem'
                }}
              >
                <span>{t.tag}</span>
                <span style={{ background: active ? '#dbeafe' : '#e2e8f0', padding: '0 6px', borderRadius: 999, fontSize: '0.72rem' }}>
                  {t.count}
                </span>
              </button>
            );
          })}
          {tagCounts.length > 12 && (
            <button
              onClick={() => setExpandTags(!expandTags)}
              style={{ background: 'none', border: 'none', color: '#2563eb', fontSize: '0.78rem', fontWeight: 600, marginLeft: '0.25rem' }}
            >
              {expandTags ? 'Thu gọn ▲' : `Mở rộng (${tagCounts.length}) ▼`}
            </button>
          )}
        </div>
      </div>

      {problems.length === 0 ? (
        <div className="card" style={{ color: '#64748b', textAlign: 'center' }}>
          Chưa có bài tập nào thuộc bộ lọc này.
        </div>
      ) : (
        <div style={{ display: 'flex', gap: '1rem', alignItems: 'flex-start' }}>
          <div style={{ width: 270, flexShrink: 0 }}>
            {problems.map(p => (
              <button key={p.id} onClick={() => selectProblem(p)}
                className="btn btn-secondary"
                style={{
                  display: 'block', width: '100%', marginBottom: 8, textAlign: 'left',
                  border: selected?.id === p.id ? '1.5px solid #2563eb' : '1px solid #e2e8f0',
                  background: selected?.id === p.id ? '#eff6ff' : '#ffffff'
                }}>
                <div style={{ fontWeight: 600, marginBottom: 4, color: '#0f172a' }}>{p.title}</div>
                <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                  <span className={`badge ${diffBadge(p.difficulty)}`}>{p.difficulty}</span>
                  {p.subjectName && <span className="badge badge-gray">{p.subjectCode}</span>}
                </div>
              </button>
            ))}
          </div>

          {selected && (
            <div style={{ flex: 1 }}>
              <div className="card" style={{ marginBottom: '1rem' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '0.5rem' }}>
                  <strong>{selected.title}</strong>
                  <span className={`badge ${diffBadge(selected.difficulty)}`}>{selected.difficulty}</span>
                </div>
                <p style={{ color: '#475569', fontSize: '0.9rem', whiteSpace: 'pre-wrap', lineHeight: 1.5 }}>{selected.content}</p>
                {selected.sampleTestCases.length > 0 && (
                  <div style={{ marginTop: '0.75rem' }}>
                    {selected.sampleTestCases.map(tc => (
                      <div key={tc.id} style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem', marginTop: '0.5rem' }}>
                        <pre className="form-input" style={{ fontSize: '0.8rem' }}>{`Input:\n${tc.input}`}</pre>
                        <pre className="form-input" style={{ fontSize: '0.8rem' }}>{`Output:\n${tc.expectedOutput}`}</pre>
                      </div>
                    ))}
                  </div>
                )}
              </div>

              <div className="card">
                <div style={{ display: 'flex', gap: '0.75rem', marginBottom: '0.75rem', alignItems: 'center' }}>
                  <label className="form-label" style={{ margin: 0 }}>Ngôn ngữ:</label>
                  <select className="form-select" style={{ width: 'auto' }} value={lang}
                    onChange={e => handleLangChange(e.target.value)}>
                    <option value="cpp">C++ (g++ 17)</option>
                    <option value="python">Python 3.12</option>
                    <option value="java">Java 21</option>
                    <option value="javascript">JavaScript (Node 20)</option>
                    <option value="sql">SQL (SQLite)</option>
                  </select>
                </div>
                <Editor height="340px" theme={localStorage.getItem('editorTheme') || 'vs-dark'} language={lang}
                  value={code} onChange={v => setCode(v || '')}
                  options={{ fontSize: 14, minimap: { enabled: false } }} />

                <div style={{ marginTop: '0.75rem' }}>
                  <label className="form-label">🧪 Input chạy thử (Custom Input — không tốn lượt nộp)</label>
                  <textarea className="form-input" rows={2} value={customInput}
                    placeholder="Nhập dữ liệu test thử..."
                    onChange={e => setCustomInput(e.target.value)} />
                </div>

                <div style={{ display: 'flex', gap: '0.75rem', marginTop: '0.85rem', alignItems: 'center', flexWrap: 'wrap' }}>
                  <button className="btn btn-secondary" onClick={runCustom} disabled={running}>
                    {running ? <span className="spinner" /> : '▶ Chạy thử'}
                  </button>
                  <button className="btn btn-success" onClick={submit} disabled={submitting}>
                    {submitting ? <span className="spinner" /> : '📤 Nộp bài'}
                  </button>
                  {result && (() => {
                    const fb = (() => { try { return JSON.parse(result.aiFeedbackJson || '{}'); } catch { return null; } })();
                    const errMsg = fb?.Details?.find((d: any) => d.ErrorMessage)?.ErrorMessage;
                    return (
                      <div style={{ width: '100%' }}>
                        <div>
                          <span className={`badge ${result.status === 'Accepted' ? 'badge-green' : result.status === 'Grading' || result.status === 'Pending' ? 'badge-blue' : 'badge-red'}`}>
                            {result.status}
                          </span>
                          {result.status === 'Pending' && result.queuePosition && (
                            <span style={{ marginLeft: 8, fontSize: '0.82rem', color: '#64748b' }}>
                              (Hàng đợi: #{result.queuePosition})
                            </span>
                          )}
                          {fb?.TotalCount > 0 && (
                            <span style={{ marginLeft: 8, fontSize: '0.85rem', color: '#475569' }}>
                              ({fb.PassedCount}/{fb.TotalCount} test)
                            </span>
                          )}
                          {result.score !== null && <span style={{ marginLeft: 8, fontWeight: 700 }}>{result.score}đ</span>}
                          {result.executionTimeMs !== undefined && result.executionTimeMs !== null && (
                            <span style={{ color: '#64748b', fontSize: '0.8rem', marginLeft: 8 }}>⏱ {result.executionTimeMs}ms</span>
                          )}
                        </div>
                        {errMsg && (
                          <pre className="alert alert-error" style={{ marginTop: '0.5rem', whiteSpace: 'pre-wrap', fontSize: '0.8rem' }}>
                            {errMsg}
                          </pre>
                        )}
                        {result.id && result.status !== 'Pending' && result.status !== 'Grading' && (
                          <SubmissionDetailsBox submissionId={result.id} />
                        )}
                      </div>
                    );
                  })()}
                </div>

                {runOut && (
                  <div style={{ marginTop: '0.85rem', padding: '0.75rem', background: '#f8fafc', borderRadius: 10, border: '1px solid #e2e8f0' }}>
                    <div style={{ fontSize: '0.8rem', fontWeight: 700, marginBottom: '0.35rem', display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                      <span>Kết quả chạy thử:</span>
                      <span className={`badge ${runOut.status === 'Success' ? 'badge-green' : 'badge-red'}`}>{runOut.status}</span>
                      <span style={{ color: '#64748b' }}>⏱ {runOut.elapsedMs}ms</span>
                    </div>
                    {runOut.output && <pre className="form-input" style={{ fontSize: '0.82rem', marginBottom: '0.35rem' }}>{runOut.output}</pre>}
                    {runOut.error && <pre className="alert alert-error" style={{ fontSize: '0.8rem', marginBottom: 0, whiteSpace: 'pre-wrap' }}>{runOut.error}</pre>}
                  </div>
                )}
              </div>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
