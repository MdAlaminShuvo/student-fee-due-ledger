import type {
  Branch,
  BranchDueReport,
  Course,
  DailyCollectionReport,
  Payment,
  Program,
  StudentDetails,
  StudentSummary,
} from '../types';

export const API_BASE_URL = (
  import.meta.env.VITE_API_BASE_URL || 'http://localhost:8080'
).replace(/\/$/, '');

export class ApiError extends Error {
  statusCode: number;
  errorCode: string;

  constructor(statusCode: number, errorCode: string, message: string) {
    super(message);
    this.statusCode = statusCode;
    this.errorCode = errorCode;
  }
}

async function request<T>(
  path: string,
  options: RequestInit = {}
): Promise<T> {
  let response: Response;
  try {
    response = await fetch(`${API_BASE_URL}${path}`, {
      ...options,
      headers: {
        'Content-Type': 'application/json',
        ...(options.headers || {}),
      },
    });
  } catch {
    throw new ApiError(
      0,
      'NETWORK_ERROR',
      `সার্ভারের সাথে সংযোগ করা যাচ্ছে না (${API_BASE_URL})। দয়া করে নিশ্চিত করুন backend চালু আছে।`
    );
  }

  const text = await response.text();
  let payload: Record<string, unknown> | null = null;
  try {
    payload = text ? (JSON.parse(text) as Record<string, unknown>) : null;
  } catch {
    payload = null;
  }

  if (!response.ok) {
    const message =
      (payload && typeof payload.message === 'string' && payload.message) ||
      `Request failed with status ${response.status}`;
    const errorCode =
      (payload && typeof payload.error === 'string' && payload.error) ||
      `HTTP_${response.status}`;
    throw new ApiError(response.status, errorCode, message);
  }

  return payload as T;
}

export const api = {
  getBranches: () => request<Branch[]>('/branches'),

  createBranch: (name: string, code?: string) =>
    request<Branch>('/branches', {
      method: 'POST',
      body: JSON.stringify({ name, code: code?.trim() ? code.trim() : null }),
    }),

  getPrograms: () => request<Program[]>('/programs'),

  createProgram: (name: string, courses: Array<{ name: string; fee: number }>) =>
    request<Program>('/programs', {
      method: 'POST',
      body: JSON.stringify({ name, courses }),
    }),

  updateCourseFee: (courseId: string, fee: number) =>
    request<Course>(`/courses/${courseId}`, {
      method: 'PATCH',
      body: JSON.stringify({ fee }),
    }),

  getStudents: (search?: string) => {
    const query = search?.trim()
      ? `?search=${encodeURIComponent(search.trim())}`
      : '';
    return request<StudentSummary[]>(`/students${query}`);
  },

  admitStudent: (payload: {
    name: string;
    mobile: string;
    programId: string;
    courseIds: string[];
    discountPercent: number;
    branchId: string | null;
  }) =>
    request<StudentDetails>('/students', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  getStudentDetails: (studentId: string) =>
    request<StudentDetails>(`/students/${studentId}`),

  takePayment: (
    studentId: string,
    payload: { branchId: string; amount: number; receivedAt?: string },
    idempotencyKey: string
  ) =>
    request<Payment>(`/students/${studentId}/payments`, {
      method: 'POST',
      headers: {
        'Idempotency-Key': idempotencyKey,
      },
      body: JSON.stringify(payload),
    }),

  reversePayment: (
    paymentId: string,
    reason: string,
    idempotencyKey: string
  ) =>
    request<Payment>(`/payments/${paymentId}/reversal`, {
      method: 'POST',
      headers: {
        'Idempotency-Key': idempotencyKey,
      },
      body: JSON.stringify({ reason }),
    }),

  getDailyCollections: (branchId: string, date: string) =>
    request<DailyCollectionReport>(
      `/branches/${branchId}/collections?date=${encodeURIComponent(date)}`
    ),

  getBranchDueReport: (branchId: string) =>
    request<BranchDueReport>(`/branches/${branchId}/due-report`),
};
