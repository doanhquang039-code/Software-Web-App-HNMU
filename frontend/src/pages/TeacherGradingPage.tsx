import { useEffect, useState } from 'react';
import api from '../utils/api';

interface ExamItem { id: number; title: string; }
interface ResultRow {
  id: number; questionId: number; studentId: number; studentName: string;
  questionTitle: string; status: string; score: number | null;
  executionTimeMs?: number; submittedAt: string;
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

export default function TeacherGradingPage() {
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
  const [msg, setMsg] = useState('');

  useEffect(() => {
    api.get('/api/exams').then(r => {
      setExams(r.data);
      if (r.data.length > 0) setSelectedExamId(String(r.data[0].id));
    });
    api.get('/api/bank/questions').then(r => {
      setQuestions(r.data);
      if (r.data.length > 0) setSelectedQId(String(r.data[0].id));
    });
  }, []);

  useEffect(() => {
    if (tab === 'results' && selectedExamId) {
      api.get(`/api/exams/${selectedExamId}/results`).then(r => setResults(r.data));
    } else if (tab === 'proctor' && selectedExamId) {
      api.get(`/api/exams/${selectedExamId}/proctor-logs`).then(r => setProctorLogs(r.data));
    } else if (tab === 'audit') {
      api.get('/api/teacher/grading/audit-logs').then(r => setLogs(r.data));
    }
  }, [tab, selectedExamId]);

  const overrideScore = async (subId: number) => {
    const val = prompt('Nhập điểm mới:');
    if (val === null) return;
    const score = parseFloat(val);
    if (isNaN(score)) return alert('Điểm không hợp lệ.');
    const reason = prompt('Lý do chỉnh điểm:') || 'Chỉnh sửa thủ công';
    await api.post(`/api/teacher/grading/submissions/${subId}/override-score`, { score, reason });
    setMsg(`✅ Đã cập nhật điểm bài #${subId} thành ${score}`);
    api.get(`/api/exams/${selectedExamId}/results`).then(r => setResults(r.data));
  };

  const rejudgeQuestion = async (qId: number) => {
    const reason = prompt(`Lý do Rejudge câu hỏi #${qId}:`, 'Cập nhật test case');
    if (reason === null) return;
    const { data } = await api.post(`/api/teacher/grading/rejudge/${qId}`, { reason });
    setMsg(`🔄 Đã đẩy ${data.requeuedCount} bài vào hàng đợi chấm lại (TestVersion v${data.testVersion}).`);
  };

  const publishScores = async (publish: boolean) => {
    if (!selectedExamId) return;
    await api.post(`/api/exams/${selectedExamId}/publish-scores?publish=${publish}`);
    setMsg(publish ? '📢 Đã công bố điểm kỳ thi cho sinh viên!' : '🔒 Đã ẩn điểm kỳ thi.');
  };

  const exportCsv = () => {
    const header = 'SubmissionId,StudentId,StudentName,Question,Status,Score,TimeMs,SubmittedAt\n';
    const rows = results.map(r =>
      `${r.id},${r.studentId},"${r.studentName}","${r.questionTitle}",${r.status},${r.score ?? ''},${r.executionTimeMs ?? ''},${r.submittedAt}`
    ).join('\n');
    const blob = new Blob(['\uFEFF' + header + rows], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `bang-diem-ky-thi-${selectedExamId}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  };

  const checkPlagiarism = async () => {
    if (!selectedQId) return;
    const { data } = await api.get(`/api/teacher/grading/plagiarism/${selectedQId}?threshold=${threshold}`);
    setPairs(data);
  };

  return (
    <div>
      <h2 className="page-title">📊 Bảng điểm, Rejudge &amp; Kiểm tra Đạo văn</h2>
      {msg && <div className="alert alert-info">{msg}</div>}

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
            <select className="form-select" style={{ maxWidth: 340 }} value={selectedExamId} onChange={e => setSelectedExamId(e.target.value)}>
              {exams.map(e => <option key={e.id} value={e.id}>{e.title}</option>)}
            </select>
            <div style={{ display: 'flex', gap: '0.5rem' }}>
              <button className="btn btn-primary btn-sm" onClick={() => publishScores(true)}>📢 Công bố điểm</button>
              <button className="btn btn-secondary btn-sm" onClick={() => publishScores(false)}>🔒 Ẩn điểm</button>
              <button className="btn btn-success btn-sm" onClick={exportCsv} disabled={results.length === 0}>
                📥 Xuất bảng điểm CSV
              </button>
            </div>
          </div>

          {results.length === 0 ? (
            <div style={{ color: '#64748b', textAlign: 'center', padding: '1.5rem' }}>Chưa có bài nộp nào trong kỳ thi này.</div>
          ) : (
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.86rem' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
                  <th style={{ padding: '0.55rem', textAlign: 'left' }}>Sinh viên</th>
                  <th style={{ padding: '0.55rem', textAlign: 'left' }}>Câu hỏi</th>
                  <th style={{ padding: '0.55rem', textAlign: 'left' }}>Trạng thái</th>
                  <th style={{ padding: '0.55rem', textAlign: 'left' }}>Điểm</th>
                  <th style={{ padding: '0.55rem', textAlign: 'left' }}>Thời gian</th>
                  <th style={{ padding: '0.55rem', textAlign: 'left' }}>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {results.map(r => (
                  <tr key={r.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                    <td style={{ padding: '0.55rem', fontWeight: 600 }}>{r.studentName} (#{r.studentId})</td>
                    <td style={{ padding: '0.55rem' }}>{r.questionTitle}</td>
                    <td style={{ padding: '0.55rem' }}>
                      <span className={`badge ${r.status === 'Accepted' || r.status === 'Completed' ? 'badge-green' : 'badge-red'}`}>
                        {r.status}
                      </span>
                    </td>
                    <td style={{ padding: '0.55rem', fontWeight: 700 }}>{r.score ?? '-'}</td>
                    <td style={{ padding: '0.55rem', color: '#64748b' }}>{r.executionTimeMs ?? '-'}ms</td>
                    <td style={{ padding: '0.55rem', display: 'flex', gap: '0.4rem' }}>
                      <button className="btn btn-secondary btn-sm" onClick={() => overrideScore(r.id)}>✏️ Sửa điểm</button>
                      <button className="btn btn-secondary btn-sm" onClick={() => rejudgeQuestion(r.questionId)}>🔄 Rejudge</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {tab === 'plagiarism' && (
        <div className="card">
          <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center', marginBottom: '1rem', flexWrap: 'wrap' }}>
            <select className="form-select" style={{ maxWidth: 320 }} value={selectedQId} onChange={e => setSelectedQId(e.target.value)}>
              {questions.map(q => <option key={q.id} value={q.id}>{q.title}</option>)}
            </select>
            <input type="number" className="form-input" style={{ width: 110 }} value={threshold}
              onChange={e => setThreshold(Number(e.target.value))} min={10} max={100} />
            <span style={{ fontSize: '0.85rem', color: '#64748b' }}>% ngưỡng</span>
            <button className="btn btn-primary btn-sm" onClick={checkPlagiarism}>🔍 Quét đạo văn</button>
          </div>
          {pairs.length === 0 ? (
            <div style={{ color: '#64748b', fontSize: '0.9rem' }}>Không phát hiện cặp bài nộp nào vượt ngưỡng {threshold}%.</div>
          ) : (
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.875rem' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Bài nộp A (SV)</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Bài nộp B (SV)</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Độ tương đồng</th>
                </tr>
              </thead>
              <tbody>
                {pairs.map((p, i) => (
                  <tr key={i} style={{ borderBottom: '1px solid #f1f5f9' }}>
                    <td style={{ padding: '0.5rem' }}>#{p.submissionA} (SV #{p.studentA})</td>
                    <td style={{ padding: '0.5rem' }}>#{p.submissionB} (SV #{p.studentB})</td>
                    <td style={{ padding: '0.5rem' }}><span className="badge badge-red">{p.similarityPercent}%</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {tab === 'proctor' && (
        <div className="card">
          <div style={{ marginBottom: '1rem' }}>
            <select className="form-select" style={{ maxWidth: 340 }} value={selectedExamId} onChange={e => setSelectedExamId(e.target.value)}>
              {exams.map(e => <option key={e.id} value={e.id}>{e.title}</option>)}
            </select>
          </div>
          {proctorLogs.length === 0 ? (
            <div style={{ color: '#64748b' }}>Chưa ghi nhận vi phạm nào trong kỳ thi này.</div>
          ) : (
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Sinh viên</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Loại vi phạm</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Chi tiết</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>IP</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Thời gian</th>
                </tr>
              </thead>
              <tbody>
                {proctorLogs.map(p => (
                  <tr key={p.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                    <td style={{ padding: '0.5rem', fontWeight: 600 }}>{p.studentName} (#{p.studentId})</td>
                    <td style={{ padding: '0.5rem' }}><span className="badge badge-red">{p.eventType}</span></td>
                    <td style={{ padding: '0.5rem', color: '#475569' }}>{p.details || '-'}</td>
                    <td style={{ padding: '0.5rem', color: '#64748b' }}>{p.ipAddress || '-'}</td>
                    <td style={{ padding: '0.5rem', color: '#64748b' }}>{new Date(p.createdAt).toLocaleString('vi-VN')}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {tab === 'audit' && (
        <div className="card">
          {logs.length === 0 ? (
            <div style={{ color: '#64748b' }}>Chưa có nhật ký thao tác nào.</div>
          ) : (
            <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
              <thead>
                <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Người thực hiện</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Hành động</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Đối tượng</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Chi tiết</th>
                  <th style={{ padding: '0.5rem', textAlign: 'left' }}>Thời gian</th>
                </tr>
              </thead>
              <tbody>
                {logs.map(l => (
                  <tr key={l.id} style={{ borderBottom: '1px solid #f1f5f9' }}>
                    <td style={{ padding: '0.5rem', fontWeight: 600 }}>{l.actor}</td>
                    <td style={{ padding: '0.5rem' }}><span className="badge badge-blue">{l.action}</span></td>
                    <td style={{ padding: '0.5rem' }}>{l.targetEntity} #{l.targetId}</td>
                    <td style={{ padding: '0.5rem', color: '#475569' }}>{l.details}</td>
                    <td style={{ padding: '0.5rem', color: '#64748b' }}>{new Date(l.createdAt).toLocaleString('vi-VN')}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </div>
  );
}

