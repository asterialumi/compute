create table public.jobs (
  id bigint generated always as identity primary key,
  title text not null,
  job_type text not null default 'count_primes',
  job_params text,
  input_range text not null,
  max_file_size_mb numeric(10, 2) not null default 10 check (max_file_size_mb > 0),
  output_format text not null default 'json',
  status text not null default 'open', -- 'open', 'in_progress', 'completed'
  deleted_at timestamptz,               -- soft delete pattern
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

-- Habit 1: indexes on columns used for filtering/lookups
create index idx_jobs_status on public.jobs (status);
create index idx_jobs_deleted_at on public.jobs (deleted_at);
create index idx_work_chunks_job_id on public.work_chunks (job_id);

-- Lock 1: table grants for browser anon role (class setup)
grant select, insert, update, delete on public.jobs to anon;
grant select, insert, update, delete on public.work_chunks to anon;
grant usage, select on all sequences in schema public to anon;

-- Lock 2: Row Level Security (open policies for class milestone)
alter table public.jobs enable row level security;
alter table public.work_chunks enable row level security;

create policy "jobs_select_all" on public.jobs for select to anon using (true);
create policy "jobs_insert_all" on public.jobs for insert to anon with check (true);
create policy "jobs_update_all" on public.jobs for update to anon using (true) with check (true);
create policy "jobs_delete_all" on public.jobs for delete to anon using (true);

create policy "chunks_select_all" on public.work_chunks for select to anon using (true);
create policy "chunks_insert_all" on public.work_chunks for insert to anon with check (true);
create policy "chunks_update_all" on public.work_chunks for update to anon using (true) with check (true);
create policy "chunks_delete_all" on public.work_chunks for delete to anon using (true);