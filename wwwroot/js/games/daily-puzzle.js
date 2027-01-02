/**
 * DİVAN - Mübareze Günlük Zeka Bulmacası (4 Karttan 3 Seçim • Sıralı Hesaplama Motoru)
 */
document.addEventListener('DOMContentLoaded', () => {
    const dataEl = document.getElementById('dailyPuzzleData');
    if (!dataEl) return;

    let puzzle = null;
    try {
        puzzle = JSON.parse(dataEl.dataset.puzzle || 'null');
    } catch {
        puzzle = null;
    }
    if (!puzzle || !Array.isArray(puzzle.Cards)) return;

    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);

    const maxPicks = Math.min(3, puzzle.MaxSelectableCards || puzzle.Cards.length);
    const timerEl = document.getElementById('dpTimer');
    const seqEl = document.getElementById('dpSequenceDisplay');
    const livePowerEl = document.getElementById('dpLivePower');
    const pickCountEl = document.getElementById('dpPickCount');
    const resetBtn = document.getElementById('dpResetBtn');
    const feedbackEl = document.getElementById('dpFeedbackBox');
    const cardButtons = document.querySelectorAll('[data-dp-card-id]');

    let playedIds = [];
    let startTime = Date.now();
    let solved = false;
    let submitting = false;

    const timerId = setInterval(() => {
        if (solved) return;
        const sec = ((Date.now() - startTime) / 1000).toFixed(1);
        if (timerEl) timerEl.textContent = `${sec}s`;
    }, 100);

    // Sunucu ile birebir aynı sıralı hesaplama motoru (index 0 -> 1 -> 2)
    const simulateLivePower = () => {
        let totalPower = 0;
        let hornActive = false;
        let nextCardBonus = 0;

        for (let step = 0; step < playedIds.length; step++) {
            const cid = playedIds[step];
            const card = puzzle.Cards.find((c) => c.Id === cid);
            if (!card) continue;

            if (card.Effect === 'horn_double') {
                // Yalnızca kendisinden SONRA oynanan kartları 2x yapar; öncekileri etkilemez!
                hornActive = true;
                nextCardBonus = 0;
                continue;
            }

            let basePower = (card.Power || 0) + nextCardBonus;
            nextCardBonus = 0;

            if (card.Effect === 'crit_bonus' && step === 2) {
                basePower += 6;
            }

            totalPower += hornActive ? basePower * 2 : basePower;

            if (card.Effect === 'spy_boost') {
                nextCardBonus = 6;
            }
        }
        return totalPower;
    };

    const showFeedback = (msg, isOk) => {
        if (!feedbackEl) return;
        feedbackEl.textContent = msg;
        feedbackEl.style.display = 'block';
        feedbackEl.style.background = isOk ? 'rgba(46, 204, 113, 0.16)' : 'rgba(231, 76, 60, 0.16)';
        feedbackEl.style.border = isOk ? '1px solid #2ecc71' : '1px solid var(--danger-rose)';
        feedbackEl.style.color = isOk ? '#7bffb5' : '#ffb8b8';
    };

    const resetPuzzle = () => {
        if (solved) return;
        playedIds = [];
        submitting = false;
        if (seqEl) seqEl.textContent = T('Henüz kart seçilmedi', 'No card picked yet');
        if (livePowerEl) livePowerEl.textContent = '0';
        if (pickCountEl) pickCountEl.textContent = `0 / ${maxPicks}`;
        if (feedbackEl) feedbackEl.style.display = 'none';
        cardButtons.forEach((btn) => {
            btn.disabled = false;
            btn.style.opacity = '1';
        });
    };

    // Misafirin rumuzu bu tarayıcıda hatırlanır ve bulmaca çözülmeden denetlenir
    const nickInput = document.getElementById('dpGuestNick');
    const nickError = document.getElementById('dpGuestNickError');
    if (nickInput) {
        nickInput.value = localStorage.getItem('divan_guest_nick') || '';
        nickInput.addEventListener('change', async () => {
            const nick = nickInput.value.trim();
            try {
                const resp = await fetch('/api/games/guest-nick', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': NightsApp.getToken() },
                    body: JSON.stringify({ nick })
                });
                const check = await resp.json();
                nickError.textContent = check.message || '';
                if (check.ok) localStorage.setItem('divan_guest_nick', nick);
            } catch {
                nickError.textContent = '';
            }
        });
    }

    const submitSolution = async () => {
        if (submitting) return;
        submitting = true;
        const elapsedMs = Math.max(1000, Date.now() - startTime);

        try {
            const resp = await fetch('/Oyunhane/SolveDailyPuzzle', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': NightsApp.getToken()
                },
                body: JSON.stringify({
                    puzzleId: puzzle.Id,
                    playedCardIds: playedIds,
                    elapsedMs,
                    guestName: nickInput ? nickInput.value.trim() : null
                })
            });
            const res = await resp.json();
            if (res.success && res.isSolved) {
                solved = true;
                clearInterval(timerId);
                showFeedback(`${res.message}`, true);
                NightsApp.notify(res.message, false);
            } else {
                if (res.nickError) nickInput?.focus();
                showFeedback(`${res.message || T('Kart seçimi veya sıralaması yetersiz! Tekrar dene.', 'These cards or their order are not enough. Try again.')}`, false);
                submitting = false;
            }
        } catch {
            showFeedback(T('Sunucuya bağlanılırken hata oluştu.', 'Could not reach the server.'), false);
            submitting = false;
        }
    };

    cardButtons.forEach((btn) => {
        btn.addEventListener('click', () => {
            if (solved || submitting || playedIds.length >= maxPicks) return;
            const cid = parseInt(btn.dataset.dpCardId || '0', 10);
            if (!cid || playedIds.includes(cid)) return;

            playedIds.push(cid);
            btn.disabled = true;
            btn.style.opacity = '0.45';

            const names = playedIds.map((id, idx) => {
                const c = puzzle.Cards.find((x) => x.Id === id);
                return `${idx + 1}. ${c ? c.Name : '#' + id}`;
            });
            if (seqEl) seqEl.textContent = names.join(' → ');
            if (livePowerEl) livePowerEl.textContent = String(simulateLivePower());
            if (pickCountEl) pickCountEl.textContent = `${playedIds.length} / ${maxPicks}`;

            if (playedIds.length === maxPicks) {
                cardButtons.forEach((b) => { b.disabled = true; });
                submitSolution();
            }
        });
    });

    if (resetBtn) {
        resetBtn.addEventListener('click', resetPuzzle);
    }
});
