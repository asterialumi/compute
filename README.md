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
3. **Volunteers compute in Web Workers.** On the **Donate a Tab** page, clicking **Start donating** starts an auto-loop: the tab claims one `pending` chunk at a time from an active (non-archived, non-deleted) job using a conditional database update, runs the built-in algorithm inside `wwwroot/js/compute-worker.js` so the UI never freezes, submits the result, and claims the next chunk.
4. **Race safety, Stop-release & stale recovery.** If two tabs try to claim the same chunk simultaneously, only one conditional update succeeds; the other retries. If a tab loses every attempt, the loop checks `job_overview` and retries a few times after a short random delay, so it only stops when nothing is actually claimable. Pressing **Stop** (or navigating away from Donate) terminates the worker and releases the running chunk back to `pending`; if a tab closes abruptly, any `running` chunk with `claimed_at` older than 2 minutes can be reclaimed by another volunteer.
5. **Combining results.** The Job Details page loads the job header from `job_overview` and all chunks in one query, then combines completed results in C# (showing `PARTIAL` while running and `FINAL` once all chunks are `done`).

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

### `n_queens`

Counts all valid placements of `N` non-attacking queens on an `N x N` chessboard using bitmask backtracking over rows `2..N-1` after fixing rows `0` and `1`.

* **`input_range`**: `0..(N*N - 1)` generated automatically from the board size, where index `i` places row `0` in column `floor(i / N)` and row `1` in column `i mod N` (attacking pairs count `0`)
* **`job_params`**: `{"n": 12}` (board size `4` to `16`, default `12`)
* **Per-chunk result**: plain integer string (number of solutions in that slice)
* **Combine**: sum all chunk counts
* **Inspect comparison**: displays the OEIS A000170 known count for the job's board size (`matches` / `differs` when `FINAL`)

> **Output Format** chooses the default export format (`json`, `csv`, or `plaintext`, changeable when exporting). Built-in combiners store raw chunk outputs directly in `work_chunks.result_data`.

---

## Dashboard

The **Jobs List** dashboard (`/` and `/jobs`, linked as **Jobs List** in the navigation, or **Jobs** on narrow screens) queries `public.job_overview` so card counts, activity timestamps, and `display_status` arrive in a single paged request:

