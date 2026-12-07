import { useEffect, useState } from 'react';
import {
  Building2,
  ClipboardList,
  FileBarChart2,
  Receipt,
  Settings,
  UserPlus,
  Users,
  X,
} from 'lucide-react';
import { api } from './api/client';
import { AdmitStudentScreen } from './components/AdmitStudentScreen';
import { CollectionReportScreen } from './components/CollectionReportScreen';
import { DueReportScreen } from './components/DueReportScreen';
import { ErrorBoundary } from './components/ErrorBoundary';
import { SetupScreen } from './components/SetupScreen';
import { StudentDetailsScreen } from './components/StudentDetailsScreen';
import { StudentsListScreen } from './components/StudentsListScreen';
import type { Branch, Program } from './types';
import { formatDhakaDateTime } from './utils/dhakaTime';

type Tab = 'students' | 'admit' | 'collections' | 'due-report' | 'setup';

const ACTIVE_BRANCH_STORAGE_KEY = 'fee_ledger_active_branch_id';

export function App() {
  const [activeTab, setActiveTab] = useState<Tab>('students');
  const [selectedStudentId, setSelectedStudentId] = useState<string | null>(null);

  const [branches, setBranches] = useState<Branch[]>([]);
  const [programs, setPrograms] = useState<Program[]>([]);
  const [activeBranchId, setActiveBranchId] = useState<string>(
    () => localStorage.getItem(ACTIVE_BRANCH_STORAGE_KEY) || ''
  );

  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [clockNow, setClockNow] = useState(() => formatDhakaDateTime(new Date().toISOString()));

  useEffect(() => {
    const id = setInterval(() => {
      setClockNow(formatDhakaDateTime(new Date().toISOString()));
    }, 15_000);
    return () => clearInterval(id);
  }, []);

  useEffect(() => {
    void loadCatalog();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function loadCatalog() {
    try {
      const [bList, pList] = await Promise.all([api.getBranches(), api.getPrograms()]);
      setBranches(bList);
      setPrograms(pList);

      if (bList.length > 0) {
        const stillExists = bList.some((b) => b.id === activeBranchId);
        if (!stillExists) {
          setActiveBranchId(bList[0].id);
          localStorage.setItem(ACTIVE_BRANCH_STORAGE_KEY, bList[0].id);
        }
      } else {
        setActiveBranchId('');
        localStorage.removeItem(ACTIVE_BRANCH_STORAGE_KEY);
      }
    } catch (err) {
      setErrorMsg((err as Error).message);
    }
  }

  function handleBranchSelect(branchId: string) {
    setActiveBranchId(branchId);
    if (branchId) {
      localStorage.setItem(ACTIVE_BRANCH_STORAGE_KEY, branchId);
    } else {
      localStorage.removeItem(ACTIVE_BRANCH_STORAGE_KEY);
    }
  }

  function showError(msg: string) {
    setSuccessMsg(null);
    setErrorMsg(msg);
  }

  function showSuccess(msg: string) {
    setErrorMsg(null);
    setSuccessMsg(msg);
  }

  function navigateTab(tab: Tab) {
    setSelectedStudentId(null);
    setActiveTab(tab);
  }

  const activeBranch = branches.find((b) => b.id === activeBranchId) ?? null;

  return (
    <ErrorBoundary>
      <div className="app-shell">
        <header className="topbar">
          <div className="brand-title">
            <Receipt size={22} />
            <span>Student Fee ও Due Ledger</span>
          </div>

          <div className="branch-bar">
            <Building2 size={16} color="#bae6fd" />
            <label htmlFor="active-branch-select">Cashier Branch:</label>
            <select
              id="active-branch-select"
              value={activeBranchId}
              onChange={(e) => handleBranchSelect(e.target.value)}
            >
              {branches.length === 0 ? (
                <option value="">-- কোনো Branch নেই (Setup-এ যান) --</option>
              ) : (
                branches.map((b) => (
                  <option key={b.id} value={b.id}>
                    {b.name} ({b.code})
                  </option>
                ))
              )}
            </select>
            <span className="clock-pill" title="Always displayed in Asia/Dhaka (UTC+6)">
              BD Time: {clockNow}
            </span>
          </div>
        </header>

        <nav className="nav-tabs">
          <button
            type="button"
            className={`nav-tab ${activeTab === 'students' && !selectedStudentId ? 'active' : ''}`}
            onClick={() => navigateTab('students')}
          >
            <Users size={16} /> Student তালিকা
          </button>
          <button
            type="button"
            className={`nav-tab ${activeTab === 'admit' ? 'active' : ''}`}
            onClick={() => navigateTab('admit')}
          >
            <UserPlus size={16} /> ভর্তি (Admission)
          </button>
          <button
            type="button"
            className={`nav-tab ${activeTab === 'collections' ? 'active' : ''}`}
            onClick={() => navigateTab('collections')}
          >
            <ClipboardList size={16} /> দৈনিক Collection
          </button>
          <button
            type="button"
            className={`nav-tab ${activeTab === 'due-report' ? 'active' : ''}`}
            onClick={() => navigateTab('due-report')}
          >
            <FileBarChart2 size={16} /> Branch Due Report
          </button>
          <button
            type="button"
            className={`nav-tab ${activeTab === 'setup' ? 'active' : ''}`}
            onClick={() => navigateTab('setup')}
          >
            <Settings size={16} /> Setup (Admin)
          </button>
        </nav>

        <main className="main-content">
          {errorMsg && (
            <div className="alert alert-error" role="alert">
              <span>{errorMsg}</span>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => setErrorMsg(null)}
                aria-label="Close error"
              >
                <X size={14} />
              </button>
            </div>
          )}

          {successMsg && (
            <div className="alert alert-success" role="status">
              <span>{successMsg}</span>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => setSuccessMsg(null)}
                aria-label="Close message"
              >
                <X size={14} />
              </button>
            </div>
          )}

          {selectedStudentId ? (
            <StudentDetailsScreen
              studentId={selectedStudentId}
              activeBranch={activeBranch}
              onBack={() => setSelectedStudentId(null)}
              onError={showError}
              onSuccess={showSuccess}
            />
          ) : activeTab === 'students' ? (
            <StudentsListScreen
              onSelectStudent={(id) => setSelectedStudentId(id)}
              onError={showError}
            />
          ) : activeTab === 'admit' ? (
            <AdmitStudentScreen
              activeBranch={activeBranch}
              programs={programs}
              onAdmitted={(id) => setSelectedStudentId(id)}
              onError={showError}
              onSuccess={showSuccess}
            />
          ) : activeTab === 'collections' ? (
            <CollectionReportScreen
              branches={branches}
              activeBranch={activeBranch}
              onSelectStudent={(id) => setSelectedStudentId(id)}
              onError={showError}
            />
          ) : activeTab === 'due-report' ? (
            <DueReportScreen
              branches={branches}
              activeBranch={activeBranch}
              onError={showError}
            />
          ) : (
            <SetupScreen
              branches={branches}
              programs={programs}
              onRefresh={loadCatalog}
              onError={showError}
              onSuccess={showSuccess}
            />
          )}
        </main>
      </div>
    </ErrorBoundary>
  );
}

export default App;
