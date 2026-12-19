import { useEffect, useState } from 'react';
import api from '../utils/api';

interface TestDetail {
  testCaseId: number;
  status: string;
  executionTimeMs: number;
  isHidden: boolean;
  input: string;
  expectedOutput: string;
  errorMessage?: string;
}

interface DetailsResponse {
  id: number;
  status: string;
  isPublished: boolean;
  score: number | null;
  testVersionUsed: number;
  results: TestDetail[];
}

export default function SubmissionDetailsBox({ submissionId }: { submissionId: number }) {
  const [data, setData] = useState<DetailsResponse | null>(null);
  const [loadedId, setLoadedId] = useState<number | null>(null);

  useEffect(() => {
    let active = true;
    api.get(`/api/submissions/${submissionId}/details`)
      .then(r => { if (active) setData(r.data); })
      .catch(() => { if (active) setData(null); })
      .finally(() => { if (active) setLoadedId(submissionId); });
    return () => { active = false; };
  }, [submissionId]);

  if (loadedId !== submissionId) return <div style={{ marginTop: '0.75rem' }}><span className="spinner" /></div>;
  if (!data) return null;

  return (
    <div style={{ marginTop: '0.75rem', borderTop: '1px solid #e2e8f0', paddingTop: '0.75rem' }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.5rem', fontSize: '0.82rem', color: '#64748b' }}>
        <span>🧪 Chi tiết Test Cases (Phiên bản test v{data.testVersionUsed})</span>
        {!data.isPublished && (
          <span className="badge badge-yellow">🔒 Chờ giảng viên công bố điểm &amp; Hidden Test</span>
        )}
      </div>

      {data.results.length === 0 ? (
        <div style={{ fontSize: '0.82rem', color: '#64748b' }}>Không có chi tiết test case nào được hiển thị.</div>
      ) : (
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.82rem' }}>
          <thead>
            <tr style={{ borderBottom: '1px solid #e2e8f0', color: '#64748b' }}>
              <th style={{ padding: '0.4rem', textAlign: 'left' }}>Test</th>
              <th style={{ padding: '0.4rem', textAlign: 'left' }}>Loại</th>
              <th style={{ padding: '0.4rem', textAlign: 'left' }}>Trạng thái</th>
              <th style={{ padding: '0.4rem', textAlign: 'left' }}>Thời gian</th>
              <th style={{ padding: '0.4rem', textAlign: 'left' }}>Ghi chú</th>
            </tr>
          </thead>
          <tbody>
            {data.results.map((r, idx) => (
              <tr key={r.testCaseId} style={{ borderBottom: '1px solid #f1f5f9' }}>
                <td style={{ padding: '0.4rem', fontWeight: 600 }}>#{idx + 1}</td>
                <td style={{ padding: '0.4rem' }}>
                  <span className={`badge ${r.isHidden ? 'badge-gray' : 'badge-blue'}`}>
                    {r.isHidden ? 'Hidden' : 'Public'}
                  </span>
                </td>
                <td style={{ padding: '0.4rem' }}>
                  <span className={`badge ${r.status === 'Accepted' ? 'badge-green' : 'badge-red'}`}>
                    {r.status}
                  </span>
                </td>
                <td style={{ padding: '0.4rem', color: '#64748b' }}>{r.executionTimeMs}ms</td>
                <td style={{ padding: '0.4rem', color: '#b91c1c', maxWidth: 260, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                  {r.errorMessage || '-'}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}

