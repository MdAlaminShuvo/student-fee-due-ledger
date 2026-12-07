import { useEffect, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import { api } from '../api/client';
import type { Branch, DailyCollectionReport } from '../types';
import { formatBdt, formatDhakaDateTime, getTodayDhakaDate } from '../utils/dhakaTime';

interface Props {
  branches: Branch[];
  activeBranch: Branch | null;
  onSelectStudent: (studentId: string) => void;
  onError: (msg: string) => void;
}

export function CollectionReportScreen({
  branches,
  activeBranch,
  onSelectStudent,
  onError,
}: Props) {
  const [branchId, setBranchId] = useState(activeBranch?.id ?? '');
  const [date, setDate] = useState(getTodayDhakaDate());
  const [report, setReport] = useState<DailyCollectionReport | null>(null);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!branchId && activeBranch) {
      setBranchId(activeBranch.id);
    }
  }, [activeBranch, branchId]);

  useEffect(() => {
    if (branchId && date) {
      void fetchReport(branchId, date);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [branchId, date]);

  async function fetchReport(bId: string, d: string) {
    setLoading(true);
    try {
      const data = await api.getDailyCollections(bId, d);
      setReport(data);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div>
      <div className="card">
        <div className="card-title">
          <span>দৈনিক Collection Report (Bangladesh Time: Asia/Dhaka, UTC+6)</span>
        </div>

        <div className="form-row" style={{ alignItems: 'flex-end' }}>
          <div className="form-group">
            <label htmlFor="report-branch">Branch</label>
            <select
              id="report-branch"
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

          <div className="form-group" style={{ maxWidth: 220 }}>
            <label htmlFor="report-date">তারিখ (BD Date)</label>
            <input
              id="report-date"
              type="date"
              value={date}
              onChange={(e) => setDate(e.target.value)}
            />
          </div>

          <button
            type="button"
            className="btn btn-secondary"
            disabled={!branchId || loading}
            onClick={() => branchId && void fetchReport(branchId, date)}
          >
            <RefreshCw size={15} /> Refresh
          </button>
        </div>

        {loading && <p className="muted">Report লোড হচ্ছে...</p>}

        {report && !loading && (
          <>
            <div className="stats-grid" style={{ marginTop: 14 }}>
              <div className="stat-box">
                <div className="stat-label">মোট জমা (Gross Collected • {report.paymentCount}টি)</div>
                <div className="stat-value success">{formatBdt(report.totalCollected)}</div>
              </div>
              <div className="stat-box">
                <div className="stat-label">মোট Reversal ({report.reversalCount}টি)</div>
                <div className="stat-value danger">- {formatBdt(report.totalReversed)}</div>
              </div>
              <div className="stat-box">
                <div className="stat-label">নিট ক্যাশ (Net Cash to Match)</div>
                <div className="stat-value">{formatBdt(report.netCollection)}</div>
              </div>
            </div>

            <h3 className="card-title" style={{ marginTop: 18 }}>
              এই দিনের Payments ({report.payments.length})
            </h3>
            {report.payments.length === 0 ? (
              <p className="muted">এই তারিখে কোনো payment নেই।</p>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Receipt No</th>
                      <th>Student</th>
                      <th>Mobile</th>
                      <th>Amount</th>
                      <th>Received At (BD Time)</th>
                      <th>Current Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    {report.payments.map((p) => (
                      <tr key={p.paymentId}>
                        <td className="mono"><strong>{p.receiptNumber}</strong></td>
                        <td>
                          <button
                            type="button"
                            className="btn btn-secondary btn-sm"
                            onClick={() => onSelectStudent(p.studentId)}
                          >
                            {p.studentName}
                          </button>
                        </td>
                        <td className="mono">{p.studentMobile}</td>
                        <td><strong>{formatBdt(p.amount)}</strong></td>
                        <td>{formatDhakaDateTime(p.receivedAt)}</td>
                        <td>
                          {p.isReversed ? (
                            <span className="badge badge-warn">Later Reversed</span>
                          ) : (
                            <span className="badge badge-success">Active</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}

            <h3 className="card-title" style={{ marginTop: 22 }}>
              এই দিনের Reversals ({report.reversals.length})
            </h3>
            {report.reversals.length === 0 ? (
              <p className="muted">এই তারিখে কোনো reversal হয়নি।</p>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Receipt No</th>
                      <th>Student</th>
                      <th>Amount</th>
                      <th>Original Received At</th>
                      <th>Reversed At (BD Time)</th>
                      <th>Reason</th>
                    </tr>
                  </thead>
                  <tbody>
                    {report.reversals.map((r) => (
                      <tr key={r.paymentId}>
                        <td className="mono"><strong>{r.receiptNumber}</strong></td>
                        <td>{r.studentName}</td>
                        <td style={{ color: '#b91c1c', fontWeight: 700 }}>
                          - {formatBdt(r.amount)}
                        </td>
                        <td className="muted">{formatDhakaDateTime(r.receivedAt)}</td>
                        <td>{formatDhakaDateTime(r.reversedAt)}</td>
                        <td>{r.reason}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </>
        )}
      </div>
    </div>
  );
}
