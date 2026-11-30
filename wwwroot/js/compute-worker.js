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
