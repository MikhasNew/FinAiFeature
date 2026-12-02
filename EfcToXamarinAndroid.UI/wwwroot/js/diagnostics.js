window.finAi = window.finAi || {};

window.finAi.copyText = async function (text) {
    if (!text) {
        return;
    }

    if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(text);
        return;
    }

    const area = document.createElement('textarea');
    area.value = text;
    area.style.position = 'fixed';
    area.style.opacity = '0';
    document.body.appendChild(area);
    area.focus();
    area.select();
    try {
        document.execCommand('copy');
    } finally {
        document.body.removeChild(area);
    }
};

window.finAi.pickImages = function (maxCount) {
    return new Promise(resolve => {
        const limit = Math.max(1, Number(maxCount) || 1);
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = 'image/png,image/jpeg,image/webp,image/gif';
        input.multiple = limit > 1;
        input.style.display = 'none';
        document.body.appendChild(input);

        let settled = false;
        const finish = value => {
            if (settled) {
                return;
            }

            settled = true;
            window.removeEventListener('focus', onFocus);
            try {
                input.remove();
            } catch (ignored) {
                // The element may already be gone.
            }
            resolve(value);
        };

        const onFocus = () => {
            // Mobile browsers sometimes do not fire "change" when the dialog is cancelled.
            setTimeout(() => {
                if (!input.files || input.files.length === 0) {
                    finish([]);
                }
            }, 700);
        };

        const readAsBase64 = file => new Promise((resolveRead, rejectRead) => {
            const reader = new FileReader();
            reader.onload = () => {
                const result = String(reader.result || '');
                const comma = result.indexOf(',');
                resolveRead(comma >= 0 ? result.substring(comma + 1) : '');
            };
            reader.onerror = () => rejectRead(reader.error);
            reader.readAsDataURL(file);
        });

        input.addEventListener('cancel', () => finish([]));
        input.addEventListener('change', async () => {
            try {
                const files = Array.from(input.files || []).slice(0, limit);
                const items = [];
                for (const file of files) {
                    const base64 = await readAsBase64(file);
                    items.push({
                        fileName: file.name,
                        contentType: file.type || 'application/octet-stream',
                        base64: base64
                    });
                }
                finish(items);
            } catch (ignored) {
                finish([]);
            }
        });

        window.addEventListener('focus', onFocus, { once: true });
        input.click();
    });
};

window.finAi.registerDiagnosticsBridge = function (dotNetReference) {
    window.__finAiDiagnosticsBridge = dotNetReference;

    if (window.__finAiDiagnosticsInstalled) {
        return;
    }

    window.__finAiDiagnosticsInstalled = true;

    const report = (message, source, line, column, stack) => {
        try {
            const bridge = window.__finAiDiagnosticsBridge;
            if (bridge) {
                bridge.invokeMethodAsync(
                    'ReportJsError',
                    String(message || ''),
                    String(source || ''),
                    Number(line || 0),
                    Number(column || 0),
                    String(stack || ''));
            }
        } catch (ignored) {
            // Diagnostics must never break the page.
        }
    };

    window.addEventListener('error', event => {
        report(
            event.message,
            event.filename,
            event.lineno,
            event.colno,
            event.error && event.error.stack ? event.error.stack : '');
    });

    window.addEventListener('unhandledrejection', event => {
        const reason = event.reason;
        report(
            'Unhandled promise rejection',
            '',
            0,
            0,
            reason && reason.stack ? reason.stack : String(reason || ''));
    });
};

window.finAi.unregisterDiagnosticsBridge = function () {
    window.__finAiDiagnosticsBridge = null;
};
