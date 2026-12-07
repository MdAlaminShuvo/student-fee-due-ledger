# Architectural Decisions & Trade-offs

This document explains the design decisions made for ambiguous or underspecified parts of the **Student Fee & Due Ledger** assignment, the trade-offs involved, and what would evolve in a high-scale production deployment.

---

## 1. 10-Digit Gapless Per-Branch Receipt Numbers

- **Format:** `BBBNNNNNNN` (3-digit zero-padded branch prefix `001`–`999` + 7-digit sequential receipt counter `0000001`–`9999999`), e.g. `0010000001`, `0010000002`, `0020000001`.
  - Why: Every receipt number immediately identifies the issuing branch from its first 3 digits, stays strictly 10 digits, and supports up to 999 branches and 9,999,999 receipts per branch.
- **Why NOT a PostgreSQL `SEQUENCE` (`nextval`):**
  - PostgreSQL sequences do not roll back when a transaction aborts or fails validation (e.g., `422` overpayment). That would create gaps in receipt numbers, which the specification explicitly treats as an audit red flag.
- **Chosen Mechanism:**
  - Each branch has a dedicated row in `branch_receipt_counters` (`BranchId`, `LastSequence`).
  - Inside `TakePaymentAsync`, **all validations** (student existence, `receivedAt <= now`, `amount > 0`, `amount <= remaining due`) run **first** under a row lock on the student (`SELECT ... FOR UPDATE`).
  - **Only after** every check passes do we execute:
    ```sql
    UPDATE branch_receipt_counters
    SET "LastSequence" = "LastSequence" + 1
    WHERE "BranchId" = @branchId
    RETURNING "LastSequence";
    ```
    in the same ACID transaction as inserting the `payments` row (which also has a `UNIQUE` index on `ReceiptNumber`).
  - If anything fails, the transaction rolls back and `LastSequence` is untouched — guaranteeing **zero gaps and zero duplicates** across multiple app instances.
- **Trade-off & Production Evolution:**
  - `UPDATE ... RETURNING` serializes receipt issuance *per branch* for the brief duration of the DB transaction (sub-millisecond). For an IT training institute ("একই মিনিটে শত শত payment", i.e. < 20–50 writes/sec per branch), this easily handles the load without contention. At tens of thousands of TPS on a single branch, we would shard counters per branch-counter-bucket or use an append-only ledger queue per branch.

---

## 2. Multi-Instance Concurrency Control & Deadlock Avoidance

- **Requirement:** Multiple cashiers at the same branch, multiple app instances in production, and no concurrent payment/reversal corruption on the same student.
- **Chosen Mechanism:**
  - Strict deterministic lock ordering inside PostgreSQL `ReadCommitted` transactions:
    1. Acquire row-level lock on `students` (`SELECT "Id" FROM students WHERE "Id" = @studentId FOR UPDATE`) **first** (both `TakePaymentAsync` and `ReversePaymentAsync` do this).
    2. Acquire row-level lock on `branch_receipt_counters` **second** (only in `TakePaymentAsync` after due validation succeeds).
- **Why `FOR UPDATE` over `SERIALIZABLE` isolation alone:**
  - `SERIALIZABLE` throws transient serialization failure errors (`40001`) under heavy contention on the same student, forcing retry loops. Explicit row-level `FOR UPDATE` cleanly queues concurrent transactions for the same student while allowing payments for *different* students to proceed in parallel without retry overhead.
  - Because lock order is always `students` -> `branch_receipt_counters`, circular deadlocks cannot occur.

---

## 3. What Is Stored in Redis & Why

Redis serves two distinct roles:

1. **Catalog Read Caching (`cache:branches:v1`, `cache:programs:v1`, 10-minute TTL):**
   - Branches, programs, and course fees are read on almost every UI load and admission screen, while writes (`POST /branches`, `POST /programs`, `PATCH /courses/{courseId}`) are rare.
   - Any write immediately invalidates the corresponding cache key (`DEL`).
2. **Distributed Double-Click & Retry Idempotency (`idem:lock:*`, `idem:res:*`, 24-hour TTL):**
   - The UI sends an `Idempotency-Key` header on `POST /students/{studentId}/payments` and `POST /payments/{paymentId}/reversal`.
   - Redis `SET key "1" NX EX 30` prevents two simultaneous double-click requests hitting *different* backend instances from racing, and `idem:res:*` caches the completed response for fast replay.
   - **Durable Fallback:** We also persist the idempotency record inside PostgreSQL (`idempotency_records`) in the same ACID transaction as the payment/reversal. If Redis restarts or evicts a key, PostgreSQL still blocks duplicates; if Redis itself is temporarily unreachable, `RedisCacheService` logs a warning and degrades gracefully to PostgreSQL locking rather than taking down cashiers.

