(() => {
    'use strict';

    const host = document.getElementById('dailySudokuHost');
    if (!host || host.dataset.alreadyPlayed === 'true') return;

    const boardEl = document.getElementById('dailySudokuBoard');
    const numpadEl = document.getElementById('dailyNumpad');
    const timerEl = document.getElementById('dailyTimer');
    const mistakesEl = document.getElementById('dailyMistakes');
    const bannerEl = document.getElementById('dailyResultBanner');
    const streakEl = document.getElementById('dailyStreakVal');

    const puzzle = JSON.parse(host.dataset.puzzle || '[]');
    const solution = JSON.parse(host.dataset.solution || '[]');
    const difficulty = host.dataset.difficulty || 'medium';
    const isAuth = host.dataset.isAuth === 'true';

    if (puzzle.length !== 81 || solution.length !== 81 || !boardEl) return;

    const board = puzzle.slice();
    const fixed = puzzle.map((v) => v !== 0);
    let selectedIdx = -1;
    let mistakes = 0;
    let elapsedSeconds = 0;
    let finished = false;

    const timerInterval = setInterval(() => {
        if (finished) return;
        elapsedSeconds += 1;
        const m = String(Math.floor(elapsedSeconds / 60)).padStart(2, '0');
        const s = String(elapsedSeconds % 60).padStart(2, '0');
        if (timerEl) timerEl.textContent = `${m}:${s}`;
    }, 1000);

    function getAntiForgeryToken() {
        const input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    function renderBoard() {
        boardEl.innerHTML = '';
        for (let i = 0; i < 81; i++) {
            const r = Math.floor(i / 9);
            const c = i % 9;
            const cell = document.createElement('button');
            cell.type = 'button';
            cell.className = 'sudoku-cell';
            if (fixed[i]) cell.classList.add('is-given');
            if (i === selectedIdx) cell.classList.add('is-selected');
            if (c === 2 || c === 5) cell.classList.add('box-right');
            if (r === 2 || r === 5) cell.classList.add('box-bottom');
            if (board[i] !== 0 && !fixed[i] && board[i] !== solution[i]) {
                cell.classList.add('is-error');
            }
            cell.textContent = board[i] === 0 ? '' : String(board[i]);
            cell.addEventListener('click', () => {
                if (finished) return;
                selectedIdx = i;
                renderBoard();
            });
            boardEl.appendChild(cell);
        }
    }

    function buildNumpad() {
        if (!numpadEl) return;
        numpadEl.innerHTML = '';
        for (let n = 1; n <= 9; n++) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'sudoku-num-btn';
            btn.textContent = String(n);
            btn.addEventListener('click', () => enterNumber(n));
            numpadEl.appendChild(btn);
        }
        const clearBtn = document.createElement('button');
        clearBtn.type = 'button';
        clearBtn.className = 'sudoku-num-btn';
        clearBtn.textContent = '⌫';
        clearBtn.addEventListener('click', () => enterNumber(0));
        numpadEl.appendChild(clearBtn);
    }

    function computeScore() {
        const base = difficulty === 'hard' ? 1800 : difficulty === 'medium' ? 1200 : 800;
        const penalty = mistakes * 120 + Math.floor(elapsedSeconds / 2);
        const flawlessBonus = mistakes === 0 ? 300 : 0;
        return Math.max(100, base - penalty + flawlessBonus);
    }

    async function finishGame(isCompleted) {
        finished = true;
        clearInterval(timerInterval);
        const score = isCompleted ? computeScore() : 0;

        if (bannerEl) {
            bannerEl.style.display = 'block';
            bannerEl.style.background = isCompleted ? 'rgba(16,185,129,0.16)' : 'rgba(239,68,68,0.16)';
            bannerEl.style.border = isCompleted ? '1px solid rgba(16,185,129,0.5)' : '1px solid rgba(239,68,68,0.5)';
            bannerEl.innerHTML = isCompleted
                ? `<strong style="color:#6ee7b7;">🏆 Tebrikler! Bugünün Günlük Sudokusunu çözdün!</strong><div style="margin-top:0.35rem;font-size:0.88rem;">Puan: ${score} • Süre: ${timerEl ? timerEl.textContent : ''} • Hata: ${mistakes}/3</div>`
                : `<strong style="color:#fca5a5;">❌ 3 Hata Limitine Ulaşıldı</strong><div style="margin-top:0.35rem;font-size:0.88rem;">Bugünkü deneme hakkın tamamlandı. Yarın yeni tahta ile tekrar dene!</div>`;
        }

        if (!isAuth) return;

        try {
            const resp = await fetch('/Oyunhane/SubmitDailySudoku', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: JSON.stringify({
                    isCompleted,
                    isFailed: !isCompleted,
                    elapsedSeconds,
                    mistakeCount: mistakes,
                    score
                })
            });
            if (resp.ok) {
                const data = await resp.json();
                if (streakEl && typeof data.streak === 'number') {
                    streakEl.textContent = String(data.streak);
                }
                if (Array.isArray(data.leaderboard)) {
                    renderLeaderboard(data.leaderboard);
                }
            }
        } catch {
            // ağ hatası sessiz geçilir
        }
    }

    function escapeHtml(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    function renderLeaderboard(rows) {
        const tbody = document.getElementById('dailySudokuLeaderboardBody');
        if (!tbody) return;
        if (!rows.length) return;
        tbody.innerHTML = rows.map((row) => {
            const mins = String(Math.floor((row.elapsedSeconds || 0) / 60)).padStart(2, '0');
            const secs = String((row.elapsedSeconds || 0) % 60).padStart(2, '0');
            const flawlessBadge = row.mistakeCount === 0
                ? '<span class="badge-ottoman" style="font-size:0.65rem; padding:0.08rem 0.4rem;">✦ 0 Hata</span>'
                : '';
            const mistakeColor = row.mistakeCount === 0 ? '#34d399' : '#fbbf24';
            return `
                <tr class="${row.isCurrentUser ? 'is-current-player' : ''}">
                    <td><strong style="color:var(--gold-bright);">#${row.rank}</strong></td>
                    <td>
                        <div style="display:flex; align-items:center; gap:0.55rem;">
                            <span class="daily-lb-avatar" style="background:${escapeHtml(row.avatarBg)};" aria-hidden="true">${escapeHtml(row.avatarIcon)}</span>
                            <span style="font-weight:600;">${escapeHtml(row.playerName)}</span>
                            ${flawlessBadge}
                        </div>
                    </td>
                    <td>${escapeHtml(row.difficultyLabel)}</td>
                    <td><span style="color:${mistakeColor}; font-weight:600;">${row.mistakeCount}/3</span></td>
                    <td style="font-family:monospace;">${mins}:${secs}</td>
                    <td style="text-align:right; font-weight:700; color:var(--gold-bright);">${row.score}</td>
                </tr>
            `;
        }).join('');
    }

    function enterNumber(num) {
        if (finished || selectedIdx < 0 || fixed[selectedIdx]) return;
        if (num === 0) {
            board[selectedIdx] = 0;
            renderBoard();
            return;
        }

        board[selectedIdx] = num;
        if (solution[selectedIdx] !== num) {
            mistakes += 1;
            if (mistakesEl) mistakesEl.textContent = `${mistakes} / 3`;
            renderBoard();
            if (mistakes >= 3) {
                finishGame(false);
            }
            return;
        }

        renderBoard();
        const isSolved = board.every((v, idx) => v === solution[idx]);
        if (isSolved) {
            finishGame(true);
        }
    }

    document.addEventListener('keydown', (e) => {
        if (finished || selectedIdx < 0) return;
        if (e.key >= '1' && e.key <= '9') {
            enterNumber(Number(e.key));
        } else if (e.key === 'Backspace' || e.key === 'Delete') {
            enterNumber(0);
        }
    });

    buildNumpad();
    renderBoard();
})();
