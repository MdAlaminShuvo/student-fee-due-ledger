import { useState, type FormEvent } from 'react';
import { Plus, Trash2, Check, Edit3 } from 'lucide-react';
import { api } from '../api/client';
import type { Branch, Program } from '../types';
import { formatBdt, formatDhakaDateTime } from '../utils/dhakaTime';

interface Props {
  branches: Branch[];
  programs: Program[];
  onRefresh: () => Promise<void>;
  onError: (msg: string) => void;
  onSuccess: (msg: string) => void;
}

export function SetupScreen({ branches, programs, onRefresh, onError, onSuccess }: Props) {
  const [branchName, setBranchName] = useState('');
  const [branchCode, setBranchCode] = useState('');
  const [creatingBranch, setCreatingBranch] = useState(false);

  const [programName, setProgramName] = useState('');
  const [courseDrafts, setCourseDrafts] = useState<Array<{ name: string; fee: string }>>([
    { name: 'Frontend', fee: '10000' },
    { name: 'Backend', fee: '12000' },
  ]);
  const [creatingProgram, setCreatingProgram] = useState(false);

  const [editingCourseId, setEditingCourseId] = useState<string | null>(null);
  const [editingFee, setEditingFee] = useState('');
  const [savingCourseId, setSavingCourseId] = useState<string | null>(null);

  async function handleCreateBranch(e: FormEvent) {
    e.preventDefault();
    if (!branchName.trim() || creatingBranch) return;
    setCreatingBranch(true);
    try {
      const created = await api.createBranch(branchName.trim(), branchCode);
      setBranchName('');
      setBranchCode('');
      await onRefresh();
      onSuccess(`Branch "${created.name}" (${created.code}) তৈরি করা হয়েছে।`);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setCreatingBranch(false);
    }
  }

  async function handleCreateProgram(e: FormEvent) {
    e.preventDefault();
    if (!programName.trim() || creatingProgram) return;
    const parsedCourses = courseDrafts.map((c) => ({
      name: c.name.trim(),
      fee: Number(c.fee),
    }));

    if (parsedCourses.some((c) => !c.name || !Number.isInteger(c.fee) || c.fee < 0)) {
      onError('প্রতিটি course-এর নাম এবং পূর্ণ টাকায় (integer ≥ 0) fee দিন।');
      return;
    }

    setCreatingProgram(true);
    try {
      const created = await api.createProgram(programName.trim(), parsedCourses);
      setProgramName('');
      setCourseDrafts([{ name: '', fee: '' }]);
      await onRefresh();
      onSuccess(`Program "${created.name}" তৈরি করা হয়েছে (${created.courses.length}টি course)।`);
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setCreatingProgram(false);
    }
  }

  async function handleSaveCourseFee(courseId: string) {
    const parsed = Number(editingFee);
    if (!Number.isInteger(parsed) || parsed < 0) {
      onError('Course fee অবশ্যই পূর্ণ টাকায় (0 বা তার বেশি) হতে হবে।');
      return;
    }

    setSavingCourseId(courseId);
    try {
      await api.updateCourseFee(courseId, parsed);
      setEditingCourseId(null);
      await onRefresh();
      onSuccess('Course-এর নতুন fee সেভ হয়েছে। আগে ভর্তি হওয়া student-দের fee অপরিবর্তিত থাকবে।');
    } catch (err) {
      onError((err as Error).message);
    } finally {
      setSavingCourseId(null);
    }
  }

  return (
    <div>
      <div className="grid-2">
        <div className="card">
          <h2 className="card-title">নতুন Branch তৈরি করুন</h2>
          <form onSubmit={handleCreateBranch}>
            <div className="form-row">
              <div className="form-group">
                <label htmlFor="branch-name">Branch Name *</label>
                <input
                  id="branch-name"
                  type="text"
                  placeholder="যেমন: Mirpur Branch"
                  value={branchName}
                  onChange={(e) => setBranchName(e.target.value)}
                  required
                />
              </div>
              <div className="form-group" style={{ maxWidth: 150 }}>
                <label htmlFor="branch-code">Code (ঐচ্ছিক, 001-999)</label>
                <input
                  id="branch-code"
                  type="text"
                  maxLength={3}
                  placeholder="Auto"
                  value={branchCode}
                  onChange={(e) => setBranchCode(e.target.value)}
                />
              </div>
            </div>
            <button type="submit" className="btn btn-primary" disabled={creatingBranch}>
              <Plus size={16} /> {creatingBranch ? 'Saving...' : 'Create Branch'}
            </button>
          </form>

          <div style={{ marginTop: 18 }}>
            <div className="muted" style={{ fontWeight: 700, marginBottom: 6 }}>
              সকল Branch ({branches.length})
            </div>
            {branches.length === 0 ? (
              <p className="muted">এখনো কোনো branch নেই। প্রথমে একটি branch তৈরি করুন।</p>
            ) : (
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Code</th>
                      <th>Branch Name</th>
                      <th>Receipt Prefix</th>
                    </tr>
                  </thead>
                  <tbody>
                    {branches.map((b) => (
                      <tr key={b.id}>
                        <td className="mono"><strong>{b.code}</strong></td>
                        <td>{b.name}</td>
                        <td className="mono muted">{b.code}xxxxxxx</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </div>

        <div className="card">
          <h2 className="card-title">Course সহ নতুন Program তৈরি করুন</h2>
          <form onSubmit={handleCreateProgram}>
            <div className="form-group" style={{ marginBottom: 12 }}>
              <label htmlFor="program-name">Program Name *</label>
              <input
                id="program-name"
                type="text"
                placeholder='যেমন: Web Development - Spring 2027 Batch'
                value={programName}
                onChange={(e) => setProgramName(e.target.value)}
                required
              />
            </div>

            <div className="muted" style={{ fontWeight: 700, marginBottom: 6 }}>
              Courses (পূর্ণ টাকায়)
            </div>
            {courseDrafts.map((c, idx) => (
              <div className="form-row" key={idx} style={{ alignItems: 'center', marginBottom: 8 }}>
                <input
                  type="text"
                  placeholder="Course name"
                  value={c.name}
                  onChange={(e) => {
                    const copy = [...courseDrafts];
                    copy[idx] = { ...copy[idx], name: e.target.value };
                    setCourseDrafts(copy);
                  }}
                  style={{ flex: 2 }}
                  required
                />
                <input
                  type="number"
                  min={0}
                  step={1}
                  placeholder="Fee (BDT)"
                  value={c.fee}
                  onChange={(e) => {
                    const copy = [...courseDrafts];
                    copy[idx] = { ...copy[idx], fee: e.target.value };
                    setCourseDrafts(copy);
                  }}
                  style={{ flex: 1, minWidth: 100 }}
                  required
                />
                {courseDrafts.length > 1 && (
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    onClick={() => setCourseDrafts(courseDrafts.filter((_, i) => i !== idx))}
                    title="Remove course"
                  >
                    <Trash2 size={15} />
                  </button>
                )}
              </div>
            ))}

            <div style={{ display: 'flex', gap: 10, marginTop: 10 }}>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => setCourseDrafts([...courseDrafts, { name: '', fee: '' }])}
              >
                <Plus size={15} /> Add Course
              </button>
              <button type="submit" className="btn btn-primary" disabled={creatingProgram}>
                {creatingProgram ? 'Creating...' : 'Create Program'}
              </button>
            </div>
          </form>
        </div>
      </div>

      <div className="card">
        <h2 className="card-title">
          সকল Program ও Course Fee তালিকা ({programs.length})
        </h2>
        <p className="muted" style={{ marginTop: 0 }}>
          * কোনো course-এর fee বদলালে কেবল নতুন ভর্তির ক্ষেত্রে কার্যকর হবে; আগে ভর্তি হওয়া student-দের fee বা due বদলাবে না।
        </p>
        {programs.length === 0 ? (
          <p className="muted">এখনো কোনো program তৈরি করা হয়নি।</p>
        ) : (
          programs.map((prog) => (
            <div key={prog.id} style={{ marginBottom: 16, border: '1px solid #e2e8f0', borderRadius: 8, padding: 12 }}>
              <div style={{ fontWeight: 700, fontSize: '1rem', marginBottom: 8 }}>
                {prog.name}
              </div>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Course Name</th>
                      <th>Current Fee</th>
                      <th>Last Updated (Dhaka)</th>
                      <th>Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {prog.courses.map((course) => {
                      const isEditing = editingCourseId === course.id;
                      return (
                        <tr key={course.id}>
                          <td>{course.name}</td>
                          <td>
                            {isEditing ? (
                              <input
                                type="number"
                                min={0}
                                step={1}
                                value={editingFee}
                                onChange={(e) => setEditingFee(e.target.value)}
                                style={{ width: 130 }}
                              />
                            ) : (
                              <strong>{formatBdt(course.fee)}</strong>
                            )}
                          </td>
                          <td className="muted">{formatDhakaDateTime(course.updatedAt)}</td>
                          <td>
                            {isEditing ? (
                              <div style={{ display: 'flex', gap: 6 }}>
                                <button
                                  type="button"
                                  className="btn btn-primary btn-sm"
                                  disabled={savingCourseId === course.id}
                                  onClick={() => handleSaveCourseFee(course.id)}
                                >
                                  <Check size={14} /> Save
                                </button>
                                <button
                                  type="button"
                                  className="btn btn-secondary btn-sm"
                                  onClick={() => setEditingCourseId(null)}
                                >
                                  Cancel
                                </button>
                              </div>
                            ) : (
                              <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                onClick={() => {
                                  setEditingCourseId(course.id);
                                  setEditingFee(String(course.fee));
                                }}
                              >
                                <Edit3 size={14} /> Change Fee
                              </button>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </div>
          ))
        )}
      </div>
    </div>
  );
}
