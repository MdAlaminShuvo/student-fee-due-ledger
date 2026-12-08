# Student Fee & Due Ledger

Full-stack Student Fee, Gapless Receipting, Reversal, and Daily Collection Ledger built with **.NET 8**, **PostgreSQL**, **Redis**, and **React 18 (TypeScript)**.

---

## Tech Stack

- **Backend:** C# (.NET 8 Web API), Entity Framework Core + Npgsql (`http://localhost:8080`)
- **Database:** PostgreSQL 16 (ACID transactions, row-level `FOR UPDATE` locking, gapless per-branch receipt counters)
- **Cache & Idempotency:** Redis 7 (`StackExchange.Redis`)
- **Frontend:** React 18 + TypeScript + Vite (`http://localhost:5173`)

---

## Project Structure

```text
.
├── backend/
│   ├── Dockerfile
│   ├── StudentFeeLedger.sln
│   ├── src/StudentFeeLedger.Api/
│   │   ├── Contracts/          # Request/Response DTOs
│   │   ├── Controllers/        # REST API Endpoints
│   │   ├── Data/               # EF Core AppDbContext & PostgreSQL schema
│   │   ├── Domain/             # Entities & LedgerMath (rounding, TZ, receipts)
│   │   ├── Middleware/         # Consistent JSON error handling (400/404/409/422)
│   │   └── Services/           # LedgerService & RedisCacheService
│   └── tests/StudentFeeLedger.Tests/
├── frontend/
│   ├── Dockerfile
│   ├── nginx.conf
│   ├── package.json
│   └── src/
│       ├── api/                # Fetch wrapper with env-based base URL & error parsing
│       ├── components/         # Setup, Admission, Student List, Details, Collection & Due Reports
│       └── utils/              # Asia/Dhaka (UTC+6) date/time formatting helpers
├── load-test/
│   └── load_test.js            # Node.js concurrency & stress test script
├── docker-compose.yml
├── DECISIONS.md
├── AI_USAGE.md
└── README.md
```

---

## Running the Application

### Option 1: Docker Compose (Recommended — Starts PostgreSQL, Redis, Backend & Frontend)

```bash
docker compose up --build
```

- **Frontend UI:** http://localhost:5173
- **Backend API:** http://localhost:8080
- **Health Check:** http://localhost:8080/health

To stop and remove volumes:

```bash
docker compose down -v
```

---

### Option 2: Run Manually (Local PostgreSQL & Redis)

#### 1. Start PostgreSQL and Redis (or run only DB + Redis via Docker)

```bash
docker compose up -d postgres redis
```

#### 2. Run Backend (`http://localhost:8080`)

Configure PostgreSQL and Redis via environment variables (PowerShell / Bash):

**Linux/macOS (Bash):**
```bash
cd backend
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=postgres"
export ConnectionStrings__Redis="localhost:6379"
dotnet run --project src/StudentFeeLedger.Api/StudentFeeLedger.Api.csproj
```

**Windows (PowerShell):**
```powershell
cd backend
$env:ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=postgres"
$env:ConnectionStrings__Redis="localhost:6379"
dotnet run --project src/StudentFeeLedger.Api/StudentFeeLedger.Api.csproj
```

> **Supported Environment Variables (Backend):**
> - PostgreSQL: `ConnectionStrings__DefaultConnection`, `POSTGRES_CONNECTION_STRING`, or `DATABASE_URL` (`postgres://...`)
> - Redis: `ConnectionStrings__Redis`, `REDIS_CONNECTION_STRING`, or `REDIS_URL` (`redis://...`)
> - Listen URL: `ASPNETCORE_URLS` (defaults to `http://localhost:8080`)
> - CORS: `CORS_ALLOWED_ORIGINS` (comma-separated origins; defaults to allow all)

Swagger UI is available in Development mode at `http://localhost:8080/swagger`.

#### 3. Run Frontend (`http://localhost:5173`)

```bash
cd frontend
npm install
VITE_API_BASE_URL=http://localhost:8080 npm run dev
```

*(On Windows PowerShell: `$env:VITE_API_BASE_URL="http://localhost:8080"; npm run dev`)*

