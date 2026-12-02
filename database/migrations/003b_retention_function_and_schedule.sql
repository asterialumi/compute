-- =====================================================================
-- 003b_retention_function_and_schedule.sql
-- Compute: automatic archive and soft-delete of old jobs.
-- Run AFTER 003_archive_ownership_and_overview.sql (it uses job_overview).
-- Safe to re-run.
--
-- Rules (defaults, change them in the function signature below):
--   * completed jobs               -> archived after 14 days
--   * open / in-progress, no chunk
--     activity (and not restored)  -> archived after 7 days
--   * archived jobs                -> soft-deleted (deleted_at) after 30 days
-- Restoring a job (restored_at) restarts its clocks.
-- Nothing is ever hard-deleted; rows stay in the database.
--
-- To use the schedule part, enable pg_cron first:
--   Supabase Dashboard > Database > Extensions > pg_cron > enable.
-- If pg_cron is not enabled, the function is still created and the
-- schedule step prints a notice. Enable it and re-run this file.
-- =====================================================================

create or replace function public.run_job_retention(
  p_completed_after       interval default interval '14 days',
  p_inactive_after        interval default interval '7 days',
  p_archived_delete_after interval default interval '30 days'
)
returns table (archived_completed int, archived_inactive int, deleted_archived int)
language plpgsql
as $$
declare
  n_completed int := 0;
  n_inactive  int := 0;
  n_deleted   int := 0;
begin
  -- 1) Completed jobs -> archive
  update public.jobs j
     set archived_at = now()
   where j.deleted_at is null
     and j.archived_at is null
     and j.status = 'completed'
     and greatest(coalesce(j.completed_at, j.created_at),
                  coalesce(j.restored_at,  j.created_at)) < now() - p_completed_after;
  get diagnostics n_completed = row_count;

  -- 2) Unfinished jobs with no activity -> archive
  update public.jobs j
     set archived_at = now()
    from public.job_overview o
   where o.id = j.id
     and j.deleted_at is null
     and j.archived_at is null
     and j.status in ('open', 'in_progress')
     and greatest(o.last_activity_at,
                  coalesce(j.restored_at, j.created_at)) < now() - p_inactive_after;
  get diagnostics n_inactive = row_count;

  -- 3) Archived jobs -> soft delete (hidden in the app, kept in the database)
  update public.jobs j
     set deleted_at = now()
   where j.deleted_at is null
     and j.archived_at is not null
     and j.archived_at < now() - p_archived_delete_after;
  get diagnostics n_deleted = row_count;

  return query select n_completed, n_inactive, n_deleted;
end;
$$;

-- Only the database owner (SQL Editor / pg_cron) may run it, not the public API.
revoke all on function public.run_job_retention(interval, interval, interval)
  from public, anon, authenticated;

-- Schedule: hourly, only if pg_cron is enabled -------------------------
do $$
begin
  if exists (select 1 from pg_extension where extname = 'pg_cron') then
    begin
      perform cron.unschedule('compute-job-retention');
    exception when others then
      null; -- it was not scheduled yet
    end;
    perform cron.schedule(
      'compute-job-retention',
      '0 * * * *',
      'select public.run_job_retention();'
    );
    raise notice 'compute-job-retention scheduled (hourly).';
  else
    raise notice 'pg_cron is not enabled. Enable it in Database > Extensions, then re-run this file.';
  end if;
end
$$;

-- ---------------------------------------------------------------------
-- DEMO (run by hand, remove the leading dashes first).
-- WARNING: with 1-minute thresholds this archives every completed job
-- older than one minute and soft-deletes anything archived over a minute ago.
--
-- select * from public.run_job_retention(
--   interval '1 minute', interval '1 minute', interval '1 minute');
--
-- To check the schedule:   select jobname, schedule from cron.job;
-- ---------------------------------------------------------------------
