/**
 * DİVAN - Dil Öğrenme Kartları (3D Flip & Spaced Repetition)
 */
document.addEventListener('DOMContentLoaded', () => {
    document.getElementById('fcCategory')?.addEventListener('change', (e) => { location.href = e.target.value; });

    const dataEl = document.getElementById('flashcardDeckData');
    if (!dataEl) return;

    let deck = [];
    try {
        deck = JSON.parse(dataEl.dataset.deck || '[]');
    } catch {
        deck = [];
    }
    if (!deck.length) return;

    const isAuth = dataEl.dataset.auth === 'true';
    let idx = 0;
    let isFlipped = false;

    const cardScene = document.getElementById('fcCardScene');
    const cardInner = document.getElementById('fcCardInner');
    const counterEl = document.getElementById('fcCounter');
    const statusEl = document.getElementById('fcStatusBadge');
    const frontMetaEl = document.getElementById('fcFrontMeta');
    const frontTextEl = document.getElementById('fcFrontText');
    const pronEl = document.getElementById('fcPronunciation');
    const backTextEl = document.getElementById('fcBackText');
    const exampleEl = document.getElementById('fcExample');
    const prevBtn = document.getElementById('fcPrevBtn');
    const nextBtn = document.getElementById('fcNextBtn');

    const lblCard = dataEl.dataset.lblCard || 'Kart';
    const lblMastered = dataEl.dataset.lblMastered || 'Öğrenildi';
    const lblHard = dataEl.dataset.lblHard || 'Zorlandım';
    const lblReview = dataEl.dataset.lblReview || 'Tekrar Listesi';
    const lblSaveFailed = dataEl.dataset.lblSaveFailed || 'Kayıt başarısız.';
    const lblConnError = dataEl.dataset.lblConnError || 'Sunucuya bağlanılamadı.';

    const statusLabel = (item) => {
        const s = item.UserStatus;
        if (!item.ReviewCount) return dataEl.dataset.lblNew;
        if (s === 'Mastered') return lblMastered;
        if (s === 'Hard') return lblHard;
        return lblReview;
    };

    const renderCard = () => {
        const item = deck[idx];
        isFlipped = false;
        if (cardInner) cardInner.classList.remove('is-flipped');

        if (counterEl) counterEl.textContent = `${lblCard} ${idx + 1} / ${deck.length}`;
        if (statusEl) statusEl.textContent = statusLabel(item);
        if (frontMetaEl) frontMetaEl.textContent = `${item.FlagIcon || ''} ${item.LanguageName} • ${item.Category}`;
        if (frontTextEl) frontTextEl.textContent = item.FrontWordOrPhrase || '';
        if (pronEl) {
            pronEl.textContent = item.PronunciationHint ? `/${item.PronunciationHint}/` : '';
            pronEl.style.display = item.PronunciationHint ? 'block' : 'none';
        }
        if (backTextEl) backTextEl.textContent = item.BackMeaning || '';
        if (exampleEl) {
            exampleEl.textContent = item.ExampleSentence || '';
            if (item.ExampleTranslation) exampleEl.append(Object.assign(document.createElement('small'), { textContent: item.ExampleTranslation }));
            exampleEl.style.display = item.ExampleSentence ? 'block' : 'none';
        }
    };

    const toggleFlip = () => {
        isFlipped = !isFlipped;
        if (cardInner) cardInner.classList.toggle('is-flipped', isFlipped);
    };

    if (cardScene) {
        cardScene.addEventListener('click', toggleFlip);
        cardScene.addEventListener('keydown', (e) => {
            if (e.key === ' ' || e.key === 'Enter') {
                e.preventDefault();
                toggleFlip();
            }
        });
    }

    // Okunuşu tarayıcının kendi sesi söyler; o dilin sesi yoksa düğme görünmez
    const listenBtn = document.getElementById('fcListen');
    const findVoice = () => window.speechSynthesis?.getVoices().find((v) => v.lang.toLowerCase().startsWith(deck[0].LanguageCode));
    const showListen = () => { if (listenBtn) listenBtn.hidden = !findVoice(); };
    window.speechSynthesis?.addEventListener?.('voiceschanged', showListen);
    showListen();
    listenBtn?.addEventListener('click', () => {
        const item = deck[idx];
        const say = new SpeechSynthesisUtterance(isFlipped && item.ExampleSentence ? item.ExampleSentence : item.FrontWordOrPhrase);
        say.voice = findVoice();
        say.lang = say.voice.lang;
        say.rate = 0.9;
        speechSynthesis.cancel();
        speechSynthesis.speak(say);
    });

    if (prevBtn) {
        prevBtn.addEventListener('click', () => {
            idx = (idx - 1 + deck.length) % deck.length;
            renderCard();
        });
    }

    if (nextBtn) {
        nextBtn.addEventListener('click', () => {
            idx = (idx + 1) % deck.length;
            renderCard();
        });
    }

    document.querySelectorAll('[data-fc-rate]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            if (!isAuth) return;
            const status = btn.dataset.fcRate;
            const current = deck[idx];
            btn.disabled = true;

            const fd = new FormData();
            fd.append('flashcardId', String(current.Id));
            fd.append('status', status);
            fd.append('__RequestVerificationToken', NightsApp.getToken());

            try {
                const resp = await fetch('/Flashcards/Progress', { method: 'POST', body: fd });
                const res = await resp.json();
                if (res.success) {
                    current.UserStatus = res.status;
                    current.ReviewCount = (current.ReviewCount || 0) + 1;
                    NightsApp.notify(res.message, false);
                    idx = (idx + 1) % deck.length;
                    renderCard();
                } else {
                    NightsApp.notify(res.message || lblSaveFailed, true);
                }
            } catch {
                NightsApp.notify(lblConnError, true);
            } finally {
                btn.disabled = false;
            }
        });
    });

    renderCard();
});