* **Tabs & Ownership**: Switch between **Active** and **Archived** views. Toggle **Only mine** on either tab to filter to jobs matching your browser's `localStorage` volunteer ID; owned cards show a **you** marker.
* **Search & Filters**: Includes a 300 ms debounced title search (`ilike`), job type filter, and state filter (`open`, `in_progress`, `idle`, `completed` via `display_status`), plus **✕**. All filtering happens in PostgreSQL before `.Get()`.
* **Session Filter & Page Memory**: An in-memory singleton (`Services/DashboardStateService.cs`) remembers search text, type filter, state filter, **Only mine**, the **Active**/**Archived** tab, and the current page when navigating away and returning (via Back, back links, or the **Jobs List** nav link); after loading, the restored page is clamped to the current page count, and a full page reload resets it.
* **Pagination**: Displays **12 jobs per page** (`PageSize = 12`) using `.Range(...)` with an exact total count in the same query (`Showing X to Y of N`). Filter changes reset to page 1, and emptying the current page on refresh steps back automatically.
* **Live Updates & Feedback**: Auto-refreshes every 5 seconds via `VisibilityPoller` (pausing when the tab is hidden and refreshing on return) while preserving the current tab, search, filters, and page. Shows skeleton cards on first load only, fades in newly added cards, and flashes cards whose status or chunk counts changed (respecting `prefers-reduced-motion`).
* **Card Grid Layout**: Uses CSS Grid (`repeat(auto-fill, minmax(min(100%, var(--job-card-min)), 1fr))`) inside the `max-w-6xl` container (up to 3 columns on desktop). To revert to a single-column list, change `--job-card-min: 20rem` to `100%` in [Styles/app.css](Styles/app.css) and rebuild CSS.

---

## Post-Job Form

The **Post new job** dialog creates a job stamped with your browser's `owner_label` and splits its range into `work_chunks`:

* **Job Type Picker**: Choose between **Count primes**, **Collatz longest**, **SHA-256 search**, and **N-Queens** cards in a scroll-snap row with an always-visible styled horizontal scrollbar. Switching job types sets the default range/board (`2..1,000,000`, `1..100,000`, `0..1,048,575`, or `N = 12` → `0..143`) and preselects the output format (`plaintext` for primes and N-Queens; `json` for Collatz and SHA-256 search).
* **From / To Range & Presets**: For range-based types, separate **From** and **To** inputs accept decimal integers or `0x` hex literals, format valid bounds with thousands separators on blur, validate `From <= To` and per-type limits live (`50,000,000` max end for primes, `10,000,000` for Collatz, `100,000,000` max nonce span for SHA-256 search), and save normalized `start..end` decimal strings. Preset chips (`10K`, `100K`, `1M`, `10M`) set `From` to the type default and `To` to the preset value (clamped to per-type caps). For `n_queens`, a **Board Size** input (`4`–`16`, default `12`) replaces the From/To inputs with a read-only search space line (`0..(N*N-1)`) and an expected-solutions hint.
* **Chunk Count Slider & Preview Field**: Synced slider and number input (`1`–`500`, default `15`, capped at the range/search-space length) paired with [Components/ChunkPreviewField.razor](Components/ChunkPreviewField.razor): a fixed-height padded preview box that lights the first `N` slots amber (`done` color) and the remaining tier slots dim (`pending` color) across four exact-rectangle (`columns x rows`) tiers (`60`, `120`, `240`, `500`, capped at the slider max), followed by a caption line showing the per-chunk estimate, `10–50` recommendation (or `>200` round-trip hint), and `N of max`.
* **Hash Prefix Difficulty Hint**: For `hash_search`, validates a non-empty seed and `1`–`12` hex characters (`0–9`, `a–f`), shows expected tries (`16^length`) and match probability over the range, and warns when the range is far smaller than expected tries.
* **Output Format**: Choose `plaintext`, `json`, or `csv` at creation time (changeable when exporting).
* **Accessible Dialogs & Toasts**: All dialogs use the shared `ModalDialog` shell (`role="dialog"`, `aria-modal`, focus trap, Esc to close, focus return to opener, backdrop close only when no form input would be lost), and lifecycle/post actions report through polite auto-dismissing toasts.

---

## Inspect Page & Result Export

The Job Details (Inspect) page presents job progress results-first:

* **Results-First Layout**: Title and actions, metadata strip, the **Result** panel (with a large monospace headline, type-specific supporting context, `PARTIAL` / `FINAL` badge, and compact volunteer/elapsed/chunk counters), **Chunk Field**, and **Work Units Telemetry**.
* **Chunk Field Cells**: Up to 48 chunks render as larger cells displaying both the chunk index and per-chunk result (`count_primes` count, `n_queens` solution count, `collatz_longest` steps, `hash_search` `match` or `—`). Above 48 chunks, cells switch to compact index-only tiles with results in tooltips and the Chunk Inspector.
* **Visibility-Aware Live Polling**: Polls every 5 seconds while the browser tab is visible, pauses when hidden, refreshes immediately on return, and highlights changed cells and totals (`Live · updated Ns ago`).
* **Export**: Available for both partial (**Export partial**) and completed (**Export**) jobs in `json`, `csv`, or `plaintext` (`compute-job-{id}-{job_type}.{ext}`), defaulting to the job's saved output format (unsupported legacy values fall back to `json`).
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

## Fonts, Atmosphere & How to Revert

Every decorative element is isolated behind CSS variables, a single component, or small self-contained rules so each can be turned off without touching application logic:

* **UI & data font pairing (`--font-ui`, `--font-data`)**: UI copy uses self-hosted **Figtree** ([wwwroot/fonts/figtree-latin.woff2](wwwroot/fonts/figtree-latin.woff2)), licensed under the **SIL Open Font License 1.1** ([wwwroot/fonts/OFL.txt](wwwroot/fonts/OFL.txt)). Ranges, indices, IDs, counts, badges, timers, and code keep the monospace `--font-data` stack. Both variables and Tailwind's `@theme` font mappings live in [Styles/app.css](Styles/app.css).
  * *Revert:* replace `--font-ui` in `:root` in [Styles/app.css](Styles/app.css) with the commented system sans stack right above it, then rebuild CSS with Tailwind CLI.
* **Ambient firefly layer**: [Components/AmbientFireflies.razor](Components/AmbientFireflies.razor), rendered once in [Layout/MainLayout.razor](Layout/MainLayout.razor), drifts 16 subtle amber dots on narrow screens (`< 640px`) and 30 on wider screens behind page content on **every page (including `/about` and `/volunteer`)**, pauses when the tab is hidden via `computeBridge`, and hides completely under `prefers-reduced-motion: reduce`.
  * *Turn off everywhere:* set `Enabled` to `false` near the top of `@code` in [Components/AmbientFireflies.razor](Components/AmbientFireflies.razor) (or remove `<AmbientFireflies />` from [Layout/MainLayout.razor](Layout/MainLayout.razor)).
  * *Hide on specific pages (e.g. About or Donate):* add routes such as `"about"` or `"volunteer"` to `HiddenOnPaths` in [Components/AmbientFireflies.razor](Components/AmbientFireflies.razor) (currently `Array.Empty<string>()`).
* **Chunk preview field**: [Components/ChunkPreviewField.razor](Components/ChunkPreviewField.razor) renders the decorative square preview under the chunk slider in the Post-Job modal using `.chunk-preview-*` rules in [Styles/app.css](Styles/app.css).
  * *Remove:* delete the `<ChunkPreviewField ... />` call in [Pages/Jobs.razor](Pages/Jobs.razor), delete [Components/ChunkPreviewField.razor](Components/ChunkPreviewField.razor), and remove `.chunk-preview-*` from [Styles/app.css](Styles/app.css).
* **Firefly halo (`--firefly-halo`)**: Controls the tiny soft glow on ambient fireflies, Donate live-field lights, and the loading-screen dot.
  * *Turn off:* set `--firefly-halo: none;` in `:root` in [Styles/app.css](Styles/app.css) and rebuild CSS.
* **Loading-screen orbiting firefly**: Plain CSS inside `#app` in [wwwroot/index.html](wwwroot/index.html); disappears when Blazor mounts and stays static under `prefers-reduced-motion: reduce`.
  * *Revert:* remove the `<style>` block and `.loading-orbit` markup inside `#app` in [wwwroot/index.html](wwwroot/index.html).
* **Button press feedback & short transitions**: 140 ms property transitions and a 1 px `:active` press state on `.btn` in [Styles/app.css](Styles/app.css) (disabled under `prefers-reduced-motion: reduce` and on disabled buttons).
  * *Revert:* remove the `@media (prefers-reduced-motion: no-preference)` `.btn` block and `.btn-secondary:active` / `.btn-danger:active` rules in [Styles/app.css](Styles/app.css) and rebuild CSS.
* **Earlier state animations & dashboard grid**: Live update flashes (`chunk-changed`, `card-enter`, `card-changed`, `result-crossfade`, `live-blink`, `presence-dot-changed`, `presence-count-changed`, `toast-enter`), `firefly-running`, and Donate status animations (`donate-status-pulse`, `donate-orbit`) in [Styles/app.css](Styles/app.css) all disable under `prefers-reduced-motion: reduce`. Set `--job-card-min: 100%;` in `:root` in [Styles/app.css](Styles/app.css) to revert the dashboard grid to one card per row.

---

## Behaviors

* **Volunteer presence (`004`)**: Every open tab upserts its `localStorage` volunteer ID (`volunteer_label`) into `public.volunteer_presence` every 30 seconds, **including while the tab is hidden**, so a volunteer donating in a background tab stays online (browsers may throttle hidden-tab timers to about once a minute, which is still inside the 2-minute window). A database trigger stamps `last_seen` server-side so browser clocks never matter; unseen rows are cleaned up after 7 days by `pg_cron`. The header shows **N online** in a bordered pill, read from `public.online_volunteers` (`online_count` for IDs seen within the last 2 minutes) every 10 seconds through `VisibilityPoller`; this read pauses when the tab is hidden and refreshes on return. Because presence uses `localStorage`, multiple tabs in one browser profile count as 1 volunteer, while separate profiles or incognito windows count separately.
* **Donate a Tab live field**: The **Donate a Tab** page (`/volunteer`, shown as **Donate** on narrow screens) polls `public.job_overview` every 5 seconds via `VisibilityPoller` while idle, claiming or computing (it pauses only while the tab is hidden). A caption under the field shows `"N chunks waiting across M jobs"`, and up to 30 seeded amber lights (one per pending chunk, kept apart, excluding archived, deleted, and unsupported jobs) fill a dot-grid field. A 72 px status circle shows what this tab is doing: a static gray dot when idle, an amber dot with a repeating radar pulse while claiming, and an amber dot with a firefly orbiting inside the ring (with clear space to both the ring and center dot) while a chunk computes (pulse is off and the inner-orbit firefly sits static at the top under `prefers-reduced-motion`). Status updates and errors appear via `ToastService`.
* **About page (`/about`)**: Listed as **About** in the header navigation (with `/docs` kept as a route alias). Fetches [wwwroot/docs/about.md](wwwroot/docs/about.md) and renders it with **Markdig** (`UseAdvancedExtensions().DisableHtml()`) in a reading-first ~70ch layout with raw HTML disabled and no animations.
* **Idle status (`display_status = 'idle'`)**: Stored statuses in `jobs` remain `open`, `in_progress`, and `completed`. The `public.job_overview` view derives `idle` when an `in_progress` job has had no chunk claim or completion activity for 300 seconds (5 minutes). Idle jobs stay claimable by volunteers and display a dim badge plus an inactivity note on Inspect.
* **Archive & Delete lifecycle**: Archiving (`archived_at`) moves a job from **Active** to the **Archived** tab and stops volunteers from claiming new chunks, while keeping results readable and exportable for everyone. Owners can archive `open`, `idle`, or `completed` jobs, but active `in_progress` jobs are blocked (re-checked against a fresh `job_overview` row right before updating). From **Archived**, owners can **Restore** (clearing `archived_at`, stamping `restored_at`, keeping the stored status, and resetting retention clocks) or **Delete** (soft delete via `deleted_at`, hiding the job in the app while keeping rows in PostgreSQL).
* **Stop releases the running chunk**: Clicking **Stop** on the Donate page terminates the Web Worker and conditionally resets the claimed chunk back to `pending` (`volunteer_label` and `claimed_at` cleared). Navigating away from Donate inside the app runs the same best-effort release; closing the browser tab falls back to the 2-minute stale-claim rule.
* **Automatic retention (`003b`)**: Completed jobs auto-archive after **14 days**, unfinished inactive jobs auto-archive after **7 days**, and archived jobs soft-delete after **30 days** (restoring restarts the clocks). The `run_job_retention` function and hourly `pg_cron` schedule live only in [database/migrations/003b_retention_function_and_schedule.sql](database/migrations/003b_retention_function_and_schedule.sql), not in [database/schema.sql](database/schema.sql).
* **Cosmetic ownership**: New jobs stamp `owner_label` with the browser's `localStorage` volunteer ID (`vol-xxxx`). Only the matching browser sees Archive, Restore, and Delete buttons; older jobs without an owner have no management controls.

---

## Storage Pattern Rationale: Archive & Soft Delete on `jobs`

> **Storage Pattern Rationale (4 sentences):**
> We pair an **Archive** stage (`archived_at`) with **Soft Delete** (`deleted_at`) on `jobs` rather than hard-deleting records. Because distributed jobs split into shared `work_chunks` across many volunteer sessions, hard deletion would orphan or destroy execution telemetry and break auditability. Archiving via `archived_at` moves completed or inactive jobs out of the active queue and stops new claims while keeping results readable, exportable, and restorable. Soft deleting via `deleted_at` (allowed only from Archived or after 30 days of retention) hides obsolete jobs from the app completely while preserving historical data and foreign-key integrity in PostgreSQL.

---

## Fast Habits (Database Performance)

This project strictly adheres to the 3 fast database habits:

1. **Habit 1 · Find Rows Quickly with Indexes**:
   * Indexes defined in [database/schema.sql](database/schema.sql) on `jobs(status)`, `jobs(deleted_at)`, `jobs(archived_at)`, `jobs(owner_label)`, `jobs(created_at desc)`, `work_chunks(job_id)`, and `work_chunks(job_id, status)`.
2. **Habit 2 · Fetch Only What You Need**:
   * Filter in the database with `.Where(j => j.DeletedAt == null && j.ArchivedAt == null)` (or `ArchivedAt != null` on Archived) before `.Get()`, ensuring hidden rows never travel over the network.
   * Paginated queries using `.Range(...)` (`12` jobs per page on the dashboard, `0..499` on Inspect) to avoid unbounded payloads.
3. **Habit 3 · One Request, Not Many (No N+1 Queries)**:
   * The dashboard queries `public.job_overview` directly so chunk counts, activity timestamps, and `display_status` arrive in a single request instead of per-card chunk queries.

---

## Running Locally

**Requires .NET 8 SDK.**

### 1. Database Setup (Supabase)
1. Run [database/schema.sql](database/schema.sql) in the Supabase SQL Editor for a fresh database (tables, indexes, RLS policies, `job_overview` view, and `volunteer_presence` / `online_volunteers`).
2. If upgrading from an earlier schema, run migrations in order: [002_job_type_params_and_claimed_at.sql](database/migrations/002_job_type_params_and_claimed_at.sql), [003_archive_ownership_and_overview.sql](database/migrations/003_archive_ownership_and_overview.sql), [003b_retention_function_and_schedule.sql](database/migrations/003b_retention_function_and_schedule.sql), and [004_volunteer_presence.sql](database/migrations/004_volunteer_presence.sql).
3. Put your Supabase project URL and publishable key (`sb_publishable_...`) in `wwwroot/appsettings.json`.
   > Note: the `run_job_retention` function and its hourly `pg_cron` schedule live only in `003b_retention_function_and_schedule.sql` (enable the `pg_cron` extension in Supabase before running it).

### 2. Build Styles with Tailwind CLI
```powershell
.\Tools\tailwindcss.exe -i Styles/app.css -o wwwroot/css/app.css --minify
```

### 3. Run the Application
```powershell
dotnet run
```
Then open `http://localhost:5000` or the port displayed in your terminal.

> **Development note (worker cache-busting):** `wwwroot/js/compute-bridge.js` (the Web Worker URL) and `wwwroot/index.html` (the bridge `<script>` tag) carry a manual `?v=` query parameter. Update `?v=` in both places whenever `wwwroot/js/compute-worker.js` or `wwwroot/js/compute-bridge.js` changes so browsers do not keep serving a cached worker, and hard-refresh (`Ctrl+Shift+R`) after JS changes.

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

### `n_queens` — Known-Answer Verification

Verified with Node.js against `countNQueensSlice` in `wwwroot/js/compute-worker.js` (OEIS A000170):

| Board Size (`N`) | Solutions |
|---|---|
| `8` (`8 x 8`) | **92** |
| `10` (`10 x 10`) | **724** |
| `12` (`12 x 12`) | **14,200** |
| `13` (`13 x 13`) | **73,712** |

---

## Known Limitations

* **Anonymous access and open RLS**: Row Level Security policies are set to open (allow all) for class testing. A production deployment would restrict reads/writes to authenticated users.
* **Cosmetic ownership only (not security)**: Job ownership (`owner_label`) uses the browser's `localStorage` volunteer ID (`vol-xxxx`). Because the publishable anon key and open RLS allow anyone to call the Supabase API directly, and clearing browser storage or switching browsers changes the ID, ownership is strictly a UI convenience rather than access control.
* **No result verification except hash re-hash**: For `count_primes`, `collatz_longest`, and `n_queens`, chunk results are accepted as submitted — there is no cross-volunteer redundancy or cryptographic proof (Inspect shows the OEIS A000170 known count next to `n_queens` totals for comparison). Only `hash_search` performs a main-thread re-verification step.
* **Time-based stale chunk release**: Stale chunks are reclaimed after a fixed 2-minute timeout. If a volunteer tab is merely slow (not closed), it may lose its claim and have its result rejected on submit (the conditional `WHERE volunteer_label = mine` guard prevents duplicate writes). Note that `n_queens` chunks cost unevenly because different first-two-row placements have different search tree sizes (edge columns take longer).
* **Fixed built-in job types only**: Only `count_primes`, `collatz_longest`, `hash_search`, and `n_queens` are supported. Arbitrary user-uploaded programs are out of scope (security risk).
* **Scale limits of plain Supabase and polling**: The dashboard, job detail, and Donate pages poll every 5 seconds, and header presence polls every 10 seconds with a 30-second heartbeat; this does not scale to hundreds of simultaneous volunteers or millions of chunks. A real system would use websocket subscriptions or a job queue.

---

## Milestone Submission Checklist

- [x] `database/schema.sql` saved in the repository with table definitions, indexes, grants, and RLS policies.
- [x] CRUD operations verified: Create job, Read jobs & chunks, Update chunk status & results, Archive, Restore, and Soft Delete jobs.
- [x] Fast habits implemented (filtering in database, capped ranges, no N+1 query loops).
- [x] Double-click protection enabled (`disabled="@isSaving"` / `disabled="@isClaiming"`).
- [x] Storage pattern explanation (3–5 sentences) included in README.
- [x] **Security Hygiene**: Only the publishable key (`sb_publishable_...`) is in `wwwroot/appsettings.json`. No secret keys (`sb_secret_...` / `service_role`) or database passwords exist in code or commits.
- [ ] **Screenshots to include upon submission**:
  1. Live Web App page showing the Firefly Chunk Field and active volunteer tab.
  2. Supabase Dashboard Table Editor showing the `jobs` and `work_chunks` rows.
