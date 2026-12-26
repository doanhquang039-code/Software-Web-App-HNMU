import { useEffect, useState } from 'react';
import api from '../utils/api';
import { getUser } from '../utils/auth';
import { downloadCsv } from '../utils/csv';
import SubmissionDetailsBox from '../components/SubmissionDetailsBox';

interface ExamItem { id: number; title: string; isScorePublished?: boolean; isPractice?: boolean; }
interface ResultRow {
  id: number; questionId: number; studentId: number; studentName: string;
  questionTitle: string; status: string; score: number | null;
  executionTimeMs?: number; submittedAt: string; aiWarning?: string | null;
}
interface PlagiarismPair {
  submissionA: number; studentA: number;
  submissionB: number; studentB: number;
  similarityPercent: number;
}
interface AuditItem {
  id: number; actor: string; action: string; targetEntity: string;
  targetId: number; details?: string; createdAt: string;
}
interface ProctorItem {
  id: number; studentId: number; studentName: string;
  eventType: string; details?: string; ipAddress?: string; createdAt: string;
}
interface SubmissionDetail {
  id: number;
  questionId: number;
  questionTitle: string;
  questionType: string;
  maxScore: number;
  studentId: number;
  studentName: string;
  studentUsername: string;
  language?: string;
  sourceCode?: string;
  essayAnswer?: string;
  status: string;
  originalScore?: number | null;
  score: number | null;
  executionTimeMs?: number;
  testVersionUsed: number;
  submittedAt: string;
  proctorViolationCount: number;
  aiWarnings: { details: string; createdAt: string }[];
}
interface PlagiarismCompareItem {
  id: number;
  studentId: number;
  studentName: string;
  studentUsername: string;
  language?: string;
  status: string;
  score: number | null;
  submittedAt: string;
  sourceCode: string;
}
interface PlagiarismCompare {
  similarityPercent: number;
  questionTitle: string;
  submissionA: PlagiarismCompareItem;
  submissionB: PlagiarismCompareItem;
}

