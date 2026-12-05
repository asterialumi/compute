-- =====================================================================
-- 004_volunteer_presence.sql
-- Compute: "volunteers online" heartbeat table and count view.
-- Run before Phase 5. Safe to re-run. Paste into the Supabase SQL Editor.
--
-- How it works: every open tab upserts its volunteer id every ~30 seconds.
-- A volunteer counts as online if seen in the last 2 minutes. The database
-- sets last_seen itself (trigger), so browser clocks never matter.
-- =====================================================================

create table if not exists public.volunteer_presence (
  volunteer_label text primary key,
  last_seen       timestamptz not null default now()
);

create index if not exists idx_volunteer_presence_last_seen
  on public.volunteer_presence (last_seen);

-- The database stamps last_seen on every insert and update.
create or replace function public.touch_volunteer_presence()
returns trigger
language plpgsql
as $$
begin
  new.last_seen := now();
  return new;
end;
$$;

drop trigger if exists trg_touch_volunteer_presence on public.volunteer_presence;
create trigger trg_touch_volunteer_presence
before insert or update on public.volunteer_presence
for each row execute function public.touch_volunteer_presence();

-- Same open class-testing access as the other tables (no delete from the API).
alter table public.volunteer_presence enable row level security;

drop policy if exists "anon full access presence" on public.volunteer_presence;
create policy "anon full access presence"
  on public.volunteer_presence
  for all
  to anon, authenticated
  using (true)
  with check (true);

grant select, insert, update on public.volunteer_presence to anon, authenticated;

-- One-row view with the current online count.
drop view if exists public.online_volunteers;
create view public.online_volunteers
with (security_invoker = true)
as
select count(*)::int as online_count
from public.volunteer_presence
where last_seen > now() - interval '2 minutes';

grant select on public.online_volunteers to anon, authenticated;

-- Housekeeping: forget volunteers not seen for 7 days.
create or replace function public.cleanup_volunteer_presence()
returns int
language plpgsql
as $$
declare
  n int;
begin
  delete from public.volunteer_presence
   where last_seen < now() - interval '7 days';
  get diagnostics n = row_count;
  return n;
end;
$$;

revoke all on function public.cleanup_volunteer_presence()
  from public, anon, authenticated;

-- Daily at 03:15, only if pg_cron is enabled.
do $$
begin
  if exists (select 1 from pg_extension where extname = 'pg_cron') then
    begin
      perform cron.unschedule('compute-presence-cleanup');
    exception when others then
      null;
    end;
    perform cron.schedule(
      'compute-presence-cleanup',
      '15 3 * * *',
      'select public.cleanup_volunteer_presence();'
    );
    raise notice 'compute-presence-cleanup scheduled (daily).';
  else
    raise notice 'pg_cron is not enabled; presence cleanup not scheduled (optional).';
  end if;
end
$$;

notify pgrst, 'reload schema';

-- Quick check (optional):
-- select * from public.online_volunteers;
