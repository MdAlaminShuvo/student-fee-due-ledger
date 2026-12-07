export interface Branch {
  id: string;
  name: string;
  code: string;
  branchPrefix: number;
  createdAt: string;
}

export interface Course {
  id: string;
  programId: string;
  name: string;
  fee: number;
  updatedAt: string;
}

export interface Program {
  id: string;
  name: string;
  createdAt: string;
  courses: Course[];
}

export interface StudentCourseBreakdown {
  courseId: string;
  courseName: string;
  fee: number;
  discount: number;
  payable: number;
}

export interface StudentSummary {
  id: string;
  name: string;
  mobile: string;
  programId: string;
  programName: string;
  branchId: string | null;
  branchName: string | null;
  discountPercent: number;
  totalFee: number;
  totalDiscount: number;
  totalPayable: number;
  totalPaid: number;
  due: number;
  createdAt: string;
}

export interface Payment {
  id: string;
  studentId: string;
  branchId: string;
  branchName: string;
  branchCode: string;
  receiptNumber: string;
  amount: number;
  receivedAt: string;
  createdAt: string;
  isReversed: boolean;
  reversedAt: string | null;
  reversalReason: string | null;
}

export interface StudentDetails extends StudentSummary {
  courses: StudentCourseBreakdown[];
  payments: Payment[];
}

export interface CollectionPaymentItem {
  paymentId: string;
  receiptNumber: string;
  studentId: string;
  studentName: string;
  studentMobile: string;
  amount: number;
  receivedAt: string;
  isReversed: boolean;
}

export interface CollectionReversalItem {
  paymentId: string;
  receiptNumber: string;
  studentId: string;
  studentName: string;
  amount: number;
  receivedAt: string;
  reversedAt: string;
  reason: string;
}

export interface DailyCollectionReport {
  branchId: string;
  branchName: string;
  branchCode: string;
  date: string;
  timezone: string;
  totalCollected: number;
  totalReversed: number;
  netCollection: number;
  paymentCount: number;
  reversalCount: number;
  payments: CollectionPaymentItem[];
  reversals: CollectionReversalItem[];
}

export interface ProgramDueBreakdown {
  programId: string;
  programName: string;
  studentCount: number;
  totalPayable: number;
  totalPaid: number;
  totalDue: number;
}

export interface BranchDueReport {
  branchId: string;
  branchName: string;
  branchCode: string;
  totalStudents: number;
  totalPayable: number;
  totalPaid: number;
  totalDue: number;
  programs: ProgramDueBreakdown[];
}
