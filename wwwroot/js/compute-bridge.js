// JS interop bridge for Compute: persistent volunteer label + Web Worker lifecycle.

(function () {
    const LABEL_KEY = "compute_volunteer_label";
    let activeWorker = null;
    let activeReject = null;
    let nextVisibilityId = 1;
    const visibilityHandlers = new Map();

    function randomHex(len) {
        const bytes = new Uint8Array(len);
        crypto.getRandomValues(bytes);
        return Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("").slice(0, len);
    }

    window.computeBridge = {
        isDocumentVisible: function () {
            return document.visibilityState !== "hidden";
        },

        registerVisibilityHandler: function (dotNetRef) {
            const id = nextVisibilityId++;
            const handler = () => {
                const visible = document.visibilityState !== "hidden";
                dotNetRef.invokeMethodAsync("OnVisibilityChanged", visible).catch(() => {});
            };
            document.addEventListener("visibilitychange", handler);
            visibilityHandlers.set(id, handler);
            return id;
        },

        unregisterVisibilityHandler: function (id) {
            const handler = visibilityHandlers.get(id);
            if (handler) {
                document.removeEventListener("visibilitychange", handler);
                visibilityHandlers.delete(id);
            }
        },
        getOrCreateVolunteerLabel: function () {
            try {
                let label = localStorage.getItem(LABEL_KEY);
                if (!label || !/^vol-[0-9a-f]{4,}$/i.test(label)) {
                    label = `vol-${randomHex(4)}`;
                    localStorage.setItem(LABEL_KEY, label);
                }
                return label;
            } catch {
                return `vol-${randomHex(4)}`;
            }
        },

        runChunk: function (jobType, inputSlice, jobParamsJson) {
            this.terminateWorker();

            return new Promise((resolve, reject) => {
                let worker;
                try {
                    worker = new Worker("js/compute-worker.js");
                } catch (err) {
                    reject(new Error(`Failed to start Web Worker: ${err?.message || err}`));
                    return;
                }

                activeWorker = worker;
                activeReject = reject;

                let parsedParams = null;
                if (jobParamsJson) {
                    try {
                        parsedParams = JSON.parse(jobParamsJson);
                    } catch {
                        parsedParams = null;
                    }
                }

                worker.onmessage = (event) => {
                    const data = event.data;
                    cleanup();
                    if (data && data.ok) {
                        resolve(data.result);
                    } else {
                        reject(new Error(data?.error || "Worker failed without an error message."));
                    }
                };

                worker.onerror = (err) => {
                    cleanup();
                    reject(new Error(err?.message || "Web Worker encountered an unexpected error."));
                };

                worker.onmessageerror = () => {
                    cleanup();
                    reject(new Error("Web Worker message deserialization error."));
                };

                function cleanup() {
                    if (activeWorker === worker) {
                        activeWorker = null;
                        activeReject = null;
                    }
                    worker.terminate();
                }

                worker.postMessage({
                    jobType: jobType,
                    inputSlice: inputSlice,
                    jobParams: parsedParams
                });
            });
        },

        terminateWorker: function () {
            if (activeWorker) {
                const worker = activeWorker;
                const reject = activeReject;
                activeWorker = null;
                activeReject = null;
                worker.terminate();
                if (reject) {
                    reject(new Error("WORKER_TERMINATED"));
                }
            }
        },

        verifySha256: async function (seed, nonce, expectedHash, prefix) {
            try {
                const enc = new TextEncoder();
                const msg = enc.encode(`${seed}:${nonce}`);
                const buf = await crypto.subtle.digest("SHA-256", msg);
                const hex = Array.from(new Uint8Array(buf), b => b.toString(16).padStart(2, "0")).join("");
                const hashMatch = hex.toLowerCase() === (expectedHash || "").toLowerCase();
                const prefixMatch = hex.toLowerCase().startsWith((prefix || "").toLowerCase());
                return JSON.stringify({ hex, hashMatch, prefixMatch });
            } catch (err) {
                return JSON.stringify({ error: err instanceof Error ? err.message : String(err) });
            }
        },

        downloadTextFile: function (filename, mimeType, content) {
            const blob = new Blob([content], { type: mimeType || "text/plain;charset=utf-8" });
            const url = URL.createObjectURL(blob);
            const anchor = document.createElement("a");
            anchor.href = url;
            anchor.download = filename;
            document.body.appendChild(anchor);
            anchor.click();
            document.body.removeChild(anchor);
            setTimeout(() => URL.revokeObjectURL(url), 1000);
        },

        animateNumber: function (element, targetValue, prefix, suffix, durationMs) {
            if (!element) return;
            const pfx = prefix || "";
            const sfx = suffix || "";
            const target = Number(targetValue);
            if (!Number.isFinite(target)) return;

            const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
            const prevRaw = element.dataset.animVal;
            const start = prevRaw !== undefined ? Number(prevRaw) : target;

            if (reduced || !Number.isFinite(start) || start === target) {
                element.textContent = pfx + target.toLocaleString("en-US") + sfx;
                element.dataset.animVal = String(target);
                return;
            }

            if (element._animRaf) {
                cancelAnimationFrame(element._animRaf);
                element._animRaf = null;
            }

            const duration = Math.min(Math.max(durationMs || 450, 120), 580);
            const startTime = performance.now();

            const step = (now) => {
                const t = Math.min(1, (now - startTime) / duration);
                const eased = 1 - Math.pow(1 - t, 3);
                const current = Math.round(start + (target - start) * eased);
                element.textContent = pfx + current.toLocaleString("en-US") + sfx;
                if (t < 1) {
                    element._animRaf = requestAnimationFrame(step);
                } else {
                    element._animRaf = null;
                    element.textContent = pfx + target.toLocaleString("en-US") + sfx;
                    element.dataset.animVal = String(target);
                }
            };

            element._animRaf = requestAnimationFrame(step);
        }
    };
})();
