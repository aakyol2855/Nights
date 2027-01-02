(() => {
    'use strict';

    const host = document.getElementById('dailySudokuHost');
    if (!host || host.dataset.alreadyPlayed === 'true') return;

    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);

    const boardEl = document.getElementById('dailySudokuBoard');
    const numpadEl = document.getElementById('dailyNumpad');
    const submitBtn = document.getElementById('dailySubmitBoardBtn');
    const timerEl = document.getElementById('dailyTimer');
    const mistakesEl = document.getElementById('dailyMistakes');
    const bannerEl = document.getElementById('dailyResultBanner');
    const streakEl = document.getElementById('dailyStreakVal');

    const puzzle = JSON.parse(host.dataset.puzzle || '[]');
    if (puzzle.length !== 81 || !boardEl) return;

    const board = puzzle.slice();
    const fixed = puzzle.map((v) => v !== 0);
    let selectedIdx = -1;
    let elapsedSeconds = 0;
    let finished = false;
    let submitting = false;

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

    // Çözüm tarayıcıya gönderilmez; yalnızca standart Sudoku satır/sütun/3x3 kutu çakışmaları görsel vurgulanır.
    function hasRuleConflict(index, value) {
        if (!value) return false;
        const row = Math.floor(index / 9);
        const col = index % 9;
        for (let i = 0; i < 9; i++) {
            const rIdx = row * 9 + i;
            const cIdx = i * 9 + col;
            if (rIdx !== index && board[rIdx] === value) return true;
            if (cIdx !== index && board[cIdx] === value) return true;
        }
        const br = Math.floor(row / 3) * 3;
        const bc = Math.floor(col / 3) * 3;
        for (let r = 0; r < 3; r++) {
            for (let c = 0; c < 3; c++) {
                const bIdx = (br + r) * 9 + (bc + c);
                if (bIdx !== index && board[bIdx] === value) return true;
            }
        }
        return false;
    }

    function countBoardConflicts() {
        let count = 0;
        for (let i = 0; i < 81; i++) {
            if (!fixed[i] && board[i] !== 0 && hasRuleConflict(i, board[i])) {
                count += 1;
            }
        }
        return count;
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
            if (board[i] !== 0 && !fixed[i] && hasRuleConflict(i, board[i])) {
                cell.classList.add('is-error');
            }
            cell.textContent = board[i] === 0 ? '' : String(board[i]);
            cell.addEventListener('click', () => {
                if (finished || submitting) return;
                selectedIdx = i;
                renderBoard();
            });
            boardEl.appendChild(cell);
        }

        const conflicts = countBoardConflicts();
        if (mistakesEl && !finished) {
            mistakesEl.textContent = `${conflicts} ${T('Çakışma', conflicts === 1 ? 'conflict' : 'conflicts')}`;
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

    function escapeHtml(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    function showBanner(html, isSuccess) {
        if (!bannerEl) return;
        bannerEl.style.display = 'block';
        bannerEl.style.background = isSuccess ? 'rgba(16,185,129,0.16)' : 'rgba(239,68,68,0.16)';
        bannerEl.style.border = isSuccess ? '1px solid rgba(16,185,129,0.5)' : '1px solid rgba(239,68,68,0.5)';
        bannerEl.innerHTML = html;
    }

    async function submitBoardToServer() {
        if (finished || submitting) return;

        const emptyCount = board.filter((v) => v === 0).length;
        if (emptyCount > 0) {
            showBanner(`<strong style="color:#fca5a5;">${T(`Tahtada henüz doldurulmamış ${emptyCount} boş hücre bulunuyor.`, `The board still has ${emptyCount} empty cells.`)}</strong>`, false);
            return;
        }

        submitting = true;
        if (submitBtn) submitBtn.disabled = true;

        try {
            const resp = await fetch('/Oyunhane/SubmitDailySudoku', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: JSON.stringify({
                    board,
                    elapsedSeconds: Math.max(10, elapsedSeconds)
                })
            });

            const data = await resp.json().catch(() => ({}));
            if (!resp.ok || !data.success) {
                showBanner(`<strong style="color:#fca5a5;">${escapeHtml(data.message || T('Çözüm doğrulanamadı.', 'The solution could not be verified.'))}</strong>`, false);
                submitting = false;
                if (submitBtn) submitBtn.disabled = false;
                return;
            }

            finished = true;
            clearInterval(timerInterval);
            if (submitBtn) submitBtn.style.display = 'none';

            const verifiedScore = Number(data.score || 0);
            const verifiedMistakes = Number(data.mistakeCount || 0);
            if (mistakesEl) mistakesEl.textContent = `${Math.min(3, verifiedMistakes)} / 3`;

            if (data.isCompleted) {
                showBanner(
                    `<strong style="color:#6ee7b7;">${escapeHtml(data.message || T('Tebrikler! Bugünün Günlük Sudokusunu çözdün!', 'Well done! You solved today’s Sudoku!'))}</strong>` +
                    `<div style="margin-top:0.35rem;font-size:0.88rem;">${T('Skor', 'Score')}: ${verifiedScore} • ${T('Süre', 'Time')}: ${escapeHtml(timerEl ? timerEl.textContent : '')} • ${T('Hata', 'Mistakes')}: ${verifiedMistakes}</div>`,
                    true
                );
            } else {
                showBanner(
                    `<strong style="color:#fca5a5;">${escapeHtml(data.message || T('Çözümde hatalı hücreler tespit edildi.', 'Some cells are wrong.'))}</strong>`,
                    false
                );
            }

            if (streakEl && typeof data.streak === 'number') {
                streakEl.textContent = String(data.streak);
            }
            if (Array.isArray(data.leaderboard)) {
                renderLeaderboard(data.leaderboard);
            }
        } catch {
            showBanner(`<strong style="color:#fca5a5;">${T('Sunucuya bağlanırken ağ hatası oluştu. Lütfen tekrar deneyin.', 'A network error occurred. Please try again.')}</strong>`, false);
            submitting = false;
            if (submitBtn) submitBtn.disabled = false;
        }
    }

    function renderLeaderboard(rows) {
        const tbody = document.getElementById('dailySudokuLeaderboardBody');
        if (!tbody || !rows.length) return;
        tbody.innerHTML = rows.map((row) => {
            const mins = String(Math.floor((row.elapsedSeconds || 0) / 60)).padStart(2, '0');
            const secs = String((row.elapsedSeconds || 0) % 60).padStart(2, '0');
            const flawlessBadge = row.mistakeCount === 0
                ? `<span class="badge-ottoman" style="font-size:0.65rem; padding:0.08rem 0.4rem;">${T('0 Hata', '0 mistakes')}</span>`
                : '';
            const mistakeColor = row.mistakeCount === 0 ? '#34d399' : '#fbbf24';
            const avatarInner = row.avatarImagePath
                ? `<img src="${escapeHtml(row.avatarImagePath)}" alt="${escapeHtml(row.playerName)}" width="28" height="28" loading="lazy" decoding="async" style="width:100%; height:100%; object-fit:cover; border-radius:50%; display:block;" />`
                : escapeHtml(row.avatarIcon || '?');
            return `
                <tr class="${row.isCurrentUser ? 'is-current-player' : ''}">
                    <td><strong style="color:var(--gold-bright);">#${Number(row.rank || 0)}</strong></td>
                    <td>
                        <div style="display:flex; align-items:center; gap:0.55rem;">
                            <span class="daily-lb-avatar" style="background:${escapeHtml(row.avatarBg)}; overflow:hidden;" aria-hidden="true">${avatarInner}</span>
                            <span style="font-weight:600;">${escapeHtml(row.playerName)}</span>
                            ${flawlessBadge}
                        </div>
                    </td>
                    <td>${escapeHtml(row.difficultyLabel)}</td>
                    <td><span style="color:${mistakeColor}; font-weight:600;">${Number(row.mistakeCount || 0)}/3</span></td>
                    <td style="font-family:monospace;">${mins}:${secs}</td>
                    <td style="text-align:right; font-weight:700; color:var(--gold-bright);">${Number(row.score || 0)}</td>
                </tr>
            `;
        }).join('');
    }

    function enterNumber(num) {
        if (finished || submitting || selectedIdx < 0 || fixed[selectedIdx]) return;
        board[selectedIdx] = num === 0 ? 0 : num;
        renderBoard();

        if (num !== 0 && board.every((v) => v >= 1 && v <= 9) && countBoardConflicts() === 0) {
            submitBoardToServer();
        }
    }

    submitBtn?.addEventListener('click', submitBoardToServer);

    document.addEventListener('keydown', (e) => {
        if (finished || submitting || selectedIdx < 0) return;
        if (e.key >= '1' && e.key <= '9') {
            enterNumber(Number(e.key));
        } else if (e.key === 'Backspace' || e.key === 'Delete') {
            enterNumber(0);
        }
    });

    buildNumpad();
    renderBoard();
})();
