# AI Usage Log

## AI Tools Used

- **Antigravity (Gemini):** Used as a pair-programming assistant for project scaffolding, C#/.NET 8 API structure, React TypeScript UI components, xUnit test authoring, and documentation drafting.

## Where AI Assisted

1. **Scaffolding & Boilerplate:** Generated the initial `.NET 8` solution layout, EF Core entity configurations, DTO records, React TypeScript components, and Docker Compose setup.
2. **Concurrency & Data Integrity Design:** Assisted in structuring the PostgreSQL `FOR UPDATE` student row lock + transactional `UPDATE branch_receipt_counters ... RETURNING` sequence design and Redis catalog/idempotency layer.
3. **Test Coverage:** Drafted xUnit unit/concurrency tests (`LedgerMathTests`, `LedgerServiceTests`) and the Node.js concurrency stress test (`load-test/load_test.js`).

## Mistakes Caught & How They Were Verified

1. **C# Banker's Rounding vs Half-Up Rounding:**
   - *Issue:* Standard `Math.Round(decimal)` in .NET defaults to `MidpointRounding.ToEven`, which rounds `86.5` down to `86` instead of `87` (violating the rule that exact `.5` must round up).
   - *Fix & Verification:* Explicitly enforced `MidpointRounding.AwayFromZero` in `LedgerMath.CalculateTotalDiscount` and verified both `17.5%` (`87.5 -> 88`) and `17.3%` (`86.5 -> 87`) in `LedgerMathTests`.
2. **JavaScript Floating-Point Drift on Discount Preview:**
   - *Issue:* Computing `(totalFee * pct) / 100` in IEEE-754 floating point on the frontend can yield `...4999999999` for some 2-decimal percentages (e.g., `10.05%`).
   - *Fix & Verification:* Switched the React admission live preview to integer basis-points math (`Math.floor((totalFee * pctBasisPoints + 5000) / 10000)`).
3. **Vite TypeScript `ImportMeta.env` Error:**
   - *Issue:* Initial frontend build (`tsc -b`) failed with `TS2339: Property 'env' does not exist on type 'ImportMeta'` because `vite-env.d.ts` was missing.
   - *Fix & Verification:* Added `frontend/src/vite-env.d.ts` (`/// <reference types="vite/client" />`) and re-ran `npm run build` until zero TypeScript/Vite errors remained.
4. **PostgreSQL `SEQUENCE` Gap Risk:**
   - *Issue:* Using a native DB sequence for 10-digit receipt numbers would leave permanent gaps whenever a payment fails validation (`422` overpayment) or rolls back.
   - *Fix & Verification:* Replaced sequence usage with a transactional counter row incremented *after* validation inside the student-locked transaction, verified via `FailedPayment_Overpayment_Returns422_AndDoesNotSkipReceiptNumber` and `ConcurrentPaymentsOnSameStudent_OnlyAllowsPaymentsUpToDue_WithGaplessReceipts` in `dotnet test`.
