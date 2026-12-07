import { useEffect, useState } from 'react';
import { Search, Eye } from 'lucide-react';
import { api } from '../api/client';
import type { StudentSummary } from '../types';
import { formatBdt } from '../utils/dhakaTime';

interface Props {
  onSelectStudent: (studentId: string) => void;
  onError: (msg: string) => void;
}

export function StudentsListScreen({ onSelectStudent, onError }: Props) {
  const [search, setSearch] = useState('');
  const [students, setStudents] = useState<StudentSummary[]>([]);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadStudents(search);
    }, 200);
    return () => clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [search]);

  async function loadStudents(term: string) {
    setLoading(true);
    try {
      const data = await api.getStudents(term);
      setStudents(data);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="card">
      <div className="card-title">
        <span>Student তালিকা ও বকেয়া (Students & Dues)</span>
        <span className="muted">মোট: {students.length} জন</span>
      </div>

      <div className="form-row" style={{ alignItems: 'center', marginBottom: 14 }}>
        <div style={{ position: 'relative', flex: 1, maxWidth: 420 }}>
          <Search
            size={16}
            style={{ position: 'absolute', left: 10, top: 10, color: '#64748b' }}
          />
          <input
            type="text"
            placeholder="নাম বা মোবাইল নম্বর দিয়ে খুঁজুন..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            style={{ width: '100%', paddingLeft: 34 }}
          />
        </div>
        <button
          type="button"
          className="btn btn-secondary"
          onClick={() => void loadStudents(search)}
        >
          Refresh
        </button>
      </div>

      {loading ? (
        <p className="muted">লোড হচ্ছে...</p>
      ) : students.length === 0 ? (
        <p className="muted">কোনো student পাওয়া যায়নি।</p>
      ) : (
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Student</th>
                <th>Mobile</th>
                <th>Program</th>
                <th>Branch</th>
                <th>Payable</th>
                <th>Paid</th>
                <th>Due</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              {students.map((s) => (
                <tr key={s.id}>
                  <td><strong>{s.name}</strong></td>
                  <td className="mono">{s.mobile}</td>
                  <td>{s.programName}</td>
                  <td className="muted">{s.branchName ?? '—'}</td>
                  <td>{formatBdt(s.totalPayable)}</td>
                  <td style={{ color: '#15803d', fontWeight: 600 }}>{formatBdt(s.totalPaid)}</td>
                  <td>
                    {s.due > 0 ? (
                      <span className="badge badge-danger">{formatBdt(s.due)}</span>
                    ) : (
                      <span className="badge badge-success">Paid (৳ 0)</span>
                    )}
                  </td>
                  <td>
                    <button
                      type="button"
                      className="btn btn-primary btn-sm"
                      onClick={() => onSelectStudent(s.id)}
                    >
                      <Eye size={14} /> Details / Pay
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
