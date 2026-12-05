// Same-origin Web Worker for Compute built-in job types.
// Heavy math runs here off the Blazor UI thread.

function parseSlice(inputSlice) {
    const parts = String(inputSlice).split("..");
    if (parts.length !== 2) {
        throw new Error(`Invalid input_slice format: '${inputSlice}'`);
    }
    const start = Number(parts[0].trim());
    const end = Number(parts[1].trim());
    if (!Number.isSafeInteger(start) || !Number.isSafeInteger(end) || start > end) {
        throw new Error(`Invalid numeric bounds in slice: '${inputSlice}'`);
    }
    return { start, end };
}

function countPrimesSegmented(start, end) {
    if (end < 2) return "0";
    const low = Math.max(2, start);
    if (low > end) return "0";

    const limit = Math.floor(Math.sqrt(end));
    const isSmallPrime = new Uint8Array(limit + 1);
    isSmallPrime.fill(1);
    isSmallPrime[0] = 0;
    isSmallPrime[1] = 0;

    for (let p = 2; p * p <= limit; p++) {
        if (isSmallPrime[p]) {
            for (let m = p * p; m <= limit; m += p) {
                isSmallPrime[m] = 0;
            }
        }
    }

    const basePrimes = [];
    for (let p = 2; p <= limit; p++) {
        if (isSmallPrime[p]) basePrimes.push(p);
    }

    const segmentSize = 32768;
    const isPrimeSeg = new Uint8Array(segmentSize);
    let count = 0;

    for (let segStart = low; segStart <= end; segStart += segmentSize) {
        const segEnd = Math.min(end, segStart + segmentSize - 1);
        const len = segEnd - segStart + 1;
        isPrimeSeg.fill(1, 0, len);

        for (let i = 0; i < basePrimes.length; i++) {
            const p = basePrimes[i];
            let firstMultiple = Math.floor((segStart + p - 1) / p) * p;
            if (firstMultiple < p * p) {
                firstMultiple = p * p;
            }
            for (let m = firstMultiple; m <= segEnd; m += p) {
                isPrimeSeg[m - segStart] = 0;
            }
        }

        for (let i = 0; i < len; i++) {
            if (isPrimeSeg[i]) count++;
        }
    }

    return String(count);
}

function collatzSteps(n) {
    let steps = 0;
    while (n !== 1) {
        n = (n % 2 === 0) ? (n / 2) : (3 * n + 1);
        steps++;
    }
    return steps;
}

function collatzLongest(start, end) {
    if (start < 1) start = 1;
    let bestN = start;
    let bestSteps = collatzSteps(start);
    for (let n = start + 1; n <= end; n++) {
        const s = collatzSteps(n);
        if (s > bestSteps || (s === bestSteps && n < bestN)) {
            bestSteps = s;
            bestN = n;
        }
    }
    return JSON.stringify({ n: bestN, steps: bestSteps });
}

function countNQueensSlice(start, end, n) {
    if (!Number.isSafeInteger(n) || n < 4 || n > 16) {
        throw new Error(`Invalid N-Queens board size: '${n}'`);
    }
    const maxIndex = n * n - 1;
    const low = Math.max(0, start);
    const high = Math.min(maxIndex, end);
    if (low > high) return "0";

    const allCols = (1 << n) - 1;
    function solve(cols, ld, rd) {
        if (cols === allCols) return 1;
        let solutions = 0;
        let avail = allCols & ~(cols | ld | rd);
        while (avail) {
            const bit = avail & -avail;
            avail ^= bit;
            solutions += solve(cols | bit, ((ld | bit) << 1) & allCols, (rd | bit) >>> 1);
        }
        return solutions;
    }

    let total = 0;
    for (let idx = low; idx <= high; idx++) {
        const c0 = Math.floor(idx / n);
        const c1 = idx % n;
        if (c0 === c1 || Math.abs(c0 - c1) === 1) continue;
        const b0 = 1 << c0;
        const b1 = 1 << c1;
        const cols = b0 | b1;
        const ld = (((b0 << 1) | b1) << 1) & allCols;
        const rd = ((b0 >>> 1) | b1) >>> 1;
        total += solve(cols, ld, rd);
    }

    return String(total);
}

const handlers = {
    count_primes: (inputSlice) => {
        const { start, end } = parseSlice(inputSlice);
        return countPrimesSegmented(start, end);
    },
    collatz_longest: (inputSlice) => {
        const { start, end } = parseSlice(inputSlice);
        return collatzLongest(start, end);
    },
    hash_search: async (inputSlice, jobParams) => {
        const { start, end } = parseSlice(inputSlice);
        const seed = (jobParams && jobParams.seed) ? String(jobParams.seed) : "compute";
        const prefix = (jobParams && jobParams.prefix) ? String(jobParams.prefix).toLowerCase() : "0000";
        const enc = new TextEncoder();
        for (let nonce = start; nonce <= end; nonce++) {
            const msg = enc.encode(`${seed}:${nonce}`);
            const buf = await crypto.subtle.digest("SHA-256", msg);
            const hex = Array.from(new Uint8Array(buf), b => b.toString(16).padStart(2, "0")).join("");
            if (hex.startsWith(prefix)) {
                return JSON.stringify({ found: true, nonce, hash: hex });
            }
        }
        return JSON.stringify({ found: false });
    },
    n_queens: (inputSlice, jobParams) => {
        const { start, end } = parseSlice(inputSlice);
        const n = (jobParams && jobParams.n !== undefined) ? Number(jobParams.n) : 12;
        return countNQueensSlice(start, end, n);
    }
};

self.onmessage = async (event) => {
    const { jobType, inputSlice, jobParams } = event.data || {};
    try {
        const handler = handlers[jobType];
        if (!handler) {
            throw new Error(`Unsupported job_type in worker: '${jobType}'`);
        }
        const result = await handler(inputSlice, jobParams);
        self.postMessage({ ok: true, result: String(result) });
    } catch (err) {
        self.postMessage({
            ok: false,
            error: err instanceof Error ? err.message : String(err)
        });
    }
};
