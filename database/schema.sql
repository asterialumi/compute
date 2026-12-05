create table public.jobs (
  id bigint generated always as identity primary key,
  title text not null,
  job_type text not null default 'count_primes',
  job_params text,
  input_range text not null,
  max_file_size_mb numeric(10, 2) check (max_file_size_mb > 0),
  output_format text not null default 'json',
  status text not null default 'open', -- 'open', 'in_progress', 'completed'
  deleted_at timestamptz,               -- soft delete pattern
  archived_at timestamptz,              -- archive lifecycle (Archived view)
  owner_label text,                     -- cosmetic volunteer id (vol-xxxx) of poster
  completed_at timestamptz,             -- set when the last chunk finishes
  restored_at timestamptz,              -- set when an owner restores an archived job
  created_at timestamptz not null default now()
);

create table public.work_chunks (
  id bigint generated always as identity primary key,
  job_id bigint not null references public.jobs(id) on delete cascade,
  chunk_index integer not null check (chunk_index >= 0),
  input_slice text not null,
  status text not null default 'pending', -- 'pending', 'running', 'done'
  result_data text,
  volunteer_label text,
  claimed_at timestamptz,
  completed_at timestamptz,
  created_at timestamptz not null default now()
);

create table public.volunteer_presence (
  volunteer_label text primary key,
  last_seen timestamptz not null default now()
);

-- Habit 1: indexes on columns used for filtering/lookups
create index idx_jobs_status on public.jobs (status);
create index idx_jobs_deleted_at on public.jobs (deleted_at);
create index idx_jobs_archived_at on public.jobs (archived_at);
create index idx_jobs_owner_label on public.jobs (owner_label);
create index idx_jobs_created_at on public.jobs (created_at desc);
create index idx_work_chunks_job_id on public.work_chunks (job_id);
create index idx_work_chunks_job_status on public.work_chunks (job_id, status);
create index idx_volunteer_presence_last_seen on public.volunteer_presence (last_seen);

-- Database stamps last_seen on every insert and update so browser clocks do not matter.
create or replace function public.touch_volunteer_presence()
returns trigger
language plpgsql
as $$
begin
  new.last_seen := now();
  return new;
end;
$$;

create trigger trg_touch_volunteer_presence
before insert or update on public.volunteer_presence
for each row execute function public.touch_volunteer_presence();

-- Derived activity & status view (idle = in_progress with no chunk activity for 300s)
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

-- One-row view with the current online volunteer count (seen within 2 minutes)
create view public.online_volunteers
with (security_invoker = true)
as
select count(*)::int as online_count
from public.volunteer_presence
where last_seen > now() - interval '2 minutes';

grant select on public.online_volunteers to anon, authenticated;

-- Lock 1: table grants for browser anon role (class setup)
grant select, insert, update, delete on public.jobs to anon;
grant select, insert, update, delete on public.work_chunks to anon;
grant select, insert, update on public.volunteer_presence to anon, authenticated;
grant usage, select on all sequences in schema public to anon;

-- Lock 2: Row Level Security (open policies for class milestone)
alter table public.jobs enable row level security;
alter table public.work_chunks enable row level security;
alter table public.volunteer_presence enable row level security;

create policy "jobs_select_all" on public.jobs for select to anon using (true);
create policy "jobs_insert_all" on public.jobs for insert to anon with check (true);
create policy "jobs_update_all" on public.jobs for update to anon using (true) with check (true);
create policy "jobs_delete_all" on public.jobs for delete to anon using (true);

create policy "chunks_select_all" on public.work_chunks for select to anon using (true);
create policy "chunks_insert_all" on public.work_chunks for insert to anon with check (true);
create policy "chunks_update_all" on public.work_chunks for update to anon using (true) with check (true);
create policy "chunks_delete_all" on public.work_chunks for delete to anon using (true);

create policy "anon full access presence"
  on public.volunteer_presence
  for all
  to anon, authenticated
  using (true)
  with check (true);