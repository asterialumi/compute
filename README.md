# Compute · Distributed Browser Volunteer Compute

**Compute** is a distributed volunteer compute web application where users post compute-heavy jobs (simulations, rendering, brute-force searches) that exceed a single machine's capacity, and anyone with a browser tab can volunteer/donate spare CPU cycles to process pieces of those jobs and return verified results.

Built for the **Application Development** course milestone at Cebu Institute of Technology – University (CIT-U).

---

## Architecture & Tech Stack

* **Front End**: Blazor WebAssembly (.NET 8) running C# directly in the browser.
* **Styling**: Tailwind CSS v4 standalone CLI with dark-mode surfaces (`#0b0f14`, `#11171e`) and firefly amber accent (`#e5b83a`).
* **Backend & Database**: Supabase (PostgreSQL in Southeast Asia / Singapore region) with automatic Postgrest Data API and Row Level Security (RLS).
* **Client Library**: Official `Supabase` C# SDK registered as a singleton with `AutoConnectRealtime = false`.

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

### 1. Build Styles with Tailwind CLI
```powershell
.\Tools\tailwindcss.exe -i Styles/app.css -o wwwroot/css/app.css --minify
```

### 2. Run the Application
```powershell
dotnet run
```
Then open `http://localhost:5000` or the port displayed in your terminal.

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
