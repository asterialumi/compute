// JS interop bridge for Compute: persistent volunteer label + Web Worker lifecycle.

(function () {
    const LABEL_KEY = "compute_volunteer_label";
    let activeWorker = null;
    let activeReject = null;
    let nextVisibilityId = 1;
    const visibilityHandlers = new Map();
    let nextDialogId = 1;
    const dialogStack = [];
    let dialogKeydownAttached = false;

    function getFocusableElements(container) {
        if (!container) return [];
        const selector = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
        return Array.from(container.querySelectorAll(selector)).filter((el) => {
            if (el.getClientRects().length === 0) return false;
            return window.getComputedStyle(el).visibility !== "hidden";
        });
    }

    function handleDialogKeydown(e) {
        if (dialogStack.length === 0) return;
        const top = dialogStack[dialogStack.length - 1];
        if (!top || !top.panel) return;

        if (e.key === "Escape") {
            e.preventDefault();
            e.stopPropagation();
            top.dotNetRef.invokeMethodAsync("HandleEscapeKey").catch(() => {});
            return;
        }

        if (e.key === "ArrowLeft" || e.key === "ArrowRight" || e.key === "ArrowUp" || e.key === "ArrowDown") {
            if (e.target instanceof Element && e.target.closest('[role="radiogroup"]')) {
                e.preventDefault();
            }
            return;
        }

        if (e.key === "Tab") {
            const focusables = getFocusableElements(top.panel);
            if (focusables.length === 0) {
                e.preventDefault();
                top.panel.focus();
                return;
            }

            const first = focusables[0];
            const last = focusables[focusables.length - 1];
            const active = document.activeElement;

            if (e.shiftKey) {
                if (!top.panel.contains(active) || active === first || active === top.panel) {
                    e.preventDefault();
                    last.focus();
                }
            } else {
                if (!top.panel.contains(active) || active === last) {
                    e.preventDefault();
                    first.focus();
                }
            }
        }
    }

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
                    worker = new Worker("js/compute-worker.js?v=20261206");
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
        },

        openDialog: function (panel, dotNetRef) {
            const id = nextDialogId++;
            const previousFocus = document.activeElement instanceof HTMLElement ? document.activeElement : null;
            const body = panel ? panel.querySelector("[data-dialog-body]") : null;
            const onBodyFocusIn = (e) => {
                const target = e.target;
                if (target instanceof HTMLElement && target !== body && typeof target.scrollIntoView === "function") {
                    target.scrollIntoView({ behavior: "auto", block: "nearest", inline: "nearest" });
                }
            };
            if (body) {
                body.addEventListener("focusin", onBodyFocusIn);
            }
            dialogStack.push({ id, panel, dotNetRef, previousFocus, body, onBodyFocusIn });

            if (!dialogKeydownAttached) {
                document.addEventListener("keydown", handleDialogKeydown, true);
                dialogKeydownAttached = true;
            }

            requestAnimationFrame(() => {
                if (!panel || !document.contains(panel)) return;
                const explicit = panel.querySelector("[data-dialog-initial]");
                if (explicit && typeof explicit.focus === "function" && !explicit.disabled) {
                    explicit.focus();
                    return;
                }
                const body = panel.querySelector("[data-dialog-body]");
                const bodyFocusables = getFocusableElements(body);
                if (bodyFocusables.length > 0) {
                    bodyFocusables[0].focus();
                    return;
                }
                const allFocusables = getFocusableElements(panel);
                if (allFocusables.length > 0) {
                    allFocusables[0].focus();
                } else {
                    panel.focus();
                }
            });

            return id;
        },

        closeDialog: function (id) {
            const idx = dialogStack.findIndex((d) => d.id === id);
            if (idx === -1) return;
            const [entry] = dialogStack.splice(idx, 1);

            if (entry?.body && entry?.onBodyFocusIn) {
                entry.body.removeEventListener("focusin", entry.onBodyFocusIn);
            }

            if (dialogStack.length === 0 && dialogKeydownAttached) {
                document.removeEventListener("keydown", handleDialogKeydown, true);
                dialogKeydownAttached = false;
            }

            const prev = entry?.previousFocus;
            if (prev && typeof prev.focus === "function") {
                requestAnimationFrame(() => {
                    if (document.contains(prev)) {
                        prev.focus();
                    }
                });
            }
        },

        focusElement: function (element, scrollIntoView) {
            if (!element || typeof element.focus !== "function") return;
            element.focus({ preventScroll: true });
            if (scrollIntoView && typeof element.scrollIntoView === "function") {
                element.scrollIntoView({ behavior: "auto", inline: "nearest", block: "nearest" });
            }
        },

        scrollIntoViewNearest: function (element) {
            if (!element || typeof element.scrollIntoView !== "function") return;
            element.scrollIntoView({ behavior: "auto", inline: "nearest", block: "nearest" });
        }
    };
})();
