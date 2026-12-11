(() => {
    let detachListeners;

    window.finAi = window.finAi || {};
    window.finAi.isCompactViewport = () => window.matchMedia("(max-width: 600px)").matches;
    const filterInputSelector = ".filter-drawer-content input, .filter-drawer-content textarea";
    let scrollFocusedFilterField;

    // Only text-like fields can open a soft keyboard. Excludes checkboxes/switches
    // (MudSwitch), radio/file inputs and readonly date-picker inputs.
    const isTextLikeInput = element => {
        if (!element || element.disabled || element.readOnly) return false;
        if (element.tagName === "TEXTAREA") return true;
        if (element.tagName !== "INPUT") return false;
        const type = (element.getAttribute("type") || "text").toLowerCase();
        return ["text", "search", "email", "tel", "url", "password", "number"].includes(type);
    };

    // A spacer is only useful when a soft keyboard is plausible: coarse pointer
    // (touch device) or a visual viewport already shrunk by the keyboard.
    const keyboardPlausiblyPresent = () => {
        if (window.matchMedia?.("(pointer: coarse)").matches) return true;
        const viewport = window.visualViewport;
        return Boolean(viewport && viewport.height < window.innerHeight - 60);
    };

    // Spacer height from the actual visual viewport (keyboard height), recomputed
    // on resize while focused. The fixed 55% guess is only a fallback for engines
    // without visualViewport after a coarse-pointer focus.
    const computeKeyboardSpacer = () => {
        const viewport = window.visualViewport;
        if (viewport) {
            return Math.max(window.innerHeight - viewport.height, 0);
        }
        return Math.max(window.innerHeight * 0.55, 260);
    };

    const updateKeyboardSpacer = fields => {
        const spacer = computeKeyboardSpacer();
        if (spacer > 0) {
            fields.style.setProperty("--filter-drawer-keyboard-spacer", `${spacer}px`);
        } else {
            fields.style.removeProperty("--filter-drawer-keyboard-spacer");
        }
    };

    const clearFilterKeyboardSpacer = () => {
        const activeElement = document.activeElement;
        if (activeElement instanceof Element && activeElement.closest(filterInputSelector)) return;

        document.querySelectorAll(".filter-drawer-fields.filter-drawer-keyboard-focused")
            .forEach(fields => {
                fields.classList.remove("filter-drawer-keyboard-focused");
                fields.style.removeProperty("--filter-drawer-keyboard-spacer");
            });
        scrollFocusedFilterField = null;
    };

    document.addEventListener("focusin", event => {
        const input = event.target instanceof Element
            ? event.target.closest(filterInputSelector)
            : null;
        const fields = input?.closest(".filter-drawer-fields");
        if (!input || !fields) return;
        if (!isTextLikeInput(input)) return;
        if (!keyboardPlausiblyPresent()) return;

        fields.classList.add("filter-drawer-keyboard-focused");
        updateKeyboardSpacer(fields);

        scrollFocusedFilterField = () => {
            if (document.activeElement !== input || !fields.isConnected) return;

            // Keyboard opening/closing animates visualViewport; keep the spacer
            // in sync instead of relying on the initial focus-time estimate.
            updateKeyboardSpacer(fields);

            const scrollDelta = input.getBoundingClientRect().top - fields.getBoundingClientRect().top - 12;
            if (scrollDelta > 4) fields.scrollBy({ top: scrollDelta, behavior: "auto" });
        };

        [0, 100, 250, 500, 800].forEach(delay => {
            window.setTimeout(() => scrollFocusedFilterField?.(), delay);
        });
    }, true);

    document.addEventListener("focusout", () => {
        window.setTimeout(clearFilterKeyboardSpacer, 350);
    }, true);

    window.addEventListener("resize", () => scrollFocusedFilterField?.());
    window.visualViewport?.addEventListener("resize", () => scrollFocusedFilterField?.());
    window.visualViewport?.addEventListener("scroll", () => scrollFocusedFilterField?.());

    window.initTransactionPullToRefresh = (dotNetReference) => {
        detachListeners?.();

        const scrollContainer = document.getElementById("scroll-target");
        const transactionList = scrollContainer?.querySelector(".transaction-list");
        const indicator = document.getElementById("pull-refresh-indicator");
        if (!scrollContainer || !transactionList || !indicator) return;

        let startY = 0;
        let pullDistance = 0;
        let active = false;
        let refreshing = false;

        const reset = (message = "") => {
            active = false;
            pullDistance = 0;
            indicator.dataset.state = "";
            indicator.textContent = message;
            indicator.style.height = "";
            if (!message) indicator.textContent = "";
        };

        const onTouchStart = (event) => {
            if (refreshing || event.touches.length !== 1 ||
                !event.target.closest(".transaction-list")) return;

            const listTop = transactionList.getBoundingClientRect().top;
            if (listTop < -8 || listTop > 24) return;

            startY = event.touches[0].clientY;
            active = true;
        };

        const onTouchMove = (event) => {
            if (!active || refreshing || event.touches.length !== 1) return;

            pullDistance = Math.max(0, event.touches[0].clientY - startY);
            if (pullDistance === 0) {
                reset();
                return;
            }

            event.preventDefault();
            const visibleHeight = Math.min(44, pullDistance * 0.45);
            indicator.style.height = `${visibleHeight}px`;
            indicator.textContent = pullDistance >= 76
                ? "Отпустите, чтобы обновить"
                : "Потяните вниз для обновления";
        };

        const onTouchEnd = () => {
            if (!active) return;

            const shouldRefresh = pullDistance >= 76;
            reset();
            if (!shouldRefresh) return;

            refreshing = true;
            indicator.dataset.state = "refreshing";
            indicator.textContent = "Обновление источников транзакций…";

            dotNetReference.invokeMethodAsync("RefreshTransactionsFromPull")
                .then(() => reset("Источники транзакций обновлены"))
                .catch(() => reset("Не удалось обновить транзакции"))
                .finally(() => {
                    refreshing = false;
                    window.setTimeout(() => reset(), 1800);
                });
        };

        const onTouchCancel = () => reset();
        scrollContainer.addEventListener("touchstart", onTouchStart, { passive: true });
        scrollContainer.addEventListener("touchmove", onTouchMove, { passive: false });
        scrollContainer.addEventListener("touchend", onTouchEnd, { passive: true });
        scrollContainer.addEventListener("touchcancel", onTouchCancel, { passive: true });

        detachListeners = () => {
            scrollContainer.removeEventListener("touchstart", onTouchStart);
            scrollContainer.removeEventListener("touchmove", onTouchMove);
            scrollContainer.removeEventListener("touchend", onTouchEnd);
            scrollContainer.removeEventListener("touchcancel", onTouchCancel);
            reset();
        };
    };

    window.disposeTransactionPullToRefresh = () => {
        detachListeners?.();
        detachListeners = undefined;
    };
})();
