/**
 * Load & Concurrency Stress Test for Student Fee & Due Ledger API
 * Uses Node.js built-in fetch (Node 18+ / 24).
 *
 * Usage:
 *   API_BASE_URL=http://localhost:8080 node load-test/load_test.js
 */

const BASE_URL = (process.env.API_BASE_URL || 'http://localhost:8080').replace(/\/$/, '');

async function request(method, path, body = null, headers = {}) {
  const start = performance.now();
  const res = await fetch(`${BASE_URL}${path}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      ...headers,
    },
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await res.text();
  let json = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = { raw: text };
  }
  return { status: res.status, data: json, ms: performance.now() - start };
}

function percentile(sorted, p) {
  if (sorted.length === 0) return 0;
  const idx = Math.min(sorted.length - 1, Math.floor((p / 100) * sorted.length));
  return sorted[idx].toFixed(2);
}

async function run() {
  console.log(`\n🚀 Running Load & Concurrency Test against ${BASE_URL}\n`);

  const health = await request('GET', '/health');
  if (health.status !== 200) {
    console.error('❌ Backend health check failed:', health);
    process.exit(1);
  }
  console.log('✅ Health check OK:', health.data);

  const suffix = Date.now().toString().slice(-6);

  // 1. Setup branch, program, and students
  const bRes = await request('POST', '/branches', { name: `LoadBranch-${suffix}` });
  if (bRes.status !== 201) throw new Error(`Create branch failed: ${JSON.stringify(bRes)}`);
  const branch = bRes.data;

  const pRes = await request('POST', '/programs', {
    name: `LoadProgram-${suffix}`,
    courses: [
      { name: 'Frontend', fee: 10000 },
      { name: 'Backend', fee: 12000 },
      { name: 'Database', fee: 8000 },
    ],
  });
  if (pRes.status !== 201) throw new Error(`Create program failed: ${JSON.stringify(pRes)}`);
  const program = pRes.data;
  const courseIds = program.courses.map((c) => c.id);

  // Warm cache
  await request('GET', '/branches');
  await request('GET', '/programs');

  // 2. Concurrent Cached Read Benchmark (200 requests)
  const readStart = performance.now();
  const readResults = await Promise.all(
    Array.from({ length: 200 }, (_, i) =>
      request('GET', i % 2 === 0 ? '/programs' : '/branches')
    )
  );
  const readTotalMs = performance.now() - readStart;
  const readLatencies = readResults.map((r) => r.ms).sort((a, b) => a - b);
  const readOk = readResults.filter((r) => r.status === 200).length;
  console.log(`📖 Cached Reads (200 reqs): ${readOk}/200 OK | Total: ${readTotalMs.toFixed(1)}ms | RPS: ${(200 / (readTotalMs / 1000)).toFixed(1)} | p50: ${percentile(readLatencies, 50)}ms | p95: ${percentile(readLatencies, 95)}ms`);

  // 3. Admit 25 students (each 30,000 BDT payable)
  const students = await Promise.all(
    Array.from({ length: 25 }, (_, i) =>
      request('POST', '/students', {
        name: `LoadStudent-${suffix}-${i}`,
        mobile: `017${suffix}${String(i).padStart(2, '0')}`,
        programId: program.id,
        courseIds,
        discountPercent: 0,
        branchId: branch.id,
      })
    )
  );
  const admitted = students.map((s) => s.data);

  // 4. Concurrent Payment Storm (100 payments across 25 students = 4 installments of 1000 each)
  const payStart = performance.now();
  const payJobs = [];
  for (let round = 0; round < 4; round++) {
    for (const st of admitted) {
      payJobs.push(
        request('POST', `/students/${st.id}/payments`, {
          branchId: branch.id,
          amount: 1000,
        })
      );
    }
  }
  const payResults = await Promise.all(payJobs);
  const payTotalMs = performance.now() - payStart;
  const paySuccess = payResults.filter((r) => r.status === 201);
  const payLatencies = payResults.map((r) => r.ms).sort((a, b) => a - b);

  // Verify gapless sequential receipts for this branch
  const seqNums = paySuccess
    .map((r) => Number(r.data.receiptNumber.slice(3)))
    .sort((a, b) => a - b);
  let gapless = seqNums.length === 100;
  for (let i = 1; i < seqNums.length; i++) {
    if (seqNums[i] !== seqNums[i - 1] + 1) gapless = false;
  }

  console.log(`💳 Concurrent Payments (100 reqs): ${paySuccess.length}/100 Created | Total: ${payTotalMs.toFixed(1)}ms | RPS: ${(100 / (payTotalMs / 1000)).toFixed(1)} | p50: ${percentile(payLatencies, 50)}ms | p95: ${percentile(payLatencies, 95)}ms`);
  console.log(`🧾 Gapless & Unique Receipts Check: ${gapless ? '✅ PASS (0 gaps, 0 duplicates)' : '❌ FAIL'}`);

  // 5. Concurrent Overpayment Race Test (20 concurrent attempts to pay remaining 26,000 due on student[0])
  const raceStudent = admitted[0];
  const raceResults = await Promise.all(
    Array.from({ length: 20 }, () =>
      request('POST', `/students/${raceStudent.id}/payments`, {
        branchId: branch.id,
        amount: 26000,
      })
    )
  );
  const race201 = raceResults.filter((r) => r.status === 201).length;
  const race422 = raceResults.filter((r) => r.status === 422).length;
  const raceDetails = await request('GET', `/students/${raceStudent.id}`);
  console.log(`🔒 Overpayment Concurrency Guard (20 threads): 201 Created=${race201}, 422 Rejected=${race422}, Final Due=${raceDetails.data.due} ${race201 === 1 && race422 === 19 && raceDetails.data.due === 0 ? '✅ PASS' : '❌ FAIL'}`);

  // 6. Concurrent Reversal Race Test (10 threads trying to reverse the same payment)
  const targetPaymentId = paySuccess[0].data.id;
  const revResults = await Promise.all(
    Array.from({ length: 10 }, () =>
      request('POST', `/payments/${targetPaymentId}/reversal`, {
        reason: 'Concurrent reversal load test',
      })
    )
  );
  const rev200 = revResults.filter((r) => r.status === 200).length;
  const rev409 = revResults.filter((r) => r.status === 409).length;
  console.log(`↩️  Reversal Concurrency Guard (10 threads): 200 Reversed=${rev200}, 409 Conflict=${rev409} ${rev200 === 1 && rev409 === 9 ? '✅ PASS' : '❌ FAIL'}\n`);
}

run().catch((err) => {
  console.error('Load test failed:', err);
  process.exit(1);
});
