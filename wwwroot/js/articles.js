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