- **What is deliberately NOT cached in Redis:**
  - Student `due` balances or receipt counters. Money balances and gapless receipt numbers must remain strictly ACID-consistent in PostgreSQL so stale cache values can never allow an overpayment or receipt collision.

---

## 4. Rounding & Course-Wise Discount Allocation

- **Rounding Rule:** Spec requires `totalDiscount = round(totalFee * discountPercent / 100)` where exact `.5` rounds **up** (`87.5 -> 88`).
  - C#'s default `Math.Round` uses Banker's rounding (`MidpointRounding.ToEven`), which would round `86.5` down to `86`. We explicitly use `MidpointRounding.AwayFromZero` on `decimal` arithmetic (and integer basis-points math on the frontend preview).
- **Course-Wise Breakdown Consistency:**
  - When a student enrolls in multiple courses (e.g., 3 courses of 575 BDT each at 10% discount -> total 1725 BDT, total discount `172.5 -> 173` BDT), rounding each course's discount independently (`58 + 58 + 58 = 174`) would not equal the student's `totalDiscount` (`173`).
  - We allocate `totalDiscount` across enrolled courses via **largest-remainder allocation**, ensuring `sum(course.Discount) == student.TotalDiscount` and `sum(course.Payable) == student.TotalPayable`.
- **Snapshot Isolation:** `student_courses` snapshots `CourseNameSnapshot`, `FeeAtEnrollment`, `AllocatedDiscount`, and `NetPayable` at enrollment time so subsequent `PATCH /courses/{courseId}` fee changes never alter existing students.

---

## 5. Admission Branch & Cross-Branch Payments

- In the UI, the cashier selects an active branch from the top dropdown, which is stored as `Student.BranchId` upon admission (`POST /students`) so the **Branch Due Report** (`GET /branches/{branchId}/due-report`) can group dues for students admitted at that branch by program.
- For direct API callers (e.g., automated tests calling `POST /students` without `branchId`), `branchId` is optional/nullable so API compatibility is preserved.
- Payments (`POST /students/{studentId}/payments`) always take an explicit `branchId` (from the cashier's active branch in UI), allowing a student admitted at Branch A to pay installments at Branch B. Reversals are always accounted to the **original payment's `branchId`**, matching the spec.

---

## 6. Daily Collection Report & Bangladesh Timezone (`Asia/Dhaka`, UTC+6)

- All timestamps (`ReceivedAt`, `ReversedAt`, `CreatedAt`) are stored in PostgreSQL as `timestamptz` (UTC).
- For `GET /branches/{branchId}/collections?date=YYYY-MM-DD`, the calendar day is converted to exact UTC bounds `[date 00:00:00+06:00, date+1 00:00:00+06:00)`.
- `totalCollected` sums all payments whose `receivedAt` falls in that Bangladesh day (even if reversed on a later day, preserving historical daily reports).
- `totalReversed` sums all reversals whose `reversedAt` falls in that Bangladesh day for payments originally belonging to `branchId`.
- `netCollection = totalCollected - totalReversed` gives the exact cash amount the branch must reconcile at day end (including same-day reversals netting to zero).
- Frontend formats every timestamp using `Intl.DateTimeFormat(..., { timeZone: 'Asia/Dhaka' })`, independent of the cashier PC's local OS timezone.

---

## 7. What We Would Change in Production

1. **Authentication & Audit Trail:** Add JWT/OIDC cashier & admin authentication so `cashierUserId`, `admittedByUserId`, and `reversedByUserId` are recorded on every ledger mutation instead of relying solely on a branch dropdown.
2. **EF Core Versioned Migrations:** Replace `EnsureCreated()` with formal EF Core migrations (`dotnet ef migrations`) executed via a CI/CD migration job or init container before rolling out new app instances.
3. **Redis High Availability & Read Replicas:** Use Redis Sentinel/Cluster for HA and route heavy reporting queries (`collections`, `due-report`) to a PostgreSQL read replica.
4. **Observability:** Add OpenTelemetry tracing, Prometheus metrics (payment latency, 422/409 rates, Redis hit ratio), and structured JSON logging.
5. **Idempotency Cleanup Job:** Periodically purge expired `idempotency_records` rows older than 7 days via a background worker.
