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

window.finAi.pickImages = function (maxCount, maxFileBytes) {
    return new Promise((resolve, reject) => {
        const limit = Math.max(1, Number(maxCount) || 1);
        const maxBytes = Number(maxFileBytes) > 0 ? Number(maxFileBytes) : Infinity;
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = 'image/png,image/jpeg,image/webp,image/gif';
        input.multiple = limit > 1;
        input.style.display = 'none';
        document.body.appendChild(input);

        let settled = false;
        let timeoutId = null;
        const cleanup = () => {
            if (timeoutId !== null) {
                clearTimeout(timeoutId);
                timeoutId = null;
            }
            window.removeEventListener('focus', onFocus);
            try {
                input.remove();
            } catch (ignored) {
                // The element may already be gone.
            }
        };
        const finish = value => {
            if (settled) {
                return;
            }

            settled = true;
            cleanup();
            resolve(value);
        };
        const finishWithError = error => {
            if (settled) {
                return;
            }

            settled = true;
            cleanup();
            reject(error);
        };
        // Safety net: never leave the caller hanging on _picking forever.
        timeoutId = setTimeout(() => finish([]), 180000);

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
            const files = Array.from(input.files || []).slice(0, limit);
            const items = [];
            let firstError = null;
            for (const file of files) {
                // Precheck size before FileReader so one oversized file does not
                // discard the valid selections in the same batch.
                if (file.size > maxBytes) {
                    items.push({
                        fileName: file.name,
                        contentType: file.type || 'application/octet-stream',
                        base64: '',
                        error: 'слишком большой файл'
                    });
                    continue;
                }
                try {
                    const base64 = await readAsBase64(file);
                    items.push({
                        fileName: file.name,
                        contentType: file.type || 'application/octet-stream',
                        base64: base64,
                        error: ''
                    });
                } catch (readError) {
                    if (!firstError) firstError = readError;
                    items.push({
                        fileName: file.name,
                        contentType: file.type || 'application/octet-stream',
                        base64: '',
                        error: 'не удалось прочитать файл'
                    });
                }
            }
            // Files were selected but every read failed: surface an error instead
            // of reporting it as a cancellation (empty result).
            const usable = items.filter(item => !item.error);
            if (files.length > 0 && usable.length === 0 && firstError) {
                finishWithError(firstError && firstError.message ? firstError.message : 'Не удалось прочитать выбранные файлы');
                return;
            }
            finish(items);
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
