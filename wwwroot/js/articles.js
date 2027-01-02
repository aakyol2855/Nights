/**
 * DİVAN - Okuma Köşesi (Yazı Boyutu Büyütme / Küçültme)
 */
document.addEventListener('DOMContentLoaded', () => {
    const body = document.getElementById('articleReaderBody');
    if (!body) return;

    const storageKey = 'divan-article-font-rem';
    let currentRem = 1.08;
    try {
        const saved = parseFloat(localStorage.getItem(storageKey) || '1.08');
        if (!Number.isNaN(saved) && saved >= 0.85 && saved <= 1.65) {
            currentRem = saved;
        }
    } catch { /* ignore */ }

    const applyFont = () => {
        body.style.fontSize = `${currentRem.toFixed(2)}rem`;
        try { localStorage.setItem(storageKey, currentRem.toFixed(2)); } catch { /* ignore */ }
    };

    const incBtn = document.getElementById('articleFontIncBtn');
    const decBtn = document.getElementById('articleFontDecBtn');
    const resetBtn = document.getElementById('articleFontResetBtn');

    if (incBtn) incBtn.addEventListener('click', () => { currentRem = Math.min(1.65, currentRem + 0.1); applyFont(); });
    if (decBtn) decBtn.addEventListener('click', () => { currentRem = Math.max(0.85, currentRem - 0.1); applyFont(); });
    if (resetBtn) resetBtn.addEventListener('click', () => { currentRem = 1.08; applyFont(); });

    applyFont();
});

/* Sıralama seçilince liste hemen yenilenir */
document.addEventListener('DOMContentLoaded', () => {
    document.querySelector('[data-auto-submit]')?.addEventListener('change', (e) => e.target.form.requestSubmit());
    document.querySelectorAll('.art-scroll .on').forEach((el) => { el.parentElement.scrollLeft = el.offsetLeft - el.parentElement.offsetLeft - 40; });
});

/* "Faydalı buldum": ikinci tıklama oyu geri alır */
document.addEventListener('DOMContentLoaded', () => {
    const btn = document.getElementById('helpfulBtn');
    if (!btn) return;
    const isEn = (document.documentElement.lang || 'tr').toLowerCase().startsWith('en');
    const error = document.getElementById('helpfulError');
    btn.addEventListener('click', async () => {
        btn.disabled = true;
        error.textContent = '';
        try {
            const resp = await fetch(btn.dataset.url, {
                method: 'POST',
                headers: { Accept: 'application/json', RequestVerificationToken: NightsApp.getToken() }
            });
            const data = await resp.json();
            if (!data.success) throw new Error(data.message);
            document.getElementById('helpfulCount').textContent = data.count;
            btn.setAttribute('aria-pressed', String(data.mine));
        } catch (e) {
            error.textContent = e instanceof SyntaxError || e instanceof TypeError || !e.message
                ? (isEn ? 'Your vote could not be saved right now.' : 'Oyun şu an kaydedilemedi.') : e.message;
        } finally {
            btn.disabled = false;
        }
    });
});
