(() => {
    'use strict';

    const root = document.getElementById('sudokuDuelRoot');
    if (!root || typeof signalR === 'undefined') return;

    const connBadge = document.getElementById('duelConnectionBadge');
    const noticeBox = document.getElementById('duelNoticeBox');
    const inviteBanner = document.getElementById('duelInviteBanner');
    const inviteText = document.getElementById('duelInviteText');
    const acceptInviteBtn = document.getElementById('acceptInviteBtn');
    const declineInviteBtn = document.getElementById('declineInviteBtn');

    const lobbySection = document.getElementById('duelLobbySection');
    const arenaSection = document.getElementById('duelArenaSection');
    const waitingBox = document.getElementById('waitingRoomBox');
    const createdCodeEl = document.getElementById('createdRoomCode');

    const diffSelect = document.getElementById('duelDifficultySelect');
    const inviteUserInput = document.getElementById('duelInviteUsername');
    const createRoomBtn = document.getElementById('createDuelRoomBtn');
    const joinCodeInput = document.getElementById('joinDuelCodeInput');
    const joinRoomBtn = document.getElementById('joinDuelRoomBtn');

    const activeCodeEl = document.getElementById('activeDuelCode');
    const timerEl = document.getElementById('duelTimer');
    const myAvatarEl = document.getElementById('myDuelAvatar');
    const myPercentEl = document.getElementById('myDuelPercent');
    const myMistakesEl = document.getElementById('myDuelMistakes');
    const oppAvatarEl = document.getElementById('oppDuelAvatar');
    const oppNameEl = document.getElementById('oppDuelName');
    const oppPercentEl = document.getElementById('oppDuelPercent');
    const oppMistakesEl = document.getElementById('oppDuelMistakes');
    const boardEl = document.getElementById('duelBoard');
    const numpadEl = document.getElementById('duelNumpad');
    const resultPanel = document.getElementById('duelResultPanel');
    const winnerTitle = document.getElementById('duelWinnerTitle');
    const winnerReason = document.getElementById('duelWinnerReason');
    const rematchBtn = document.getElementById('rematchDuelBtn');

    let roomCode = '';
    let seatKey = '';
    let pendingInviteCode = '';
    let puzzle = [];
    let solution = [];
    let board = [];
    let fixed = [];
    let totalEmpty = 1;
    let selectedIdx = -1;
    let mistakes = 0;
    let elapsedSeconds = 0;
    let matchActive = false;
    let timerHandle = null;

    function showNotice(msg, isError = false) {
        if (!noticeBox) return;
        noticeBox.style.display = 'block';
        noticeBox.style.background = isError ? 'rgba(239,68,68,0.16)' : 'rgba(59,130,246,0.16)';
        noticeBox.style.borderColor = isError ? 'rgba(239,68,68,0.5)' : 'rgba(59,130,246,0.45)';
        noticeBox.style.color = isError ? '#fca5a5' : '#bfdbfe';
        noticeBox.textContent = msg;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/sudoku-duel')
        .withAutomaticReconnect()
        .build();

    connection.on('RoomCreated', (data) => {
        roomCode = data.code;
        if (waitingBox) waitingBox.style.display = 'block';
        if (createdCodeEl) createdCodeEl.textContent = data.code;
        showNotice(`Oda oluşturuldu (${data.code}). Rakibin bekleniyor...`);
    });

    connection.on('SeatAssigned', (data) => {
        roomCode = data.code;
        seatKey = data.key;
    });

    // Bağlantı kopup geri gelince kimlik değişir; sunucuya aynı oyuncu olduğumuzu bildir
    connection.onreconnecting(() => {
        if (connBadge) connBadge.textContent = '🟡 Yeniden Bağlanıyor...';
    });
    connection.onreconnected(() => {
        if (connBadge) connBadge.textContent = '🟢 Canlı Bağlantı Hazır';
        if (roomCode && seatKey) connection.invoke('ResumeSeat', roomCode, seatKey).then(() => {
            if (matchActive) reportState();
        }).catch(() => {});
    });
    connection.onclose(() => {
        if (connBadge) connBadge.textContent = '🔴 Bağlantı Koptu';
        showNotice('Canlı bağlantı koptu. Sayfayı yenileyip tekrar deneyin.', true);
    });

    connection.on('DuelNotice', (msg) => showNotice(msg, false));
    connection.on('DuelError', (msg) => showNotice(msg, true));

    connection.on('InviteReceived', (data) => {
        pendingInviteCode = data.code;
        if (inviteText) inviteText.textContent = `⚡ ${data.fromName} seni Sudoku 1v1 düellosuna (${data.difficulty}) davet ediyor!`;
        if (inviteBanner) inviteBanner.style.display = 'block';
    });

    connection.on('InviteDeclined', (data) => {
        showNotice(data.message || 'Rakip daveti reddetti.', true);
    });

    function renderDuelAvatar(containerEl, avatarPath, name) {
        if (!containerEl) return;
        containerEl.innerHTML = '';
        if (avatarPath) {
            const img = document.createElement('img');
            img.src = avatarPath;
            img.alt = name || '';
            img.width = 34;
            img.height = 34;
            img.decoding = 'async';
            containerEl.appendChild(img);
        } else {
            const clean = (name || '?').trim();
            containerEl.textContent = clean ? clean.charAt(0).toUpperCase() : '?';
        }
    }

    connection.on('MatchStarted', (data) => {
        roomCode = data.code;
        puzzle = data.puzzle || [];
        solution = data.solution || [];
        board = puzzle.slice();
        fixed = puzzle.map((v) => v !== 0);
        totalEmpty = Math.max(1, puzzle.filter((v) => v === 0).length);
        selectedIdx = -1;
        mistakes = 0;
        elapsedSeconds = 0;
        matchActive = true;
        if (timerEl) timerEl.textContent = '00:00';

        const myName = root.dataset.playerName || '';
        const isHost = data.hostConnectionId
            ? data.hostConnectionId === connection.connectionId
            : data.hostName === myName;
        const opp = isHost ? data.guestName : data.hostName;
        const myAv = isHost ? data.hostAvatarImagePath : data.guestAvatarImagePath;
        const oppAv = isHost ? data.guestAvatarImagePath : data.hostAvatarImagePath;
        if (oppNameEl) oppNameEl.textContent = opp || 'Rakip';
        renderDuelAvatar(myAvatarEl, myAv || root.dataset.playerAvatar || '', myName);
        renderDuelAvatar(oppAvatarEl, oppAv || '', opp || 'Rakip');
        if (activeCodeEl) activeCodeEl.textContent = roomCode;
        if (myPercentEl) myPercentEl.textContent = '%0';
        if (myMistakesEl) myMistakesEl.textContent = '0/3';
        if (oppPercentEl) oppPercentEl.textContent = '%0';
        if (oppMistakesEl) oppMistakesEl.textContent = '0/3';
        if (resultPanel) resultPanel.style.display = 'none';
        if (inviteBanner) inviteBanner.style.display = 'none';
        if (lobbySection) lobbySection.style.display = 'none';
        if (arenaSection) arenaSection.style.display = 'block';
        if (noticeBox) noticeBox.style.display = 'none';

        clearInterval(timerHandle);
        timerHandle = setInterval(() => {
            if (!matchActive) return;
            elapsedSeconds += 1;
            const m = String(Math.floor(elapsedSeconds / 60)).padStart(2, '0');
            const s = String(elapsedSeconds % 60).padStart(2, '0');
            if (timerEl) timerEl.textContent = `${m}:${s}`;
        }, 1000);

        buildNumpad();
        renderBoard();
    });

    connection.on('OpponentProgress', (data) => {
        if (oppPercentEl) oppPercentEl.textContent = `%${data.percent}`;
        if (oppMistakesEl) oppMistakesEl.textContent = `${data.mistakes}/3`;
    });

    connection.on('MatchEnded', (data) => {
        matchActive = false;
        clearInterval(timerHandle);
        if (resultPanel) resultPanel.style.display = 'block';
        if (winnerTitle) winnerTitle.textContent = `🏆 Kazanan: ${data.winnerName}`;
        if (winnerReason) winnerReason.textContent = data.reason || 'Düello sona erdi.';
    });

    function renderBoard() {
        if (!boardEl) return;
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
            if (board[i] !== 0 && !fixed[i] && board[i] !== solution[i]) cell.classList.add('is-error');
            cell.textContent = board[i] === 0 ? '' : String(board[i]);
            cell.addEventListener('click', () => {
                if (!matchActive) return;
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
        const del = document.createElement('button');
        del.type = 'button';
        del.className = 'sudoku-num-btn';
        del.textContent = '⌫';
        del.addEventListener('click', () => enterNumber(0));
        numpadEl.appendChild(del);
    }

    function computePercent() {
        let solvedFilled = 0;
        for (let i = 0; i < 81; i++) {
            if (!fixed[i] && board[i] === solution[i]) solvedFilled += 1;
        }
        return Math.min(100, Math.round((solvedFilled / totalEmpty) * 100));
    }

    function reportState() {
        connection.invoke('UpdateProgress', roomCode, computePercent(), mistakes).catch(() => {});
    }

    function enterNumber(num) {
        if (!matchActive || selectedIdx < 0 || fixed[selectedIdx]) return;
        if (num === 0) {
            board[selectedIdx] = 0;
            renderBoard();
            return;
        }

        // Hücrede zaten bu rakam varsa ikinci dokunuş yeni bir hata sayılmasın
        if (board[selectedIdx] === num) return;

        board[selectedIdx] = num;
        if (solution[selectedIdx] !== num) {
            mistakes += 1;
            if (myMistakesEl) myMistakesEl.textContent = `${mistakes}/3`;
            const pct = computePercent();
            if (myPercentEl) myPercentEl.textContent = `%${pct}`;
            connection.invoke('UpdateProgress', roomCode, pct, mistakes).catch(() => {});
            renderBoard();
            if (mistakes >= 3) {
                matchActive = false;
                connection.invoke('ReportFinish', roomCode, false, elapsedSeconds, mistakes).catch(() => {});
            }
            return;
        }

        const pct = computePercent();
        if (myPercentEl) myPercentEl.textContent = `%${pct}`;
        connection.invoke('UpdateProgress', roomCode, pct, mistakes).catch(() => {});
        renderBoard();

        if (board.every((v, idx) => v === solution[idx])) {
            matchActive = false;
            connection.invoke('ReportFinish', roomCode, true, elapsedSeconds, mistakes).catch(() => {});
        }
    }

    document.addEventListener('keydown', (e) => {
        if (!matchActive || selectedIdx < 0) return;
        if (e.key >= '1' && e.key <= '9') enterNumber(Number(e.key));
        else if (e.key === 'Backspace' || e.key === 'Delete') enterNumber(0);
    });

    createRoomBtn?.addEventListener('click', () => {
        const diff = diffSelect?.value || 'medium';
        const target = inviteUserInput?.value?.trim() || null;
        connection.invoke('CreateRoom', diff, target).catch((err) => showNotice(String(err), true));
    });

    joinRoomBtn?.addEventListener('click', () => {
        const code = joinCodeInput?.value?.trim().toUpperCase();
        if (!code) return showNotice('Lütfen geçerli bir oda kodu girin.', true);
        connection.invoke('JoinRoom', code).catch((err) => showNotice(String(err), true));
    });

    acceptInviteBtn?.addEventListener('click', () => {
        if (!pendingInviteCode) return;
        connection.invoke('RespondInvite', pendingInviteCode, true).catch(() => {});
        if (inviteBanner) inviteBanner.style.display = 'none';
    });

    declineInviteBtn?.addEventListener('click', () => {
        if (!pendingInviteCode) return;
        connection.invoke('RespondInvite', pendingInviteCode, false).catch(() => {});
        if (inviteBanner) inviteBanner.style.display = 'none';
    });

    rematchBtn?.addEventListener('click', () => {
        if (!roomCode) return;
        connection.invoke('RequestRematch', roomCode).catch(() => {});
    });

    connection.start()
        .then(() => {
            if (connBadge) connBadge.textContent = '🟢 Canlı Bağlantı Hazır';
        })
        .catch(() => {
            if (connBadge) connBadge.textContent = '🔴 Bağlantı Hatası';
            showNotice('Canlı sunucu bağlantısı kurulamadı. Sayfayı yenileyip tekrar deneyin.', true);
        });
})();
