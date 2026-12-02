# Compute · Distributed Browser Volunteer Compute

**Compute** is a distributed volunteer compute web application where users post compute-heavy jobs (simulations, brute-force searches, sequence analysis) that exceed a single machine's capacity, and anyone with a browser tab can volunteer/donate spare CPU cycles to process pieces of those jobs and return verified results.

Built for the **Application Development** course milestone at Cebu Institute of Technology – University (CIT-U).

---

## Architecture & Tech Stack

* **Front End**: Blazor WebAssembly (.NET 8) running C# directly in the browser, paired with a same-origin JavaScript Web Worker for heavy computation.
* **Styling**: Tailwind CSS v4 standalone CLI with dark-mode surfaces (`#0b0f14`, `#11171e`) and firefly amber accent (`#e5b83a`).
* **Backend & Database**: Supabase (PostgreSQL in Southeast Asia / Singapore region) with automatic Postgrest Data API and Row Level Security (RLS).
* **Client Library**: Official `Supabase` C# SDK registered as a singleton with `AutoConnectRealtime = false`.

---

## How It Works

1. **Supabase is a shared bulletin board.** It stores jobs, work chunks, and results, and never performs the math itself.
2. **Posting a job splits the range.** When a poster submits a job, the range (`start..end`) is divided into contiguous decimal slices (`work_chunks.input_slice`) and inserted in a single batch.
3. **Volunteers compute in Web Workers.** On the **Donate a Tab** page, clicking **Start donating** starts an auto-loop: the tab claims one `pending` chunk at a time using a conditional database update, runs the built-in algorithm inside `wwwroot/js/compute-worker.js` so the UI never freezes, submits the result, and claims the next chunk.
4. **Race safety & stale recovery.** If two tabs try to claim the same chunk simultaneously, only one conditional update succeeds; the other retries. If a tab closes mid-chunk, any `running` chunk with `claimed_at` older than 2 minutes can be reclaimed by another volunteer.
5. **Combining results.** The Job Details page loads all chunks in one query and combines completed results in C# (showing `PARTIAL` while running and `FINAL` once all chunks are `done`).

---

## Supported Job Types

Ranges use the `start..end` format (inclusive on both ends). Both decimal integers and `0x` hex literals (case-insensitive, whitespace-tolerant) are accepted; ranges are normalized to decimal before chunking.

### `count_primes`

Counts prime numbers in `[start, end]` using a segmented Sieve of Eratosthenes inside the Web Worker.

* **`input_range`**: `start..end` (e.g. `2..1000000`)
* **`job_params`**: not used (leave empty)
* **Per-chunk result**: plain integer string (count of primes in that slice)
* **Combine**: sum all chunk counts

### `collatz_longest`

Finds the integer in `[start, end]` with the longest Collatz sequence (most steps to reach 1). Ties broken by lowest `n`.

* **`input_range`**: `start..end` (e.g. `1..1000000`)
* **`job_params`**: not used (leave empty)
* **Per-chunk result**: `{"n": 837799, "steps": 524}`
* **Combine**: max `steps` across chunks; on ties, lowest `n`

### `hash_search`

Searches a nonce range for the first value where `SHA-256("{seed}:{nonce}")` starts with a given hex prefix. Uses `crypto.subtle` in the Web Worker.

> **Requires a secure context.** `crypto.subtle` is only available on `localhost` or `https://`. Hash search will **not** work when a volunteer opens the app via a local-network `http://192.168.x.x` URL — they must use `localhost` or a hosted HTTPS deployment.

* **`input_range`**: nonce range to search (e.g. `0..1000000`)
* **`job_params`**: `{"seed": "compute", "prefix": "0000"}`
  * `seed` and `prefix` are loaded once per job, not re-parsed per nonce
* **Per-chunk result**: `{"found": true, "nonce": 123, "hash": "0000..."}` or `{"found": false}`
* **Combine**: lowest winning nonce among all `found=true` chunk results
* **Verification**: the Job Details page re-hashes the winning nonce on the main thread using `crypto.subtle` and displays a **VERIFIED** / **MISMATCH** badge

> **Output Format** and **Max File Size** fields are informational for all built-in types (they carry defaults `json` / `10 MB`). Built-in combiners always store results as JSON strings directly in `work_chunks.result_data`.

