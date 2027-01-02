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

    // Tam yüzey tıklanabilir kart yönlendirmesi (data-card-href — sıfır inline onclick)
    document.addEventListener('click', (e) => {
        const card = e.target.closest('[data-card-href]');
        if (!card) return;

        // Kart içindeki ikincil link, buton veya form kontrollerine tıklandıysa ana yönlendirmeyi tetikleme
        if (e.target.closest('a, button, input, textarea, select, label, form, details')) return;

        // Kullanıcı metin seçiyorsa yönlendirme yapma
        const selection = window.getSelection();
        if (selection && selection.toString().trim().length > 0) return;

        const href = card.getAttribute('data-card-href');
        if (!href) return;

        if (e.ctrlKey || e.metaKey || e.button === 1) {
            window.open(href, '_blank', 'noopener');
        } else {
            window.location.href = href;
        }
    });

    // Ölçeklenebilir Navbar Glassmorphism Dropdown Kontrolü (Tıklama, Escape & Dışa Tıklama)
    const navDropdownToggles = document.querySelectorAll('[data-nav-dropdown-toggle]');
    const closeAllNavDropdowns = (exceptEl = null) => {
        document.querySelectorAll('.divan-nav-dropdown.open').forEach(dd => {
            if (dd === exceptEl) return;
            dd.classList.remove('open');
            const btn = dd.querySelector('[data-nav-dropdown-toggle]');
            if (btn) btn.setAttribute('aria-expanded', 'false');
        });
    };

    navDropdownToggles.forEach(btn => {
        btn.addEventListener('click', (e) => {
            e.preventDefault();
            e.stopPropagation();
            const parent = btn.closest('.divan-nav-dropdown');
            if (!parent) return;
            const willOpen = !parent.classList.contains('open');
            closeAllNavDropdowns(parent);
            parent.classList.toggle('open', willOpen);
            btn.setAttribute('aria-expanded', willOpen ? 'true' : 'false');
        });
    });

    document.addEventListener('click', (e) => {
        if (!e.target.closest('.divan-nav-dropdown')) {
            closeAllNavDropdowns();
        }
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') {
            closeAllNavDropdowns();
        }
    });
});