export default function TeacherGradingPage() {
  const user = getUser();
  const canFinalizeScore = user?.role === 'Teacher' || user?.role === 'Admin';
  const [tab, setTab] = useState<'results' | 'plagiarism' | 'proctor' | 'audit'>('results');
  const [exams, setExams] = useState<ExamItem[]>([]);
  const [selectedExamId, setSelectedExamId] = useState<string>('');
  const [results, setResults] = useState<ResultRow[]>([]);
  const [proctorLogs, setProctorLogs] = useState<ProctorItem[]>([]);
  const [questions, setQuestions] = useState<{ id: number; title: string }[]>([]);
  const [selectedQId, setSelectedQId] = useState<string>('');
  const [threshold, setThreshold] = useState(75);
  const [pairs, setPairs] = useState<PlagiarismPair[]>([]);
  const [logs, setLogs] = useState<AuditItem[]>([]);
  const [auditSearch, setAuditSearch] = useState('');
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');

  // Modals: Xem bài làm & So sánh đạo văn
  const [viewingSub, setViewingSub] = useState<SubmissionDetail | null>(null);
  const [loadingSub, setLoadingSub] = useState(false);
  const [comparing, setComparing] = useState<PlagiarismCompare | null>(null);
  const [copiedCode, setCopiedCode] = useState(false);

  useEffect(() => {
    api.get('/api/exams').then(r => {
      setExams(r.data);
      if (r.data.length > 0) setSelectedExamId(String(r.data[0].id));
    }).catch(() => setErr('Không tải được danh sách kỳ thi.'));
    api.get('/api/bank/questions').then(r => {
      setQuestions(r.data);
      if (r.data.length > 0) setSelectedQId(String(r.data[0].id));
    }).catch(() => {});
  }, []);

  useEffect(() => {
    if (tab === 'results' && selectedExamId) {
      api.get(`/api/exams/${selectedExamId}/results`)
        .then(r => setResults(r.data))
        .catch(ex => { setResults([]); setErr(ex?.response?.data || 'Không có quyền xem bảng điểm kỳ thi này.'); });
    } else if (tab === 'proctor' && selectedExamId) {
      api.get(`/api/exams/${selectedExamId}/proctor-logs`)
        .then(r => setProctorLogs(r.data))
        .catch(ex => { setProctorLogs([]); setErr(ex?.response?.data || 'Không tải được nhật ký giám sát.'); });
    } else if (tab === 'audit') {
      const qs = auditSearch.trim() ? `?search=${encodeURIComponent(auditSearch.trim())}` : '';
      api.get(`/api/teacher/grading/audit-logs${qs}`)
        .then(r => setLogs(r.data))
        .catch(() => setErr('Không tải được AuditLog.'));
    }
  }, [tab, selectedExamId, auditSearch]);

  const openSubmissionModal = async (subId: number) => {
    setLoadingSub(true);
    setCopiedCode(false);
    try {
      const { data } = await api.get(`/api/teacher/grading/submissions/${subId}`);
      setViewingSub(data);
    } catch (ex: any) {
      alert(ex?.response?.data || 'Không tải được chi tiết bài làm.');
    } finally {
      setLoadingSub(false);
    }
  };

  const openPlagiarismCompare = async (pair: PlagiarismPair) => {
    try {
      const { data } = await api.get(
        `/api/teacher/grading/plagiarism/compare?submissionA=${pair.submissionA}&submissionB=${pair.submissionB}`
      );
      setComparing(data);
    } catch (ex: any) {
      alert(ex?.response?.data || 'Không thể so sánh 2 bài nộp này.');
    }
  };

  const copySource = async (text: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setCopiedCode(true);
      setTimeout(() => setCopiedCode(false), 1800);
    } catch { /* ignore */ }
  };

  const overrideScore = async (subId: number) => {
    const val = prompt('Nhập điểm mới:');
    if (val === null) return;
    const score = parseFloat(val);
    if (isNaN(score)) return alert('Điểm không hợp lệ.');
    const reason = prompt('Lý do chỉnh điểm:') || 'Chỉnh sửa thủ công';
    setErr('');
    try {
      await api.post(`/api/teacher/grading/submissions/${subId}/override-score`, { score, reason });
      setMsg(`✅ Đã cập nhật điểm bài #${subId} thành ${score}`);
      api.get(`/api/exams/${selectedExamId}/results`).then(r => setResults(r.data));
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể sửa điểm bài nộp này.');
    }
  };

  const rejudgeQuestion = async (qId: number) => {
    const reason = prompt(`Lý do Rejudge câu hỏi #${qId}:`, 'Cập nhật test case');
    if (reason === null) return;
    setErr('');
    try {
      const { data } = await api.post(`/api/teacher/grading/rejudge/${qId}`, { reason });
      setMsg(`🔄 Đã đẩy ${data.requeuedCount} bài vào hàng đợi chấm lại (TestVersion v${data.testVersion}).`);
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể Rejudge câu hỏi này.');
    }
  };

  const publishScores = async (publish: boolean) => {
    if (!selectedExamId) return;
    setErr('');
    try {
      await api.post(`/api/exams/${selectedExamId}/publish-scores?publish=${publish}`);
      setExams(prev => prev.map(e => String(e.id) === selectedExamId ? { ...e, isScorePublished: publish } : e));
      setMsg(publish ? '📢 Đã công bố điểm kỳ thi cho sinh viên!' : '🔒 Đã ẩn điểm kỳ thi.');
    } catch (ex: any) {
      setErr(ex?.response?.data || 'Không thể cập nhật trạng thái công bố điểm.');
    }
  };

  const exportCsv = () => {
    downloadCsv(
      `bang-diem-ky-thi-${selectedExamId}.csv`,
      ['SubmissionId', 'StudentId', 'StudentName', 'Question', 'Status', 'Score', 'TimeMs', 'SubmittedAt', 'AiWarning'],
      results.map(r => [r.id, r.studentId, r.studentName, r.questionTitle, r.status, r.score ?? '', r.executionTimeMs ?? '', r.submittedAt, r.aiWarning || ''])
    );
  };

  const exportPlagiarismCsv = () => {
    downloadCsv(
      `dao-van-cau-${selectedQId}.csv`,
      ['SubmissionA', 'StudentA', 'SubmissionB', 'StudentB', 'SimilarityPercent'],
      pairs.map(p => [p.submissionA, p.studentA, p.submissionB, p.studentB, p.similarityPercent])
    );
  };

  const exportProctorCsv = () => {
    downloadCsv(
      `giam-sat-ky-thi-${selectedExamId}.csv`,
      ['ID', 'StudentId', 'StudentName', 'EventType', 'Details', 'IpAddress', 'CreatedAt'],
      proctorLogs.map(p => [p.id, p.studentId, p.studentName, p.eventType, p.details || '', p.ipAddress || '', p.createdAt])
    );
  };

  const exportAuditCsv = () => {
    downloadCsv(
      'audit-logs.csv',
      ['ID', 'Actor', 'Action', 'TargetEntity', 'TargetId', 'Details', 'CreatedAt'],
      logs.map(l => [l.id, l.actor, l.action, l.targetEntity, l.targetId, l.details || '', l.createdAt])
    );
  };

  const selectedExam = exams.find(e => String(e.id) === selectedExamId);
  const plagiarismQuestions = [
    ...questions,
    ...results
      .filter(r => !questions.some(q => q.id === r.questionId))
      .filter((r, idx, arr) => arr.findIndex(x => x.questionId === r.questionId) === idx)
      .map(r => ({ id: r.questionId, title: `${r.questionTitle} (Kỳ thi)` }))
  ];

  const scoredResults = results.filter(r => r.score !== null && r.score !== undefined);
  const avgScore = scoredResults.length > 0
    ? (scoredResults.reduce((sum, r) => sum + (r.score ?? 0), 0) / scoredResults.length).toFixed(2)
    : '0.00';
  const passCount = scoredResults.filter(r => (r.score ?? 0) >= 5).length;
  const passRate = scoredResults.length > 0 ? Math.round((passCount / scoredResults.length) * 100) : 0;
  const aiFlaggedCount = results.filter(r => !!r.aiWarning).length;

  const checkPlagiarism = async () => {
    if (!selectedQId) return;
    const { data } = await api.get(`/api/teacher/grading/plagiarism/${selectedQId}?threshold=${threshold}`);
    setPairs(data);
  };

  return (
    <div>
      <h2 className="page-title">📊 Bảng điểm, Rejudge &amp; Kiểm tra Đạo văn</h2>
      {msg && <div className="alert alert-info">{msg}</div>}
      {err && <div className="alert alert-error">{err}</div>}

      <div style={{ display: 'flex', gap: '0.5rem', marginBottom: '1.25rem', flexWrap: 'wrap' }}>
        <button className={`btn btn-sm ${tab === 'results' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setTab('results')}>
          📋 Bảng điểm &amp; Rejudge
        </button>
        <button className={`btn btn-sm ${tab === 'plagiarism' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setTab('plagiarism')}>
          🕵️ Kiểm tra đạo văn
        </button>
        <button className={`btn btn-sm ${tab === 'proctor' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setTab('proctor')}>
          🚨 Giám sát gian lận
        </button>
        <button className={`btn btn-sm ${tab === 'audit' ? 'btn-primary' : 'btn-secondary'}`} onClick={() => setTab('audit')}>
          📜 Nhật ký AuditLog
        </button>
      </div>

      {tab === 'results' && (
        <div className="card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem', flexWrap: 'wrap', gap: '0.75rem' }}>
            <div style={{ display: 'flex', gap: '0.6rem', alignItems: 'center', flexWrap: 'wrap' }}>
              <select className="form-select" style={{ maxWidth: 340 }} value={selectedExamId} onChange={e => setSelectedExamId(e.target.value)}>
                {exams.map(e => <option key={e.id} value={e.id}>{e.title}</option>)}
              </select>
              {selectedExam && (
                <span className={`badge ${selectedExam.isScorePublished ? 'badge-green' : 'badge-yellow'}`}>
                  {selectedExam.isScorePublished ? '📢 Đang công bố điểm' : '🔒 Đang ẩn điểm SV'}
                </span>
              )}
            </div>
            <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
              {canFinalizeScore && (
                <>
                  <button className="btn btn-primary btn-sm" onClick={() => publishScores(true)}>📢 Công bố điểm</button>
                  <button className="btn btn-secondary btn-sm" onClick={() => publishScores(false)}>🔒 Ẩn điểm</button>
                </>
              )}
              <button className="btn btn-success btn-sm" onClick={exportCsv} disabled={results.length === 0}>
                📥 Xuất bảng điểm CSV
              </button>
            </div>
          </div>

          {results.length > 0 && (
            <div className="stat-grid" style={{ marginBottom: '1rem' }}>
              <div className="stat-card">
                <div className="stat-icon" style={{ background: '#eff6ff', color: '#2563eb' }}>📝</div>
                <div>
                  <div className="stat-val">{results.length}</div>
                  <div className="stat-label">Tổng bài nộp</div>
                </div>
              </div>
              <div className="stat-card">
                <div className="stat-icon" style={{ background: '#dcfce7', color: '#16a34a' }}>📈</div>
                <div>
                  <div className="stat-val">{avgScore}</div>
                  <div className="stat-label">Điểm trung bình</div>
                </div>
              </div>
              <div className="stat-card">
                <div className="stat-icon" style={{ background: '#f0fdfa', color: '#0d9488' }}>✅</div>
                <div>
                  <div className="stat-val">{passRate}%</div>
                  <div className="stat-label">Tỷ lệ đạt (≥ 5.0đ)</div>
                </div>
              </div>
              <div className="stat-card">
                <div className="stat-icon" style={{ background: aiFlaggedCount > 0 ? '#fee2e2' : '#f1f5f9', color: aiFlaggedCount > 0 ? '#dc2626' : '#64748b' }}>🤖</div>
                <div>
                  <div className="stat-val">{aiFlaggedCount}</div>
                  <div className="stat-label">Cảnh báo code AI</div>
                </div>
              </div>
            </div>
          )}

          {results.length === 0 ? (
            <div style={{ color: '#64748b', textAlign: 'center', padding: '1.5rem' }}>Chưa có bài nộp nào trong kỳ thi này.</div>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Sinh viên</th>
                    <th>Câu hỏi</th>
                    <th>Trạng thái</th>
                    <th>Điểm</th>
                    <th>Thời gian</th>
                    <th>Cảnh báo AI</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {results.map(r => (
                    <tr key={r.id}>
                      <td style={{ fontWeight: 600 }}>{r.studentName} (#{r.studentId})</td>
                      <td>{r.questionTitle}</td>
                      <td>
                        <span className={`badge ${r.status === 'Accepted' || r.status === 'Completed' ? 'badge-green' : 'badge-red'}`}>
                          {r.status}
                        </span>
                      </td>
                      <td style={{ fontWeight: 700 }}>{r.score ?? '-'}</td>
                      <td style={{ color: '#64748b' }}>{r.executionTimeMs ?? '-'}ms</td>
                      <td>
                        {r.aiWarning ? (
                          <button
                            type="button"
                            className="badge badge-red"
                            title={r.aiWarning}
                            style={{ border: 'none', cursor: 'pointer' }}
                            onClick={() => openSubmissionModal(r.id)}
                          >
                            ⚠️ Nghi vấn AI
                          </button>
                        ) : (
                          <span className="badge badge-gray">Bình thường</span>
                        )}
                      </td>
                      <td style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                        <button className="btn btn-primary btn-sm" onClick={() => openSubmissionModal(r.id)} disabled={loadingSub}>
                          👁️ Xem bài làm
                        </button>
                        {canFinalizeScore && (
                          <button className="btn btn-secondary btn-sm" onClick={() => overrideScore(r.id)}>✏️ Sửa điểm</button>
                        )}
                        <button className="btn btn-secondary btn-sm" onClick={() => rejudgeQuestion(r.questionId)}>🔄 Rejudge</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {tab === 'plagiarism' && (
        <div className="card">
          <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center', marginBottom: '1rem', flexWrap: 'wrap' }}>
            <select className="form-select" style={{ maxWidth: 320 }} value={selectedQId} onChange={e => setSelectedQId(e.target.value)}>
              {plagiarismQuestions.map(q => <option key={q.id} value={q.id}>{q.title}</option>)}
            </select>
            <input type="number" className="form-input" style={{ width: 110 }} value={threshold}
              onChange={e => setThreshold(Number(e.target.value))} min={10} max={100} />
            <span style={{ fontSize: '0.85rem', color: '#64748b' }}>% ngưỡng</span>
            <button className="btn btn-primary btn-sm" onClick={checkPlagiarism}>🔍 Quét đạo văn</button>
            <button className="btn btn-success btn-sm" onClick={exportPlagiarismCsv} disabled={pairs.length === 0}>
              📥 Xuất CSV
            </button>
          </div>
          {pairs.length === 0 ? (
            <div style={{ color: '#64748b', fontSize: '0.9rem' }}>Không phát hiện cặp bài nộp nào vượt ngưỡng {threshold}%.</div>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Bài nộp A (SV)</th>
                    <th>Bài nộp B (SV)</th>
                    <th>Độ tương đồng</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {pairs.map((p, i) => (
                    <tr key={i}>
                      <td>#{p.submissionA} (SV #{p.studentA})</td>
                      <td>#{p.submissionB} (SV #{p.studentB})</td>
                      <td><span className="badge badge-red">{p.similarityPercent}%</span></td>
                      <td>
                        <button className="btn btn-primary btn-sm" onClick={() => openPlagiarismCompare(p)}>
                          🔍 So sánh code
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {tab === 'proctor' && (
        <div className="card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.75rem', flexWrap: 'wrap', marginBottom: '1rem' }}>
            <select className="form-select" style={{ maxWidth: 340 }} value={selectedExamId} onChange={e => setSelectedExamId(e.target.value)}>
              {exams.map(e => <option key={e.id} value={e.id}>{e.title}</option>)}
            </select>
            <button className="btn btn-success btn-sm" onClick={exportProctorCsv} disabled={proctorLogs.length === 0}>
              📥 Xuất nhật ký CSV
            </button>
          </div>
          {proctorLogs.length === 0 ? (
            <div style={{ color: '#64748b' }}>Chưa ghi nhận vi phạm nào trong kỳ thi này.</div>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Sinh viên</th>
                    <th>Loại vi phạm</th>
                    <th>Chi tiết</th>
                    <th>IP</th>
                    <th>Thời gian</th>
                  </tr>
                </thead>
                <tbody>
                  {proctorLogs.map(p => (
                    <tr key={p.id}>
                      <td style={{ fontWeight: 600 }}>{p.studentName} (#{p.studentId})</td>
                      <td>
                        <span className={`badge ${p.eventType === 'AiCodeSuspicion' ? 'badge-yellow' : 'badge-red'}`}>
                          {p.eventType}
                        </span>
                      </td>
                      <td style={{ color: '#475569' }}>{p.details || '-'}</td>
                      <td style={{ color: '#64748b' }}>{p.ipAddress || '-'}</td>
                      <td style={{ color: '#64748b' }}>{new Date(p.createdAt).toLocaleString('vi-VN')}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {tab === 'audit' && (
        <div className="card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.75rem', flexWrap: 'wrap', marginBottom: '1rem' }}>
            <input className="form-input" style={{ maxWidth: 300 }} placeholder="🔍 Lọc hành động, người dùng, chi tiết..."
              value={auditSearch} onChange={e => setAuditSearch(e.target.value)} />
            <button className="btn btn-success btn-sm" onClick={exportAuditCsv} disabled={logs.length === 0}>
              📥 Xuất AuditLog CSV
            </button>
          </div>
          {logs.length === 0 ? (
            <div style={{ color: '#64748b' }}>Chưa có nhật ký thao tác nào.</div>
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
                  {logs.map(l => (
                    <tr key={l.id}>
                      <td style={{ fontWeight: 600 }}>{l.actor}</td>
                      <td><span className="badge badge-blue">{l.action}</span></td>
                      <td>{l.targetEntity} #{l.targetId}</td>
                      <td style={{ color: '#475569' }}>{l.details}</td>
                      <td style={{ color: '#64748b' }}>{new Date(l.createdAt).toLocaleString('vi-VN')}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {/* Modal 1: Xem chi tiết Source Code & Cảnh báo AI */}
      {viewingSub && (
        <div className="modal-backdrop" onClick={() => setViewingSub(null)}>
          <div className="modal-dialog animate-fade-up" onClick={e => e.stopPropagation()}>
            <div className="modal-header">
              <div>
                <div style={{ fontWeight: 800, fontSize: '1.05rem', color: 'var(--text-primary)' }}>
                  📄 Bài nộp #{viewingSub.id} — {viewingSub.questionTitle}
                </div>
                <div style={{ fontSize: '0.8rem', color: 'var(--text-muted)', marginTop: 2 }}>
                  SV: <strong>{viewingSub.studentName}</strong> ({viewingSub.studentUsername}) · Nộp lúc {new Date(viewingSub.submittedAt).toLocaleString('vi-VN')}
                </div>
              </div>
              <button className="btn btn-secondary btn-sm" onClick={() => setViewingSub(null)}>✕ Đóng</button>
            </div>
            <div className="modal-body">
              <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', marginBottom: '1rem', alignItems: 'center' }}>
                <span className={`badge ${viewingSub.status === 'Accepted' || viewingSub.status === 'Completed' ? 'badge-green' : 'badge-red'}`}>
                  {viewingSub.status}
                </span>
                {viewingSub.language && <span className="badge badge-blue mono">{viewingSub.language}</span>}
                <span className="badge badge-teal">Điểm: {viewingSub.score ?? '-'} / {viewingSub.maxScore}</span>
                {viewingSub.originalScore !== null && viewingSub.originalScore !== undefined && viewingSub.originalScore !== viewingSub.score && (
                  <span className="badge badge-gray">Điểm gốc: {viewingSub.originalScore}</span>
                )}
                {viewingSub.executionTimeMs !== undefined && viewingSub.executionTimeMs !== null && (
                  <span className="badge badge-gray">⏱ {viewingSub.executionTimeMs}ms</span>
                )}
                {viewingSub.proctorViolationCount > 0 && (
                  <span className="badge badge-yellow">🚨 Vi phạm quy chế: {viewingSub.proctorViolationCount} lần</span>
                )}
              </div>

              {viewingSub.aiWarnings && viewingSub.aiWarnings.length > 0 && (
                <div className="alert alert-error" style={{ marginBottom: '1rem' }}>
                  <div style={{ fontWeight: 700, marginBottom: '0.35rem' }}>🤖 Chi tiết Cảnh báo nghi vấn Code AI:</div>
                  {viewingSub.aiWarnings.map((w, idx) => (
                    <div key={idx} style={{ fontSize: '0.84rem', marginTop: 2 }}>
                      • {w.details} <span style={{ opacity: 0.7 }}>({new Date(w.createdAt).toLocaleTimeString('vi-VN')})</span>
                    </div>
                  ))}
                </div>
              )}

              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.4rem' }}>
                <span style={{ fontWeight: 700, fontSize: '0.85rem', color: 'var(--text-secondary)' }}>
                  {viewingSub.questionType === 'Essay' ? '📝 Nội dung bài tự luận:' : '💻 Source Code đã nộp:'}
                </span>
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  onClick={() => copySource(viewingSub.sourceCode || viewingSub.essayAnswer || '')}
                >
                  {copiedCode ? '✅ Đã copy' : '📋 Copy code'}
                </button>
              </div>
              <pre className="code-viewer">{viewingSub.sourceCode || viewingSub.essayAnswer || '(Trống)'}</pre>

              {viewingSub.questionType === 'Code' && (
                <SubmissionDetailsBox submissionId={viewingSub.id} />
              )}
            </div>
          </div>
        </div>
      )}

      {/* Modal 2: So sánh song song 2 bài nghi đạo văn */}
      {comparing && (
        <div className="modal-backdrop" onClick={() => setComparing(null)}>
          <div className="modal-dialog animate-fade-up" style={{ maxWidth: 1120 }} onClick={e => e.stopPropagation()}>
            <div className="modal-header">
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', flexWrap: 'wrap' }}>
                <span style={{ fontWeight: 800, fontSize: '1.05rem' }}>
                  🕵️ So sánh đạo văn — {comparing.questionTitle}
                </span>
                <span className="badge badge-red">Tương đồng Token: {comparing.similarityPercent}%</span>
              </div>
              <button className="btn btn-secondary btn-sm" onClick={() => setComparing(null)}>✕ Đóng</button>
            </div>
            <div className="modal-body">
              <div className="compare-grid">
                {[comparing.submissionA, comparing.submissionB].map((sub, idx) => (
                  <div key={sub.id} style={{ minWidth: 0 }}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.5rem', flexWrap: 'wrap', gap: '0.4rem' }}>
                      <div>
                        <span className="badge badge-blue" style={{ marginRight: 6 }}>Bài {idx === 0 ? 'A' : 'B'} #{sub.id}</span>
                        <strong>{sub.studentName}</strong> <span style={{ color: '#64748b', fontSize: '0.8rem' }}>({sub.studentUsername})</span>
                      </div>
                      <span className="badge badge-gray mono">{sub.language || '-'} · {sub.score ?? '-'}đ</span>
                    </div>
                    <pre className="code-viewer" style={{ maxHeight: 450 }}>{sub.sourceCode || '(Trống)'}</pre>
                  </div>
                ))}
              </div>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