---

## Inspect Page & Result Export

The Job Details (Inspect) page presents job progress results-first:

* **Results-First Layout**: Title and actions, metadata strip, the **Result** panel (with a large monospace headline, type-specific supporting context, `PARTIAL` / `FINAL` badge, and compact volunteer/elapsed/chunk counters), **Chunk Field**, and **Work Units Telemetry**.
* **Chunk Field Cells**: Up to 48 chunks render as larger cells displaying both the chunk index and per-chunk result (`count_primes` count, `collatz_longest` steps, `hash_search` `match` or `—`). Above 48 chunks, cells switch to compact index-only tiles with results in tooltips and the Chunk Inspector.
* **Visibility-Aware Live Polling**: Polls every 5 seconds while the browser tab is visible, pauses when hidden, refreshes immediately on return, and highlights changed cells and totals (`Live · updated Ns ago`).
* **Export**: Available for both partial (**Export partial**) and completed (**Export**) jobs in `json`, `csv`, or `plaintext` (`compute-job-{id}-{job_type}.{ext}`), defaulting to the job's output format (`binary` falls back to `json`).
  * `json`: `{ job, result: { status, ... }, stats, chunks: [...] }`
  * `csv`: per-chunk rows (`chunk_index,input_slice,status,volunteer_label,completed_at,result_data`) plus a final `TOTAL` row
  * `plaintext`: summary header followed by per-chunk lines

---

## Design: Fireflies (Restrained & Data-Driven)

The "Firefly" motif represents every volunteer browser tab as a small light illuminating a dark computational field:

* **Chunk Field (Main Visual)**: Each job's workload is split into parallel `work_chunks` displayed on a compact grid of cells ordered by `chunk_index`:
  * `pending` (Unclaimed): Dim neutral cell with subtle border (`border-[#2d3b4e] bg-[#17202a]`).
  * `running` (Active Volunteer Tab): Amber cell with a subtle opacity pulse (`bg-[#e5b83a]/80 firefly-running`).
  * `done` (Result Verified): Solid amber cell (`bg-[#e5b83a] text-[#0b0f14] font-semibold`).
* **Volunteer "Lights On" Count**: The number of currently active volunteers is computed in-memory from distinct `volunteer_label` values on running chunks, displayed with an amber indicator dot.
* **Accessibility**: Respects `prefers-reduced-motion` by disabling CSS animations, and distinguishes cell states through borders and contrast so the UI never relies on color alone.
* **No Clichés**: No mascots, particle canvas effects, multi-color neon gradients, or emojis.

---

## Storage Pattern Rationale: Soft Delete on `jobs`

> **Storage Pattern Rationale (3–5 sentences):**
> We chose the Soft Delete storage pattern for the `jobs` table using the `deleted_at` timestamp column. In distributed volunteer computing, jobs represent shared computational history and reference multiple work chunks processed across different user sessions. Hard deleting a job would cascade or orphan volunteer execution logs, breaking auditability and preventing volunteers from inspecting completed work. By marking records with `deleted_at`, the application cleanly excludes cancelled or archived jobs from active query results while preserving historical telemetry, chunk results, and integrity without data loss.

---

## Fast Habits (Database Performance)

This project strictly adheres to the 3 fast database habits:

1. **Habit 1 · Find Rows Quickly with Indexes**:
   * Indexes defined in [database/schema.sql](database/schema.sql) on `jobs(status)`, `jobs(deleted_at)`, and `work_chunks(job_id)`.
2. **Habit 2 · Fetch Only What You Need**:
   * Filter in the database with `.Where(j => j.DeletedAt == null)` before `.Get()`, ensuring deleted rows never travel over the network.
   * Paginated queries using `.Range(0, 29)` to avoid unbounded payloads.
3. **Habit 3 · One Request, Not Many (No N+1 Queries)**:
   * Chunks for all displayed jobs are fetched in a single batch query (`job_id in (...)`) and grouped in memory, eliminating per-card loops.

---

## Running Locally

**Requires .NET 8 SDK.**

