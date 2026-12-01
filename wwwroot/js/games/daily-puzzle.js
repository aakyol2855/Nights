/**
 * DİVAN - Mübareze Günlük Zeka Bulmacası (3 Kartla Tek Turda Mat)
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

    const timerEl = document.getElementById('dpTimer');
    const seqEl = document.getElementById('dpSequenceDisplay');
    const livePowerEl = document.getElementById('dpLivePower');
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
        if (timerEl) timerEl.textContent = `⏱ ${sec}s`;
    }, 100);

    const simulateLivePower = () => {
        let total = 0;
        let horn = false;
        playedIds.forEach((cid) => {
            const card = puzzle.Cards.find((c) => c.Id === cid);
            if (!card) return;
            if (card.Effect === 'horn_double') {
                total *= 2;
                horn = true;
            } else if (card.Effect === 'crit_bonus') {
                const p = card.Power + 4;
                total += horn ? p * 2 : p;
            } else if (card.Effect === 'spy_boost') {
                const p = card.Power + 6;
                total += horn ? p * 2 : p;
            } else {
                total += horn ? card.Power * 2 : card.Power;
            }
        });
        return total;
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
        playedIds = [];
        solved = false;
        submitting = false;
        startTime = Date.now();
        if (seqEl) seqEl.textContent = 'Henüz kart seçilmedi';
        if (livePowerEl) livePowerEl.textContent = '0';
        if (feedbackEl) feedbackEl.style.display = 'none';
        cardButtons.forEach((btn) => {
            btn.disabled = false;
            btn.style.opacity = '1';
        });
    };

    const submitSolution = async () => {
        if (submitting) return;
        submitting = true;
        const elapsedMs = Math.max(500, Date.now() - startTime);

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
                    elapsedMs
                })
            });
            const res = await resp.json();
            if (res.success && res.isSolved) {
                solved = true;
                clearInterval(timerId);
                showFeedback(`🏆 ${res.message}`, true);
                NightsApp.notify(res.message, false);
            } else {
                showFeedback(`✕ ${res.message || 'Sıralama yetersiz! Tekrar dene.'}`, false);
                submitting = false;
            }
        } catch {
            showFeedback('Sunucuya bağlanılırken hata oluştu.', false);
            submitting = false;
        }
    };

    cardButtons.forEach((btn) => {
        btn.addEventListener('click', () => {
            if (solved || submitting) return;
            const cid = parseInt(btn.dataset.dpCardId || '0', 10);
            if (!cid || playedIds.includes(cid)) return;

            playedIds.push(cid);
            btn.disabled = true;
            btn.style.opacity = '0.45';

            const names = playedIds.map((id) => {
                const c = puzzle.Cards.find((x) => x.Id === id);
                return c ? c.Name : `#${id}`;
            });
            if (seqEl) seqEl.textContent = names.join(' → ');
            if (livePowerEl) livePowerEl.textContent = String(simulateLivePower());

            if (playedIds.length === puzzle.Cards.length) {
                submitSolution();
            }
        });
    });

    if (resetBtn) {
        resetBtn.addEventListener('click', resetPuzzle);
    }
});
