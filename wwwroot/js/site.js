/**
 * DİVAN - Genel Ziyaretçi Arayüzü, Çok Dilli (TR/EN) Geçiş ve Turnstile Yönetimi
 * Sıfır Inline Script | CSP & CSRF Uyumlu
 */
window.DivanTurnstile = (() => {
    const getToken = (scopeEl) => {
        const root = scopeEl || document;
        const input = root.querySelector('input[name="cf-turnstile-response"]');
        return input ? input.value : '';
    };

    const reset = (scopeEl) => {
        if (!window.turnstile) return;
        const root = scopeEl || document;
        const widgets = root.querySelectorAll('.cf-turnstile');
        if (widgets.length) {
            widgets.forEach((w) => {
                try {
                    window.turnstile.reset(w);
                } catch {
                    // widget henüz render edilmemiş olabilir
                }
            });
            return;
        }
        try {
            window.turnstile.reset();
        } catch {
            // yoksay
        }
    };

    const renderIfNeeded = (container) => {
        if (!window.turnstile || !container) return;
        const siteKey = container.dataset.sitekey;
        if (!siteKey || container.childElementCount > 0) return;
        try {
            window.turnstile.render(container, {
                sitekey: siteKey,
                theme: container.dataset.theme || 'dark',
                size: container.dataset.size || 'normal'
            });
        } catch {
            // zaten render edilmiş olabilir
        }
    };

    return { getToken, reset, renderIfNeeded };
})();

document.addEventListener('DOMContentLoaded', () => {
    const langBtn = document.getElementById('divanLangToggleBtn');
    const langForm = document.getElementById('divanLangForm');

    if (langBtn && langForm) {
        langBtn.addEventListener('click', () => {
            langBtn.setAttribute('aria-busy', 'true');
            langForm.submit();
        });
    }
});