### 1. Database Setup (Supabase)
1. Run [database/schema.sql](database/schema.sql) in the Supabase SQL Editor for a fresh database.
2. If upgrading from the class milestone schema, run [database/migrations/002_job_type_params_and_claimed_at.sql](database/migrations/002_job_type_params_and_claimed_at.sql).
3. Put your Supabase project URL and publishable key (`sb_publishable_...`) in `wwwroot/appsettings.json`.

### 2. Build Styles with Tailwind CLI
```powershell
.\Tools\tailwindcss.exe -i Styles/app.css -o wwwroot/css/app.css --minify
```

### 3. Run the Application
```powershell
dotnet run
```
Then open `http://localhost:5000` or the port displayed in your terminal.

---

## Testing

### `count_primes` — Known-Answer Verification

Verified against `countPrimesSegmented` in `wwwroot/js/compute-worker.js`:

| Range | Primes |
|---|---|
| `2..10000` | **1,229** |
| `2..100000` | **9,592** |
| `2..1000000` | **78,498** |
| `2..10000000` | **664,579** |

**Concurrency & speedup** (measured at 15 chunks, range `2..1000000`):
* 1 volunteer tab: **23.6 s**
* 3 volunteer tabs: **10.2 s**

> **Chunk-size trade-off**: Very high chunk counts (e.g. 200+) become noticeably slower because each chunk requires a database round-trip to claim and submit; the per-chunk overhead begins to dominate over compute time. The default of 15 chunks balances parallelism against DB round-trips.

**Stale chunk recovery**: A chunk hardcoded to `running` with an artificially old `claimed_at` was reclaimed correctly — only after all `pending` chunks were exhausted, confirming that stale reclaim waits until nothing is pending.

**Claim randomization**: The volunteer loop picks randomly among the first few pending chunks (top-3 from the index), so concurrent tabs naturally spread across different slices.

### `collatz_longest` — Known-Answer Verification

Verified with Node.js:

| Range | n | Steps |
|---|---|---|
| `1..100000` | **77,031** | **350** |
| `1..1000000` | **837,799** | **524** |

### `hash_search` — Verification

Post a job with seed `compute`, prefix `0000`, and a nonce range containing the target. The Job Details page re-hashes the winning nonce on the main thread and shows a **VERIFIED** badge (green) or **MISMATCH** (red) next to the SHA-256 hex string. No separate tool is needed.

---

## Known Limitations

* **Anonymous access and open RLS**: Row Level Security policies are set to open (allow all) for class testing. A production deployment would restrict reads/writes to authenticated users.
* **No result verification except hash re-hash**: For `count_primes` and `collatz_longest`, chunk results are accepted as submitted — there is no cross-volunteer redundancy or cryptographic proof. Only `hash_search` performs a main-thread re-verification step.
* **Time-based stale chunk release**: Stale chunks are reclaimed after a fixed 2-minute timeout. If a volunteer tab is merely slow (not closed), it may lose its claim and have its result rejected on submit (the conditional `WHERE volunteer_label = mine` guard prevents duplicate writes).
* **Fixed built-in job types only**: Only `count_primes`, `collatz_longest`, and `hash_search` are supported. Arbitrary user-uploaded programs are out of scope (security risk).
* **Scale limits of plain Supabase and polling**: The job detail page polls every 5 seconds; this does not scale to hundreds of simultaneous volunteers or millions of chunks. A real system would use websocket subscriptions or a job queue.

---

## Milestone Submission Checklist

- [x] `database/schema.sql` saved in the repository with table definitions, indexes, grants, and RLS policies.
- [x] CRUD operations verified: Create job, Read jobs & chunks, Update chunk status & results, Soft Delete jobs.
- [x] Fast habits implemented (filtering in database, capped ranges, no N+1 query loops).
- [x] Double-click protection enabled (`disabled="@isSaving"` / `disabled="@isClaiming"`).
- [x] Storage pattern explanation (3–5 sentences) included in README.
- [x] **Security Hygiene**: Only the publishable key (`sb_publishable_...`) is in `wwwroot/appsettings.json`. No secret keys (`sb_secret_...` / `service_role`) or database passwords exist in code or commits.
- [ ] **Screenshots to include upon submission**:
  1. Live Web App page showing the Firefly Chunk Field and active volunteer tab.
  2. Supabase Dashboard Table Editor showing the `jobs` and `work_chunks` rows.
