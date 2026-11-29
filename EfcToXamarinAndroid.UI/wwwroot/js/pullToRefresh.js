(() => {
    let detachListeners;

    window.finAi = window.finAi || {};
    window.finAi.isCompactViewport = () => window.matchMedia("(max-width: 600px)").matches;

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