---

## Running Tests

### Backend Unit & Concurrency Tests

```bash
cd backend
dotnet test StudentFeeLedger.sln --verbosity normal
```

Covers:
- Half-up (`AwayFromZero`) integer discount rounding (`87.5 -> 88`, `86.5 -> 87`) & 2-decimal validation
- Course-wise discount allocation summing exactly to `totalDiscount`
- Course fee snapshot isolation (changing course fee never affects prior admissions)
- Overpayment rejection (`422`) without skipping receipt numbers
- Reversal restoring due, rejecting double reversal (`409`), and never reusing receipt numbers
- Future `receivedAt` rejection
- `Asia/Dhaka` (UTC+6) daily collection windowing & cross-day reversal immutability
- `Idempotency-Key` duplicate protection
- Multi-threaded concurrent payment race testing & gapless receipt sequence verification
- Branch Due Report grouped by program (Bonus)

### Frontend Type-Check & Build

```bash
cd frontend
npm run build
```

---

## Load & Concurrency Test (Bonus)

With the backend running against PostgreSQL + Redis at `http://localhost:8080`, run:

```bash
API_BASE_URL=http://localhost:8080 node load-test/load_test.js
```

What `load-test/load_test.js` verifies:
1. **200 concurrent cached reads** (`GET /branches`, `GET /programs`) measuring Redis throughput & p50/p95 latency.
2. **100 concurrent payments** across 25 students at the same branch — asserts **0 missing numbers and 0 duplicates** in the 10-digit receipt sequence.
3. **20-way overpayment race** against one student's remaining due — asserts **exactly 1 `201 Created` and 19 `422 Unprocessable Entity`**, leaving `due === 0`.
4. **10-way reversal race** on a single payment — asserts **exactly 1 `200 OK` and 9 `409 Conflict`**.

### Observed Results (Local Windows 11, PostgreSQL 16.6 + Redis 5.0.14.1, .NET 8)

```text
📖 Cached Reads (200 reqs): 200/200 OK | Total: 162.1ms | RPS: 1233.9 | p50: 120.96ms | p95: 123.82ms
💳 Concurrent Payments (100 reqs): 100/100 Created | Total: 1808.8ms | RPS: 55.3 | p50: 1395.94ms | p95: 1736.02ms
🧾 Gapless & Unique Receipts Check: ✅ PASS (0 gaps, 0 duplicates)
🔒 Overpayment Concurrency Guard (20 threads): 201 Created=1, 422 Rejected=19, Final Due=0 ✅ PASS
↩️  Reversal Concurrency Guard (10 threads): 200 Reversed=1, 409 Conflict=9 ✅ PASS
```

---

## API Reference

| Method | Path | Description |
|---|---|---|
| `POST` | `/branches` | Create a branch (`{ name, code? }`) |
| `GET` | `/branches` | List all branches (Redis cached) |
| `POST` | `/programs` | Create program with courses (`{ name, courses: [{ name, fee }] }`) |
| `GET` | `/programs` | List all programs with courses & current fees (Redis cached) |
| `PATCH` | `/courses/{courseId}` | Update course fee (`{ fee }`) — affects future admissions only |
| `POST` | `/students` | Admit student (`{ name, mobile, programId, courseIds, discountPercent, branchId? }`) |
| `GET` | `/students?search=` | List all students with payable, paid & due (filterable by name/mobile) |
| `GET` | `/students/{studentId}` | Full student ledger: course breakdown, payments, reversals |
| `POST` | `/students/{studentId}/payments` | Receive payment (`{ branchId, amount, receivedAt? }`, optional `Idempotency-Key`) |
| `POST` | `/payments/{paymentId}/reversal` | Reverse payment (`{ reason }`, optional `Idempotency-Key`) |
| `GET` | `/branches/{branchId}/collections?date=YYYY-MM-DD` | Daily collection & reversal report in `Asia/Dhaka` |
| `GET` | `/branches/{branchId}/due-report` | **(Bonus)** Branch total due grouped by program |
| `GET` | `/health` | Health check for PostgreSQL & Redis connectivity |
