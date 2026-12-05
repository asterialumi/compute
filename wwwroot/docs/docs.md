[//]: # (Placeholder docs — rewrite this file directly; the Docs page renders wwwroot/docs/docs.md.)

# Compute Docs

Compute is a small distributed compute playground that runs directly inside your browser. I built it so anyone can post a range-based task, split it into pieces, and let open browser tabs chew through those pieces together without installing anything.

## How it works

1. **You post a job.** On the [Jobs](/jobs) dashboard, you pick one of the built-in job types, set an inclusive `start..end` range, and choose how many chunks to slice it into.
2. **Supabase acts as a shared bulletin board.** The app stores the job and its `work_chunks` in PostgreSQL. The database never runs the math itself.
3. **Volunteers compute in Web Workers.** On [Donate a tab](/volunteer), clicking **Start donating** claims one `pending` chunk at a time using a conditional update so two tabs never double-claim the same slice. The math runs inside a dedicated Web Worker (`compute-worker.js`) so the page stays responsive.
4. **Results combine on Inspect.** Every completed chunk sends its output back, and the Inspect page combines them into either a `PARTIAL` or `FINAL` answer.

## Why there are no accounts

I skipped logins on purpose. Every browser profile generates an anonymous ID like `vol-7f3a` in `localStorage` the first time you open the app. That same ID is used for:

- **Cosmetic ownership** on jobs you post (showing the **you** marker and Archive/Restore/Delete controls on your own jobs).
- **Chunk attribution** so you can see which tab computed which slice.
- **Volunteers online** in the header (each open tab sends a lightweight heartbeat every 30 seconds).

> Keep in mind that `localStorage` IDs are convenience labels, not security. Clearing site data or switching browsers gives you a new ID, and open RLS policies are only meant for class testing.

## Supported job types

| Job type | What it computes | Input range & extra params |
| --- | --- | --- |
| `count_primes` | Counts prime numbers in `[start, end]` with a segmented sieve | `start..end` (e.g. `2..1000000`) |
| `collatz_longest` | Finds the integer with the longest `3n + 1` chain | `start..end` (e.g. `1..1000000`) |
| `hash_search` | Finds the lowest nonce where `SHA-256("{seed}:{nonce}")` matches a hex prefix | `start..end` plus `seed` and `prefix` |
| `n_queens` | Counts valid N-Queens placements on an `N x N` board | Board size `N` (`4..16`, default `12`) |

Ranges accept decimal integers or `0x` hex literals and are normalized before splitting:

```text
2..1000000        # decimal range
0x0..0xfffff      # hex range (normalized to 0..1048575)
```

## Honest limits

- **Fixed algorithms only.** Tabs never run arbitrary user-uploaded code—only the four built-in worker tasks are allowed.
- **Browser speed and secure contexts.** JavaScript + Web Crypto is slower than native C/Rust, and `hash_search` needs `crypto.subtle`, which only exists on `localhost` or `https://`.
- **Two-minute stale recovery.** Pressing **Stop** or leaving the Donate page releases your running chunk right away; if you close a tab mid-chunk, another volunteer can reclaim it after 2 minutes.
- **Trusted totals except hash re-hash.** `hash_search` winners are re-hashed on the main thread for verification, while `count_primes`, `collatz_longest`, and `n_queens` chunk results are trusted as submitted.
