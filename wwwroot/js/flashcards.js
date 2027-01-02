/**
 * DİVAN - Dil Öğrenme Kartları (3D Flip & Spaced Repetition)
 */
document.addEventListener('DOMContentLoaded', () => {
    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);
    document.getElementById('fcCategory')?.addEventListener('change', (e) => { location.href = e.target.value; });

    // Okunuşu tarayıcının kendi sesi söyler; o dilin sesi yoksa düğmeler görünmez
    const findVoice = (lang) => window.speechSynthesis?.getVoices().find((v) => v.lang.toLowerCase().startsWith(lang));
    const speak = (text, lang) => {
        const voice = findVoice(lang);
        if (!voice) return;
        const say = new SpeechSynthesisUtterance(text);
        say.voice = voice;
        say.lang = voice.lang;
        say.rate = 0.9;
        speechSynthesis.cancel();
        speechSynthesis.speak(say);
    };
    const onVoices = (show) => {
        window.speechSynthesis?.addEventListener?.('voiceschanged', show);
        show();
    };
    const post = async (url, fields) => {
        const fd = new FormData();
        for (const [key, value] of Object.entries(fields)) fd.append(key, String(value));
        fd.append('__RequestVerificationToken', NightsApp.getToken());
        const response = await fetch(url, { method: 'POST', body: fd });
        if (!response.ok || response.redirected) throw new Error(String(response.status));
        return response.json();
    };

    // ---- sınav ve test formu: boş soru varsa bir kez uyarır, çift gönderimi önler
    document.querySelectorAll('form[data-fc-form]').forEach((form) => {
        const warning = form.querySelector('[data-fc-blank]'), submit = form.querySelector('button[type="submit"]');
        let warned = false;
        form.addEventListener('keydown', (e) => {
            if (e.key !== 'Enter' || e.target.type !== 'text') return;
            e.preventDefault();
            const inputs = [...form.querySelectorAll('input[type="text"]')];
            (inputs[inputs.indexOf(e.target) + 1] || submit).focus();
        });
        form.addEventListener('submit', (e) => {
            const blank = [...form.querySelectorAll('fieldset')].filter((f) => !f.querySelector(':checked') && !f.querySelector('input[type="text"]')?.value.trim());
            if (blank.length && !warned) {
                e.preventDefault();
                warned = true;
                warning.textContent = T(`${blank.length} soru boş. Yine de bitirmek için düğmeye tekrar bas.`, `Questions left blank: ${blank.length}. Press the button again to finish anyway.`);
                warning.hidden = false;
                return;
            }
            submit.disabled = true;
        });
        addEventListener('pageshow', () => { submit.disabled = false; });
    });

    // ---- test sonucu
    const sayButtons = [...document.querySelectorAll('[data-fc-say]')];
    if (sayButtons.length) onVoices(() => sayButtons.forEach((b) => { b.hidden = !findVoice(b.dataset.lang); }));
    sayButtons.forEach((b) => b.addEventListener('click', () => speak(b.dataset.fcSay, b.dataset.lang)));
    document.querySelectorAll('[data-fc-accept]').forEach((b) => b.addEventListener('click', async () => {
        b.disabled = true;
        try {
            if (!(await post('/dil-kartlari/test/dogru-say', { flashcardId: b.dataset.fcAccept })).success) throw new Error();
            const level = b.dataset.level, score = document.querySelector(`[data-level-score="${level}"]`), total = document.getElementById('fcTotal');
            score.textContent = Number(score.textContent) + 1;
            total.textContent = Number(total.textContent) + 1;
            document.querySelector(`progress[data-level="${level}"]`).value += 1;
            b.textContent = T('Doğru sayıldı', 'Counted as right');
        } catch {
            b.disabled = false;
            NightsApp.notify(T('Değiştirilemedi. Sayfayı yenilemeden biraz sonra tekrar dene.', 'Could not change it. Try again in a moment.'), true);
        }
    }));
    document.getElementById('fcReplay')?.addEventListener('click', () => {
        const box = document.getElementById('fcReplayBox');
        box.hidden = false;
        box.scrollIntoView({ block: 'start' });
        document.getElementById('fcAnswer').focus({ preventScroll: true });
    });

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
    let peeked = false;     // cevap yazılmadan önce kartın arkası görüldü
    let answered = false;
    let reverse = false;    // Türkçesi gösterilir, yabancı karşılığı sorulur
    try { reverse = localStorage.getItem('fc-yon') === 'ters'; } catch { /* saklama kapalı */ }
    let showListen = () => {};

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

    const backHeaderEl = document.getElementById('fcBackHeader'), meaningHeader = backHeaderEl?.textContent;
    const form = document.getElementById('fcAnswerForm'), answerEl = document.getElementById('fcAnswer'), answerLabel = document.getElementById('fcAnswerLabel');
    const checkBtn = document.getElementById('fcCheck'), verdictEl = document.getElementById('fcVerdict');
    const acceptBtn = document.getElementById('fcAccept'), directionBtn = document.getElementById('fcDirection');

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

    const resetAnswer = (item) => {
        answerEl.value = '';
        answerEl.readOnly = false;
        answerEl.lang = reverse ? item.LanguageCode : 'tr';
        verdictEl.hidden = acceptBtn.hidden = true;
        checkBtn.textContent = T('Kontrol et', 'Check');
        answerLabel.textContent = reverse ? T(`${item.LanguageName} karşılığını yaz`, `Type it in ${item.LanguageName}`) : T('Türkçesini yaz', 'Type the Turkish meaning');
        directionBtn.textContent = reverse
            ? T(`Yönü değiştir: ${item.LanguageName} → Türkçe`, `Switch to ${item.LanguageName} → Turkish`)
            : T(`Yönü değiştir: Türkçe → ${item.LanguageName}`, `Switch to Turkish → ${item.LanguageName}`);
    };

    const move = (step) => {
        idx = (idx + step + deck.length) % deck.length;
        renderCard();
    };

    const save = async (item, status) => {
        const res = await post('/Flashcards/Progress', { flashcardId: item.Id, status });
        if (!res.success) throw new Error(res.message || lblSaveFailed);
        item.UserStatus = res.status;
        item.ReviewCount = (item.ReviewCount || 0) + 1;
        return res;
    };

    const renderCard = () => {
        const item = deck[idx];
        isFlipped = peeked = answered = false;
        if (cardInner) cardInner.classList.remove('is-flipped');

        if (counterEl) counterEl.textContent = `${lblCard} ${idx + 1} / ${deck.length}`;
        if (statusEl) statusEl.textContent = statusLabel(item);
        if (frontMetaEl) frontMetaEl.textContent = `${item.FlagIcon || ''} ${item.LanguageName} • ${item.Level} • ${item.Category}`;
        if (frontTextEl) frontTextEl.textContent = (reverse ? item.BackMeaning : item.FrontWordOrPhrase) || '';
        if (pronEl) {
            pronEl.textContent = item.PronunciationHint ? `/${item.PronunciationHint}/` : '';
            pronEl.style.display = item.PronunciationHint && !reverse ? 'block' : 'none';
        }
        if (backTextEl) backTextEl.textContent = (reverse ? item.FrontWordOrPhrase : item.BackMeaning) || '';
        if (backHeaderEl) backHeaderEl.textContent = reverse ? item.LanguageName : meaningHeader;
        if (exampleEl) {
            exampleEl.textContent = item.ExampleSentence || '';
            if (item.ExampleTranslation) exampleEl.append(Object.assign(document.createElement('small'), { textContent: item.ExampleTranslation }));
            exampleEl.style.display = item.ExampleSentence ? 'block' : 'none';
        }
        resetAnswer(item);
        showListen();
    };

    const toggleFlip = () => {
        isFlipped = !isFlipped;
        if (!answered) peeked = true;
        if (cardInner) cardInner.classList.toggle('is-flipped', isFlipped);
        showListen();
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

    const listenBtn = document.getElementById('fcListen');
    if (listenBtn) {
        showListen = () => { listenBtn.hidden = !findVoice(deck[0].LanguageCode) || (reverse && !isFlipped); };
        onVoices(showListen);
        listenBtn.addEventListener('click', () => {
            const item = deck[idx];
            speak(isFlipped && !reverse && item.ExampleSentence ? item.ExampleSentence : item.FrontWordOrPhrase, item.LanguageCode);
        });
    }

    prevBtn?.addEventListener('click', () => move(-1));
    nextBtn?.addEventListener('click', () => move(1));

    document.querySelectorAll('[data-fc-rate]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            if (!isAuth) return;
            btn.disabled = true;
            const at = idx;
            try {
                NightsApp.notify((await save(deck[at], btn.dataset.fcRate)).message, false);
                if (idx === at) move(1);
            } catch {
                NightsApp.notify(lblConnError, true);
            } finally {
                btn.disabled = false;
            }
        });
    });

    // ---- cevabı yazma: kontrol sunucudadır, üyenin sonucu karta işlenir
    const showVerdict = (kind, text) => {
        verdictEl.className = `fc-verdict is-${kind}`;
        verdictEl.textContent = text;
        verdictEl.hidden = false;
    };

    form.addEventListener('submit', async (e) => {
        e.preventDefault();
        if (answered) { move(1); answerEl.focus(); return; }
        const text = answerEl.value.trim();
        if (!text) { answerEl.focus(); return; }

        const item = deck[idx], saves = isAuth && !peeked;
        checkBtn.disabled = true;
        try {
            const { verdict } = await post('/dil-kartlari/cevap', { flashcardId: item.Id, answer: text, reverse });
            if (deck[idx] !== item || answered) return;
            const right = reverse ? item.FrontWordOrPhrase : item.BackMeaning;
            answered = true;
            answerEl.readOnly = true;
            checkBtn.textContent = T('Sonraki kart', 'Next card');
            if (verdict === 'Right') showVerdict('right', T('Doğru!', 'Right!'));
            else if (verdict === 'Close') showVerdict('close', T(`Neredeyse tam, doğru sayıldı. Yazılışı: ${right}`, `Almost perfect, counted as right. It is written: ${right}`));
            else showVerdict('wrong', T(`Olmadı. Doğrusu: ${right}`, `Not quite. The answer: ${right}`));
            if (!isFlipped) toggleFlip();
            acceptBtn.hidden = verdict !== 'Wrong' || !saves;
            if (isAuth && peeked) verdictEl.append(' ' + T('Kartın arkasına baktığın için kaydedilmedi.', 'Not saved, because you had turned the card.'));
            if (saves) {
                await save(item, verdict === 'Wrong' ? 'Hard' : 'Mastered');
                if (deck[idx] === item) statusEl.textContent = statusLabel(item);
            }
        } catch {
            NightsApp.notify(lblConnError, true);
        } finally {
            checkBtn.disabled = false;
        }
    });

    acceptBtn.addEventListener('click', async () => {
        const item = deck[idx];
        acceptBtn.disabled = true;
        try {
            await save(item, 'Mastered');
            if (deck[idx] === item) {
                statusEl.textContent = statusLabel(item);
                acceptBtn.hidden = true;
                showVerdict('right', T('Doğru sayıldı.', 'Counted as right.'));
                checkBtn.focus();
            }
        } catch {
            NightsApp.notify(lblConnError, true);
        } finally {
            acceptBtn.disabled = false;
        }
    });

    directionBtn.addEventListener('click', () => {
        reverse = !reverse;
        try { localStorage.setItem('fc-yon', reverse ? 'ters' : 'duz'); } catch { /* saklama kapalı */ }
        renderCard();
    });

    renderCard();
});
