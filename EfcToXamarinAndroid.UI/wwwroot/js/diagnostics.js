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
