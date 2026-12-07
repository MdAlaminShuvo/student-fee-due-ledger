import { useState, type FormEvent } from 'react';
import { UserPlus, ArrowRight } from 'lucide-react';
import { api } from '../api/client';
import type { Branch, Program, StudentDetails } from '../types';
import { formatBdt } from '../utils/dhakaTime';

interface Props {
  activeBranch: Branch | null;
  programs: Program[];
  onAdmitted: (studentId: string) => void;
  onError: (msg: string) => void;
  onSuccess: (msg: string) => void;
}

export function AdmitStudentScreen({
  activeBranch,
  programs,
  onAdmitted,
  onError,
  onSuccess,
}: Props) {
  const [name, setName] = useState('');
  const [mobile, setMobile] = useState('');
  const [selectedProgramId, setSelectedProgramId] = useState('');
  const [selectedCourseIds, setSelectedCourseIds] = useState<string[]>([]);
  const [discountPercent, setDiscountPercent] = useState('0');
  const [submitting, setSubmitting] = useState(false);
  const [admittedResult, setAdmittedResult] = useState<StudentDetails | null>(null);

  const selectedProgram = programs.find((p) => p.id === selectedProgramId) ?? null;

  function handleProgramChange(progId: string) {
    setSelectedProgramId(progId);
    setSelectedCourseIds([]);
  }

  function toggleCourse(courseId: string) {
    setSelectedCourseIds((prev) =>
      prev.includes(courseId) ? prev.filter((id) => id !== courseId) : [...prev, courseId]
    );
  }

  const totalFeePreview = selectedProgram
    ? selectedProgram.courses
        .filter((c) => selectedCourseIds.includes(c.id))
        .reduce((sum, c) => sum + c.fee, 0)
    : 0;

  const pctNum = Number(discountPercent || 0);
  const pctBasisPoints = Math.round(pctNum * 100);
  const isValidPct =
    !Number.isNaN(pctNum) &&
    pctNum >= 0 &&
    pctNum <= 100 &&
    Math.abs(pctNum * 100 - pctBasisPoints) < 1e-6;
  const discountPreview = isValidPct
    ? Math.floor((totalFeePreview * pctBasisPoints + 5000) / 10000)
    : 0;
  const payablePreview = totalFeePreview - discountPreview;

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    if (submitting) return;

    if (!activeBranch) {
      onError('প্রথমে উপরের dropdown থেকে একটি branch বাছুন (বা Setup থেকে branch তৈরি করুন)।');
      return;
    }
    if (!selectedProgram) {
      onError('একটি program বাছুন।');
      return;
    }
    if (selectedCourseIds.length === 0) {
      onError('অন্তত একটি course নির্বাচন করুন।');
      return;
    }
    if (!isValidPct) {
      onError('Discount % অবশ্যই ০ থেকে ১০০-এর মধ্যে এবং দশমিকের পর সর্বোচ্চ ২ ঘর হতে হবে।');
      return;
    }

    setSubmitting(true);
    try {
      const details = await api.admitStudent({
        name: name.trim(),
        mobile: mobile.trim(),
        programId: selectedProgram.id,
        courseIds: selectedCourseIds,
        discountPercent: Number(pctNum.toFixed(2)),
        branchId: activeBranch.id,
      });
      setAdmittedResult(details);
      setName('');
      setMobile('');
      setSelectedCourseIds([]);
      setDiscountPercent('0');
      onSuccess(`Student "${details.name}" সফলভাবে ভর্তি হয়েছেন।`);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div>
      <div className="card">
        <h2 className="card-title">
          নতুন Student ভর্তি (Admission)
          {activeBranch && (
            <span className="badge badge-warn">Branch: {activeBranch.name}</span>
          )}
        </h2>

        {programs.length === 0 ? (
          <p className="muted">প্রথমে "Setup (Admin)" ট্যাব থেকে Program ও Course তৈরি করুন।</p>
        ) : (
          <form onSubmit={handleSubmit}>
            <div className="form-row">
              <div className="form-group">
                <label htmlFor="student-name">Student Name *</label>
                <input
                  id="student-name"
                  type="text"
                  placeholder="যেমন: তানভীর আহমেদ"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  required
                />
              </div>
              <div className="form-group">
                <label htmlFor="student-mobile">Mobile Number *</label>
                <input
                  id="student-mobile"
                  type="text"
                  placeholder="যেমন: 01712345678"
                  value={mobile}
                  onChange={(e) => setMobile(e.target.value)}
                  required
                />
              </div>
            </div>

            <div className="form-row">
              <div className="form-group">
                <label htmlFor="admission-program">Program *</label>
                <select
                  id="admission-program"
                  value={selectedProgramId}
                  onChange={(e) => handleProgramChange(e.target.value)}
                  required
                >
                  <option value="">-- Program বাছুন --</option>
                  {programs.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name}
                    </option>
                  ))}
                </select>
              </div>
              <div className="form-group" style={{ maxWidth: 220 }}>
                <label htmlFor="discount-pct">Discount % (0–100, max 2 dec)</label>
                <input
                  id="discount-pct"
                  type="number"
                  min={0}
                  max={100}
                  step="0.01"
                  value={discountPercent}
                  onChange={(e) => setDiscountPercent(e.target.value)}
                />
              </div>
            </div>

            {selectedProgram && (
              <div style={{ marginBottom: 14 }}>
                <label style={{ fontSize: '0.85rem', fontWeight: 600 }}>
                  Course নির্বাচন করুন (একাধিক বাছা যাবে) *
                </label>
                <div className="checkbox-list">
                  {selectedProgram.courses.map((course) => {
                    const checked = selectedCourseIds.includes(course.id);
                    return (
                      <label
                        key={course.id}
                        className={`checkbox-item ${checked ? 'selected' : ''}`}
                      >
                        <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                          <input
                            type="checkbox"
                            checked={checked}
                            onChange={() => toggleCourse(course.id)}
                          />
                          <span>{course.name}</span>
                        </span>
                        <strong>{formatBdt(course.fee)}</strong>
                      </label>
                    );
                  })}
                </div>
              </div>
            )}

            <div className="stats-grid">
              <div className="stat-box">
                <div className="stat-label">মোট Course Fee</div>
                <div className="stat-value">{formatBdt(totalFeePreview)}</div>
              </div>
              <div className="stat-box">
                <div className="stat-label">Discount ({pctNum || 0}%)</div>
                <div className="stat-value">- {formatBdt(discountPreview)}</div>
              </div>
              <div className="stat-box">
                <div className="stat-label">মোট Payable</div>
                <div className="stat-value success">{formatBdt(payablePreview)}</div>
              </div>
            </div>

            <button type="submit" className="btn btn-primary" disabled={submitting}>
              <UserPlus size={16} /> {submitting ? 'Saving...' : 'Save Admission'}
            </button>
          </form>
        )}
      </div>

      {admittedResult && (
        <div className="card" style={{ borderColor: '#86efac' }}>
          <h2 className="card-title">
            ভর্তি সম্পন্ন: {admittedResult.name} ({admittedResult.mobile})
            <button
              type="button"
              className="btn btn-primary btn-sm"
              onClick={() => onAdmitted(admittedResult.id)}
            >
              টাকা নিন / Details দেখুন <ArrowRight size={14} />
            </button>
          </h2>
          <p className="muted" style={{ marginTop: 0 }}>
            Program: <strong>{admittedResult.programName}</strong> • Discount:{' '}
            <strong>{admittedResult.discountPercent}%</strong>
          </p>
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
                {admittedResult.courses.map((c) => (
                  <tr key={c.courseId}>
                    <td>{c.courseName}</td>
                    <td>{formatBdt(c.fee)}</td>
                    <td>- {formatBdt(c.discount)}</td>
                    <td><strong>{formatBdt(c.payable)}</strong></td>
                  </tr>
                ))}
                <tr style={{ background: '#f8fafc', fontWeight: 700 }}>
                  <td>মোট (Total)</td>
                  <td>{formatBdt(admittedResult.totalFee)}</td>
                  <td>- {formatBdt(admittedResult.totalDiscount)}</td>
                  <td>{formatBdt(admittedResult.totalPayable)}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
}
