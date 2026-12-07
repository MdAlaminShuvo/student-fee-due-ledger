import { useEffect, useRef, useState, type FormEvent } from 'react';
import { ArrowLeft, Banknote, RotateCcw } from 'lucide-react';
import { api } from '../api/client';
import type { Branch, Payment, StudentDetails } from '../types';
import {
  dhakaInputToIsoWithOffset,
  formatBdt,
  formatDhakaDateTime,
  getNowDhakaLocalInput,
} from '../utils/dhakaTime';

interface Props {
  studentId: string;
  activeBranch: Branch | null;
  onBack: () => void;
  onError: (msg: string) => void;
  onSuccess: (msg: string) => void;
}

function makeIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

export function StudentDetailsScreen({
  studentId,
  activeBranch,
  onBack,
  onError,
  onSuccess,
}: Props) {
  const [student, setStudent] = useState<StudentDetails | null>(null);
  const [loading, setLoading] = useState(true);

  const [amount, setAmount] = useState('');
  const [receivedAtInput, setReceivedAtInput] = useState('');
  const [paying, setPaying] = useState(false);
  const payInFlightRef = useRef(false);
  const payIdemKeyRef = useRef(makeIdempotencyKey());

  const [reverseTarget, setReverseTarget] = useState<Payment | null>(null);
  const [reverseReason, setReverseReason] = useState('');
  const [reversing, setReversing] = useState(false);
  const reverseInFlightRef = useRef(false);
  const reverseIdemKeyRef = useRef(makeIdempotencyKey());

  useEffect(() => {
    void loadDetails();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [studentId]);

  async function loadDetails() {
    setLoading(true);
    try {
      const data = await api.getStudentDetails(studentId);
      setStudent(data);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setLoading(false);
    }
  }

  async function handleTakePayment(e: FormEvent) {
    e.preventDefault();
    if (payInFlightRef.current || paying) return;

    if (!activeBranch) {
      onError('প্রথমে উপরের dropdown থেকে একটি branch বাছুন।');
      return;
    }

    const parsedAmount = Number(amount);
    if (!Number.isInteger(parsedAmount) || parsedAmount <= 0) {
      onError('টাকার পরিমাণ অবশ্যই ০-এর বেশি পূর্ণ সংখ্যা (integer) হতে হবে।');
      return;
    }

    const receivedAtIso = dhakaInputToIsoWithOffset(receivedAtInput);

    payInFlightRef.current = true;
    setPaying(true);
    try {
      const payment = await api.takePayment(
        studentId,
        {
          branchId: activeBranch.id,
          amount: parsedAmount,
          receivedAt: receivedAtIso,
        },
        payIdemKeyRef.current
      );
      payIdemKeyRef.current = makeIdempotencyKey();
      setAmount('');
      setReceivedAtInput('');
      await loadDetails();
      onSuccess(
        `টাকা গ্রহণ সফল! Receipt No: ${payment.receiptNumber} (${formatBdt(payment.amount)}, Branch: ${payment.branchName})`
      );
    } catch (err) {
      // Refresh key on validation error so user can fix input and submit cleanly
      payIdemKeyRef.current = makeIdempotencyKey();
      onError((err as Error).message);
    } finally {
      payInFlightRef.current = false;
      setPaying(false);
    }
  }

  function openReverseModal(payment: Payment) {
    reverseIdemKeyRef.current = makeIdempotencyKey();
    setReverseTarget(payment);
    setReverseReason('');
  }

  async function handleConfirmReverse(e: FormEvent) {
    e.preventDefault();
    if (!reverseTarget || reverseInFlightRef.current || reversing) return;

    if (!reverseReason.trim() || reverseReason.trim().length < 2) {
      onError('Reverse করার কারণ লিখুন (কমপক্ষে ২ অক্ষর)।');
      return;
    }

    reverseInFlightRef.current = true;
    setReversing(true);
    try {
      const reversed = await api.reversePayment(
        reverseTarget.id,
        reverseReason.trim(),
        reverseIdemKeyRef.current
      );
      setReverseTarget(null);
      setReverseReason('');
      await loadDetails();
      onSuccess(`Receipt ${reversed.receiptNumber} সফলভাবে reverse করা হয়েছে।`);
    } catch (err) {
      reverseIdemKeyRef.current = makeIdempotencyKey();
      onError((err as Error).message);
    } finally {
      reverseInFlightRef.current = false;
      setReversing(false);
    }
  }

  if (loading) {
    return (
      <div className="card">
        <p className="muted">Student-এর তথ্য লোড হচ্ছে...</p>
      </div>
    );
  }

  if (!student) {
    return (
      <div className="card">
        <p>Student পাওয়া যায়নি।</p>
        <button type="button" className="btn btn-secondary" onClick={onBack}>
          <ArrowLeft size={16} /> Back to List
        </button>
      </div>
    );
  }

  return (
    <div>
      <div style={{ marginBottom: 12 }}>
        <button type="button" className="btn btn-secondary btn-sm" onClick={onBack}>
          <ArrowLeft size={15} /> Student তালিকায় ফিরুন
        </button>
      </div>

      <div className="card">
        <h2 className="card-title">
          <span>
            {student.name} <span className="mono muted">({student.mobile})</span>
          </span>
          <span className="badge badge-warn">{student.programName}</span>
        </h2>
        <p className="muted" style={{ marginTop: 0 }}>
          Admission Branch: <strong>{student.branchName ?? '—'}</strong> • Admitted:{' '}
          {formatDhakaDateTime(student.createdAt)} (BD Time) • Discount:{' '}
          <strong>{student.discountPercent}%</strong>
        </p>

        <div className="stats-grid" style={{ marginBottom: 0 }}>
          <div className="stat-box">
            <div className="stat-label">মোট Course Fee</div>
            <div className="stat-value">{formatBdt(student.totalFee)}</div>
          </div>
          <div className="stat-box">
            <div className="stat-label">Discount ({student.discountPercent}%)</div>
            <div className="stat-value">- {formatBdt(student.totalDiscount)}</div>
          </div>
          <div className="stat-box">
            <div className="stat-label">মোট Payable</div>
            <div className="stat-value">{formatBdt(student.totalPayable)}</div>
          </div>
          <div className="stat-box">
            <div className="stat-label">মোট জমা (Paid)</div>
            <div className="stat-value success">{formatBdt(student.totalPaid)}</div>
          </div>
          <div className="stat-box">
            <div className="stat-label">বকেয়া (Due)</div>
            <div className={`stat-value ${student.due > 0 ? 'danger' : 'success'}`}>
              {formatBdt(student.due)}
            </div>
          </div>
        </div>
      </div>

      <div className="grid-2">
        <div className="card">
          <h3 className="card-title">Course-wise Fee বিবরণ</h3>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Course</th>
                  <th>Fee</th>
                  <th>Discount</th>
                  <th>Payable</th>
                </tr>
              </thead>
              <tbody>
                {student.courses.map((c) => (
                  <tr key={c.courseId}>
                    <td>{c.courseName}</td>
                    <td>{formatBdt(c.fee)}</td>
                    <td>- {formatBdt(c.discount)}</td>
                    <td><strong>{formatBdt(c.payable)}</strong></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>

        <div className="card">
          <h3 className="card-title">
            টাকা নাও (Take Payment)
            {activeBranch && (
              <span className="badge badge-success">Branch: {activeBranch.name}</span>
            )}
          </h3>

          {student.due === 0 ? (
            <div className="alert alert-success" style={{ marginBottom: 0 }}>
              এই student-এর কোনো বকেয়া (Due) নেই। সম্পূর্ণ টাকা পরিশোধিত।
            </div>
          ) : (
            <form onSubmit={handleTakePayment}>
              <div className="form-row">
                <div className="form-group">
                  <label htmlFor="pay-amount">Amount (পূর্ণ টাকায়) * (Due: {formatBdt(student.due)})</label>
                  <div style={{ display: 'flex', gap: 8 }}>
                    <input
                      id="pay-amount"
                      type="number"
                      min={1}
                      step={1}
                      placeholder="যেমন: 5000"
                      value={amount}
                      onChange={(e) => {
                        setAmount(e.target.value);
                        payIdemKeyRef.current = makeIdempotencyKey();
                      }}
                      style={{ flex: 1 }}
                      required
                    />
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      onClick={() => {
                        setAmount(String(student.due));
                        payIdemKeyRef.current = makeIdempotencyKey();
                      }}
                    >
                      Full Due
                    </button>
                  </div>
                </div>
              </div>

              <div className="form-group" style={{ marginBottom: 14 }}>
                <label htmlFor="pay-received-at">
                  টাকা নেওয়ার সময় (ঐচ্ছিক — Bangladesh Time, Asia/Dhaka)
                </label>
                <input
                  id="pay-received-at"
                  type="datetime-local"
                  max={getNowDhakaLocalInput()}
                  value={receivedAtInput}
                  onChange={(e) => {
                    setReceivedAtInput(e.target.value);
                    payIdemKeyRef.current = makeIdempotencyKey();
                  }}
                />
                <span className="muted">খালি রাখলে বর্তমান সময় (এখন) ধরা হবে।</span>
              </div>

              <button type="submit" className="btn btn-primary" disabled={paying}>
                <Banknote size={16} /> {paying ? 'Processing...' : 'টাকা নাও (Receive Payment)'}
              </button>
            </form>
          )}
        </div>
      </div>

      <div className="card">
        <h3 className="card-title">
          Payment ও Reversal ইতিহাস ({student.payments.length})
        </h3>
        {student.payments.length === 0 ? (
          <p className="muted">এখনো কোনো payment নেওয়া হয়নি।</p>
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Receipt No</th>
                  <th>Branch</th>
                  <th>Amount</th>
                  <th>Received At (BD Time)</th>
                  <th>Status</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                {student.payments.map((p) => (
                  <tr key={p.id} style={p.isReversed ? { opacity: 0.72 } : undefined}>
                    <td className="mono">
                      <strong>{p.receiptNumber}</strong>
                    </td>
                    <td>
                      {p.branchName} <span className="mono muted">({p.branchCode})</span>
                    </td>
                    <td>
                      <strong style={{ textDecoration: p.isReversed ? 'line-through' : 'none' }}>
                        {formatBdt(p.amount)}
                      </strong>
                    </td>
                    <td>{formatDhakaDateTime(p.receivedAt)}</td>
                    <td>
                      {p.isReversed ? (
                        <div>
                          <span className="badge badge-danger">Reversed</span>
                          <div className="muted" style={{ marginTop: 4 }}>
                            কারণ: {p.reversalReason}
                            <br />
                            সময়: {formatDhakaDateTime(p.reversedAt)}
                          </div>
                        </div>
                      ) : (
                        <span className="badge badge-success">Active</span>
                      )}
                    </td>
                    <td>
                      {!p.isReversed ? (
                        <button
                          type="button"
                          className="btn btn-danger btn-sm"
                          onClick={() => openReverseModal(p)}
                        >
                          <RotateCcw size={14} /> Reverse
                        </button>
                      ) : (
                        <span className="muted">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {reverseTarget && (
        <div className="modal-backdrop">
          <div className="modal-card">
            <h3 className="card-title" style={{ color: '#b91c1c' }}>
              Payment Reverse করুন
            </h3>
            <p style={{ marginTop: 0 }}>
              Receipt <strong className="mono">{reverseTarget.receiptNumber}</strong> — পরিমাণ{' '}
              <strong>{formatBdt(reverseTarget.amount)}</strong> (Branch:{' '}
              <strong>{reverseTarget.branchName}</strong>)
            </p>
            <form onSubmit={handleConfirmReverse}>
              <div className="form-group" style={{ marginBottom: 14 }}>
                <label htmlFor="reverse-reason">Reverse করার কারণ *</label>
                <input
                  id="reverse-reason"
                  type="text"
                  placeholder="যেমন: ভুল student / ভুল অঙ্ক"
                  value={reverseReason}
                  onChange={(e) => setReverseReason(e.target.value)}
                  autoFocus
                  required
                />
              </div>
              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10 }}>
                <button
                  type="button"
                  className="btn btn-secondary"
                  disabled={reversing}
                  onClick={() => setReverseTarget(null)}
                >
                  Cancel
                </button>
                <button type="submit" className="btn btn-danger" disabled={reversing}>
                  {reversing ? 'Reversing...' : 'Confirm Reverse'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
