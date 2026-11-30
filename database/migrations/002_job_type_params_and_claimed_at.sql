-- Migration 002: Add job_type and job_params to jobs, claimed_at to work_chunks
alter table public.jobs
  add column if not exists job_type text not null default 'count_primes',
  add column if not exists job_params text null;

alter table public.work_chunks
  add column if not exists claimed_at timestamptz null;
