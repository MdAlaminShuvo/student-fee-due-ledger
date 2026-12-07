import { useEffect, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import { api } from '../api/client';
import type { Branch, BranchDueReport } from '../types';
import { formatBdt } from '../utils/dhakaTime';

interface Props {
  branches: Branch[];
  activeBranch: Branch | null;
  onError: (msg: string) => void;
}

export function DueReportScreen({ branches, activeBranch, onError }: Props) {
  const [branchId, setBranchId] = useState(activeBranch?.id ?? '');
  const [report, setReport] = useState<BranchDueReport | null>(null);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!branchId && activeBranch) {
      setBranchId(activeBranch.id);
    }
  }, [activeBranch, branchId]);

  useEffect(() => {
    if (branchId) {
      void fetchDueReport(branchId);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [branchId]);

  async function fetchDueReport(bId: string) {
    setLoading(true);
    try {
      const data = await api.getBranchDueReport(bId);
      setReport(data);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="card">
      <div className="card-title">
        <span>Branch Due Report (Program অনুযায়ী বকেয়া)</span>
      </div>

      <div className="form-row" style={{ alignItems: 'flex-end' }}>
        <div className="form-group" style={{ maxWidth: 320 }}>
          <label htmlFor="due-branch">Branch</label>
          <select
            id="due-branch"
            value={branchId}
            onChange={(e) => setBranchId(e.target.value)}
          >
            <option value="">-- Branch বাছুন --</option>
            {branches.map((b) => (
              <option key={b.id} value={b.id}>
                {b.name} ({b.code})
              </option>
            ))}
          </select>
        </div>

        <button
          type="button"
          className="btn btn-secondary"
          disabled={!branchId || loading}
          onClick={() => branchId && void fetchDueReport(branchId)}
        >
          <RefreshCw size={15} /> Refresh
        </button>
      </div>

      {loading && <p className="muted">Due report লোড হচ্ছে...</p>}

      {report && !loading && (
        <>
          <div className="stats-grid" style={{ marginTop: 14 }}>
            <div className="stat-box">
              <div className="stat-label">মোট ভর্তি Student</div>
              <div className="stat-value">{report.totalStudents} জন</div>
            </div>
            <div className="stat-box">
              <div className="stat-label">মোট Payable</div>
              <div className="stat-value">{formatBdt(report.totalPayable)}</div>
            </div>
            <div className="stat-box">
              <div className="stat-label">মোট আদায় (Paid)</div>
              <div className="stat-value success">{formatBdt(report.totalPaid)}</div>
            </div>
            <div className="stat-box">
              <div className="stat-label">মোট বকেয়া (Due)</div>
              <div className={`stat-value ${report.totalDue > 0 ? 'danger' : 'success'}`}>
                {formatBdt(report.totalDue)}
              </div>
            </div>
          </div>

          {report.programs.length === 0 ? (
            <p className="muted">এই branch-এ এখনো কোনো student ভর্তি হয়নি।</p>
          ) : (
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Program</th>
                    <th>Students</th>
                    <th>Total Payable</th>
                    <th>Total Paid</th>
                    <th>Total Due</th>
                  </tr>
                </thead>
                <tbody>
                  {report.programs.map((p) => (
                    <tr key={p.programId}>
                      <td><strong>{p.programName}</strong></td>
                      <td>{p.studentCount}</td>
                      <td>{formatBdt(p.totalPayable)}</td>
                      <td style={{ color: '#15803d' }}>{formatBdt(p.totalPaid)}</td>
                      <td>
                        <span className={`badge ${p.totalDue > 0 ? 'badge-danger' : 'badge-success'}`}>
                          {formatBdt(p.totalDue)}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </div>
  );
}
