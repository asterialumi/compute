-- =====================================================================
-- 003_archive_ownership_and_overview.sql
-- Compute: archive lifecycle, cosmetic ownership, activity view.
-- Safe to re-run. Paste into the Supabase SQL Editor and run it there.
-- The app never runs this file.
-- =====================================================================

-- 1) New job columns ---------------------------------------------------
alter table public.jobs
  add column if not exists archived_at  timestamptz null,   -- set = job is in the Archived view
  add column if not exists owner_label  text        null,   -- volunteer id (vol-xxxx) of the browser that posted it
  add column if not exists completed_at timestamptz null,   -- set when the last chunk finishes
  add column if not exists restored_at  timestamptz null;   -- set when an owner restores an archived job

-- 2) Max file size is no longer used by the app.
--    The column stays (a future version may use it) but is now optional.
alter table public.jobs alter column max_file_size_mb drop not null;

-- 3) Backfill completed_at for jobs that are already completed ----------
update public.jobs j
set completed_at = coalesce(
      (select max(c.completed_at) from public.work_chunks c where c.job_id = j.id),
      j.created_at)
where j.status = 'completed'
  and j.completed_at is null;

-- 4) Indexes -----------------------------------------------------------
create index if not exists idx_jobs_archived_at       on public.jobs (archived_at);
create index if not exists idx_jobs_owner_label       on public.jobs (owner_label);
create index if not exists idx_jobs_created_at        on public.jobs (created_at desc);
create index if not exists idx_work_chunks_job_status on public.work_chunks (job_id, status);

-- 5) job_overview: jobs + chunk counts + activity + display_status -------
--    display_status is the status the UI shows. It equals jobs.status,
--    except an 'in_progress' job with no chunk activity for 300 seconds
--    (5 minutes) is shown as 'idle'. Idle is derived, never stored.
--    NOTE: j.* is expanded when the view is created. If you add columns
--    to public.jobs later, re-run this section to refresh the view.
--    If you get "unrecognized parameter security_invoker" (Postgres < 15),
--    delete the "with (security_invoker = true)" line.
drop view if exists public.job_overview;

create view public.job_overview
with (security_invoker = true)
as
select
  j.*,
  a.total_chunks,
  a.done_chunks,
  a.running_chunks,
  a.pending_chunks,
  coalesce(a.last_chunk_activity, j.created_at) as last_activity_at,
  extract(epoch from (now() - coalesce(a.last_chunk_activity, j.created_at)))::int as idle_seconds,
  case
    when j.status = 'in_progress'
     and coalesce(a.last_chunk_activity, j.created_at) < now() - interval '300 seconds'
    then 'idle'
    else j.status
  end as display_status
from public.jobs j
left join lateral (
  select
    count(*)::int                                        as total_chunks,
    (count(*) filter (where c.status = 'done'))::int     as done_chunks,
    (count(*) filter (where c.status = 'running'))::int  as running_chunks,
    (count(*) filter (where c.status = 'pending'))::int  as pending_chunks,
    greatest(max(c.claimed_at), max(c.completed_at))     as last_chunk_activity
  from public.work_chunks c
  where c.job_id = j.id
) a on true;

grant select on public.job_overview to anon, authenticated;

-- 6) Refresh the API schema cache -------------------------------------
notify pgrst, 'reload schema';

-- Quick check (optional):
-- select id, title, status, display_status, total_chunks, done_chunks,
--        idle_seconds, owner_label, archived_at
-- from public.job_overview order by id desc limit 10;
