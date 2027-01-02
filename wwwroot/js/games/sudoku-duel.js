(() => {
    'use strict';

    const root = document.getElementById('sudokuDuelRoot');
    if (!root || typeof signalR === 'undefined') return;

    // Lokalizasyon sözlüğü
    let I18N = {};
    try {
        const i18nEl = document.getElementById('sudokuArenaI18n');
        if (i18nEl && i18nEl.dataset.i18n) {
            I18N = JSON.parse(i18nEl.dataset.i18n);
        }
    } catch {
        I18N = {};
    }

    const t = (key, fallback = '') => (I18N && I18N[key]) ? I18N[key] : (fallback || key);
    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);
    // Sunucunun odadaki herkese gönderdiği metin iki dilde gelir
    const pick = (msg) => (msg && typeof msg === 'object' ? T(msg.tr, msg.en) : msg);
    const fmt = (template, ...args) =>
        String(template || '').replace(/\{(\d+)\}/g, (_, idx) => (args[Number(idx)] !== undefined ? String(args[Number(idx)]) : ''));

    const getCsrfToken = () => {
        const input = document.querySelector('#sudokuArenaCsrf input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    };

    // DOM Referansları
    const connBadge = document.getElementById('duelConnectionBadge');
    const noticeBox = document.getElementById('duelNoticeBox');
    const inviteBanner = document.getElementById('duelInviteBanner');
    const inviteText = document.getElementById('duelInviteText');
    const acceptInviteBtn = document.getElementById('acceptInviteBtn');
    const declineInviteBtn = document.getElementById('declineInviteBtn');

    const lobbySection = document.getElementById('duelLobbySection');
    const createRoomPanel = document.getElementById('createRoomPanel');
    const modeSelector = document.getElementById('arenaModeSelector');
    const diffSelect = document.getElementById('duelDifficultySelect');
    const maxPlayersSelect = document.getElementById('arenaMaxPlayersSelect');
    const visibilitySelect = document.getElementById('arenaVisibilitySelect');
    const inviteUserInput = document.getElementById('duelInviteUsername');
    const createRoomBtn = document.getElementById('createDuelRoomBtn');

    const waitingBox = document.getElementById('waitingRoomBox');
    const createdCodeEl = document.getElementById('createdRoomCode');
    const copyRoomCodeBtn = document.getElementById('copyRoomCodeBtn');
    const waitingModeBadge = document.getElementById('waitingModeBadge');
    const waitingDiffBadge = document.getElementById('waitingDiffBadge');
    const waitingCountBadge = document.getElementById('waitingCountBadge');
    const waitingPlayersGrid = document.getElementById('waitingPlayersGrid');
    const startArenaMatchBtn = document.getElementById('startArenaMatchBtn');
    const leaveWaitingRoomBtn = document.getElementById('leaveWaitingRoomBtn');

    const joinCodeInput = document.getElementById('joinDuelCodeInput');
    const joinRoomBtn = document.getElementById('joinDuelRoomBtn');
    const publicRoomsContainer = document.getElementById('publicRoomsContainer');
    const publicRoomsCountBadge = document.getElementById('publicRoomsCountBadge');
    const refreshPublicRoomsBtn = document.getElementById('refreshPublicRoomsBtn');
    const arenaLbContainer = document.getElementById('arenaLeaderboardContainer');

    const arenaSection = document.getElementById('duelArenaSection');
    const finalCountdownBar = document.getElementById('arenaFinalCountdownBar');
    const finalCountdownText = document.getElementById('arenaFinalCountdownText');
    const finalCountdownFill = document.getElementById('arenaFinalCountdownFill');
    const spectatorBanner = document.getElementById('arenaSpectatorBanner');

    const activeCodeEl = document.getElementById('activeDuelCode');
    const activeModePill = document.getElementById('activeArenaModePill');
    const myScoreLabelEl = document.getElementById('myArenaScoreLabel');
    const myScoreValEl = document.getElementById('myArenaScoreVal');
    const myComboValEl = document.getElementById('myArenaComboVal');
    const myLivesValEl = document.getElementById('myArenaLivesVal');
    const timerEl = document.getElementById('duelTimer');

    const boardEl = document.getElementById('duelBoard');
    const floatingPopupsEl = document.getElementById('arenaFloatingPopups');
    const freezeOverlayEl = document.getElementById('arenaFreezeOverlay');
    const freezeTimerTextEl = document.getElementById('arenaFreezeTimerText');
    const notesToggleBtn = document.getElementById('arenaNotesToggleBtn');
    const clearNoteBtn = document.getElementById('arenaClearNoteBtn');
    const leaveActiveMatchBtn = document.getElementById('leaveActiveMatchBtn');
    const numpadEl = document.getElementById('duelNumpad');

    const coopTeamBanner = document.getElementById('coopTeamBanner');
    const coopTeamScoreBig = document.getElementById('coopTeamScoreBig');
    const coopTeamProgressText = document.getElementById('coopTeamProgressText');
    const coopTeamProgressFill = document.getElementById('coopTeamProgressFill');
    const scoreboardListEl = document.getElementById('arenaScoreboardList');

    const summaryModal = document.getElementById('arenaSummaryModal');
    const modalIconEl = document.getElementById('arenaModalIcon');
    const modalTitleEl = document.getElementById('arenaModalTitle');
    const modalReasonEl = document.getElementById('arenaModalReason');
    const modalStandingsBody = document.getElementById('arenaModalStandingsBody');
    const persistenceBanner = document.getElementById('arenaPersistenceBanner');
    const guestClaimBox = document.getElementById('arenaGuestClaimBox');
    const guestNickInput = document.getElementById('arenaGuestNickInput');
    const claimGuestScoreBtn = document.getElementById('arenaClaimGuestScoreBtn');
    const rematchBtn = document.getElementById('rematchDuelBtn');
    const backToLobbyBtn = document.getElementById('backToArenaLobbyBtn');

    // İstemci Oyun Durumu (SEC-12: Çözüm tahtası istemcide ASLA bulunmaz)
    let selectedSetupMode = 'Duel';
    let roomCode = '';
    let activeMatchId = '';
    let activeMode = 'Duel';
    let activeDifficulty = 'medium';
    let mySlotIndex = 0;
    let pendingInviteCode = '';

    let puzzle = [];
    let board = [];
    let fixed = [];
    let notes = []; // Array<Set<number>>
    let coopOwners = new Map(); // cellIndex -> { slotIndex, name, color, avatarImagePath }
    let remoteCursors = new Map(); // slotIndex -> { slotIndex, name, color, avatarImagePath, cellIndex }
    let playersState = [];
    let teamScoreState = 0;
    let teamProgressState = 0;

    let selectedIdx = -1;
    let notesMode = false;
    let matchActive = false;
    let isEliminatedSelf = false;
    let pendingMoveCellIdx = -1;
    let elapsedSeconds = 0;
    let timerHandle = null;

    let freezeEndsAtMs = 0;
    let freezeInterval = null;

    let finalCountdownEndsAtMs = 0;
    let finalCountdownFinisherName = '';
    let finalCountdownInterval = null;

    let lastCursorSentAt = 0;
    let pendingGuestClaimToken = '';

    // Yardımcılar
    function formatDuration(sec) {
        const s = Math.max(0, Math.floor(sec || 0));
        const m = String(Math.floor(s / 60)).padStart(2, '0');
        const r = String(s % 60).padStart(2, '0');
        return `${m}:${r}`;
    }

    function localizeMode(mode) {
        const m = String(mode || 'Duel').toLowerCase();
        if (m === 'battleroyale' || m === 'ffa') return t('SudokuArena_Mode_BattleRoyale', 'Battle Royale');
        if (m === 'coop') return t('SudokuArena_Mode_Coop', 'Co-op');
        return t('SudokuArena_Mode_Duel', '1v1');
    }

    function localizeModeShort(mode) {
        const m = String(mode || 'Duel').toLowerCase();
        if (m === 'battleroyale' || m === 'ffa') return 'FFA';
        if (m === 'coop') return 'Co-op';
        return '1v1';
    }

    function localizeDiff(diff) {
        const d = String(diff || 'medium').toLowerCase();
        if (d === 'easy' || d === 'kolay') return t('Games_Easy', 'Kolay');
        if (d === 'hard' || d === 'zor') return t('Games_Hard', 'Zor');
        return t('Games_Medium', 'Orta');
    }

    function getInitial(name) {
        const clean = String(name || '?').trim();
        return clean ? clean.charAt(0).toUpperCase() : '?';
    }

    function buildAvatarElement(avatarPath, name, sizePx, borderColor) {
        const wrap = document.createElement('span');
        wrap.className = 'arena-avatar';
        if (sizePx) {
            wrap.style.width = `${sizePx}px`;
            wrap.style.height = `${sizePx}px`;
            wrap.style.fontSize = `${Math.max(9, Math.round(sizePx * 0.42))}px`;
        }
        if (borderColor) {
            wrap.style.borderColor = borderColor;
        }

        if (avatarPath) {
            const img = document.createElement('img');
            img.src = avatarPath;
            img.alt = name || '';
            img.decoding = 'async';
            img.addEventListener('error', () => {
                wrap.textContent = getInitial(name);
            });
            wrap.appendChild(img);
        } else {
            wrap.textContent = getInitial(name);
        }
        return wrap;
    }

    function showNotice(msg, isError = false) {
        if (!noticeBox) return;
        if (!msg) {
            noticeBox.style.display = 'none';
            return;
        }
        noticeBox.style.display = 'block';
        noticeBox.style.background = isError ? 'rgba(239, 68, 68, 0.16)' : 'rgba(59, 130, 246, 0.16)';
        noticeBox.style.border = isError ? '1px solid rgba(239, 68, 68, 0.5)' : '1px solid rgba(59, 130, 246, 0.45)';
        noticeBox.style.color = isError ? '#fca5a5' : '#bfdbfe';
        noticeBox.textContent = msg;
    }

    function syncSetupMaxPlayersOptions(mode) {
        selectedSetupMode = mode;
        if (modeSelector) {
            modeSelector.querySelectorAll('[data-mode]').forEach((btn) => {
                btn.classList.toggle('is-active', btn.dataset.mode === mode);
            });
        }
        if (!maxPlayersSelect) return;

        maxPlayersSelect.innerHTML = '';
        if (mode === 'Duel') {
            const opt = document.createElement('option');
            opt.value = '2';
            opt.textContent = fmt(t('SudokuArena_PlayersCountFmt', '{0} Oyuncu'), 2);
            opt.selected = true;
            maxPlayersSelect.appendChild(opt);
            maxPlayersSelect.disabled = true;
        } else if (mode === 'BattleRoyale') {
            [3, 4].forEach((cnt) => {
                const opt = document.createElement('option');
                opt.value = String(cnt);
                opt.textContent = fmt(t('SudokuArena_PlayersCountFmt', '{0} Oyuncu'), cnt);
                if (cnt === 4) opt.selected = true;
                maxPlayersSelect.appendChild(opt);
            });
            maxPlayersSelect.disabled = false;
        } else {
            [2, 3, 4].forEach((cnt) => {
                const opt = document.createElement('option');
                opt.value = String(cnt);
                opt.textContent = fmt(t('SudokuArena_PlayersCountFmt', '{0} Oyuncu'), cnt);
                if (cnt === 4) opt.selected = true;
                maxPlayersSelect.appendChild(opt);
            });
            maxPlayersSelect.disabled = false;
        }
    }

    // URL Parametre Desteği (?mode=coop | ?mode=br | ?code=SD-XXXX)
    (() => {
        const params = new URLSearchParams(window.location.search);
        const qMode = (params.get('mode') || '').toLowerCase();
        if (qMode === 'coop' || qMode === 'co-op') syncSetupMaxPlayersOptions('Coop');
        else if (qMode === 'br' || qMode === 'battleroyale' || qMode === 'ffa') syncSetupMaxPlayersOptions('BattleRoyale');
        else syncSetupMaxPlayersOptions('Duel');

        const qCode = (params.get('code') || '').trim().toUpperCase();
        if (qCode && joinCodeInput) {
            joinCodeInput.value = qCode;
        }
    })();

    modeSelector?.addEventListener('click', (e) => {
        const card = e.target.closest('[data-mode]');
        if (!card) return;
        syncSetupMaxPlayersOptions(card.dataset.mode || 'Duel');
    });

    // SignalR Bağlantısı
    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/sudoku-duel')
        .withAutomaticReconnect({
            nextRetryDelayInMilliseconds: (ctx) =>
                ctx.elapsedMilliseconds > 170000 ? null : Math.min(5000, 500 * (ctx.previousRetryCount + 1))
        })
        .build();

    // Koltuk anahtarı: sayfa yenilenince veya bağlantı kopunca aynı maça dönmek için sekmede saklanır
    const SEAT_STORAGE_KEY = 'divan_sudoku_arena_seat';

    function readSeat() {
        try {
            return JSON.parse(sessionStorage.getItem(SEAT_STORAGE_KEY) || 'null');
        } catch {
            return null;
        }
    }

    function clearSeat() {
        try { sessionStorage.removeItem(SEAT_STORAGE_KEY); } catch { /* depolama kapalı */ }
    }

    async function resumeSeat() {
        const seat = readSeat();
        if (!seat) return;
        let resumed = false;
        try {
            resumed = await connection.invoke('ResumeSeat', seat.code, seat.seatKey);
        } catch {
            return;
        }
        if (resumed) return;
        const wasInRoom = Boolean(roomCode);
        exitToMainLobbyUi();
        if (wasInRoom) showNotice(T('Bağlantı uzun süre koptuğu için oda kapandı.', 'The room closed because the connection was lost for too long.'), true);
    }

    connection.on('SeatAssigned', (seat) => {
        roomCode = seat.code;
        try { sessionStorage.setItem(SEAT_STORAGE_KEY, JSON.stringify(seat)); } catch { /* depolama kapalı */ }
    });

    // Açık Lobi Odaları Render
    function renderPublicRooms(rooms) {
        if (!publicRoomsContainer) return;
        const list = Array.isArray(rooms) ? rooms : [];
        if (publicRoomsCountBadge) publicRoomsCountBadge.textContent = String(list.length);
        publicRoomsContainer.textContent = '';

        if (list.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'arena-empty-rooms';
            empty.textContent = t('SudokuArena_PublicLobbyEmpty');
            publicRoomsContainer.appendChild(empty);
            return;
        }

        list.forEach((r) => {
            const row = document.createElement('div');
            row.className = 'arena-public-room-row';

            const left = document.createElement('div');
            left.style.cssText = 'display:flex; align-items:center; gap:0.65rem; min-width:0;';
            left.appendChild(buildAvatarElement(r.hostAvatarImagePath, r.hostName, 34, 'var(--gold-primary)'));

            const meta = document.createElement('div');
            meta.style.minWidth = '0';

            const topLine = document.createElement('div');
            topLine.style.cssText = 'display:flex; align-items:center; gap:0.4rem; flex-wrap:wrap;';

            const hostEl = document.createElement('strong');
            hostEl.style.cssText = 'color:var(--text-white); font-size:0.88rem;';
            hostEl.textContent = r.hostName || T('Oyuncu', 'Player');

            const codePill = document.createElement('span');
            codePill.style.cssText = 'font-family:monospace; font-size:0.74rem; color:var(--gold-bright);';
            codePill.textContent = r.code;

            topLine.appendChild(hostEl);
            topLine.appendChild(codePill);

            const subLine = document.createElement('div');
            subLine.style.cssText = 'font-size:0.76rem; color:var(--text-muted); margin-top:2px;';
            subLine.textContent = `${localizeMode(r.mode)} • ${localizeDiff(r.difficulty)} • ${r.playerCount}/${r.maxPlayers}`;

            meta.appendChild(topLine);
            meta.appendChild(subLine);
            left.appendChild(meta);

            const joinBtn = document.createElement('button');
            joinBtn.type = 'button';
            joinBtn.className = 'btn-divan-primary';
            joinBtn.style.cssText = 'padding:0.36rem 0.85rem; font-size:0.8rem; flex-shrink:0;';
            joinBtn.disabled = r.code === roomCode;
            const span = document.createElement('span');
            span.textContent = `${t('SudokuArena_QuickJoinBtn')} (${r.playerCount}/${r.maxPlayers})`;
            joinBtn.appendChild(span);
            joinBtn.addEventListener('click', () => {
                connection.invoke('JoinRoom', r.code).catch((err) => showNotice(String(err), true));
            });

            row.appendChild(left);
            row.appendChild(joinBtn);
            publicRoomsContainer.appendChild(row);
        });
    }

    // Bekleme Odası Render
    function renderWaitingLobby(lobby) {
        if (!lobby || !waitingBox) return;
        roomCode = lobby.code;
        activeMode = lobby.mode || 'Duel';
        activeDifficulty = lobby.difficulty || 'medium';

        waitingBox.style.display = 'block';
        if (createRoomPanel) createRoomPanel.style.display = 'none';
        if (createdCodeEl) createdCodeEl.textContent = lobby.code;
        if (waitingModeBadge) waitingModeBadge.textContent = localizeMode(lobby.mode);
        if (waitingDiffBadge) waitingDiffBadge.textContent = localizeDiff(lobby.difficulty);

        const players = Array.isArray(lobby.players) ? lobby.players : [];
        if (waitingCountBadge) waitingCountBadge.textContent = `${players.length}/${lobby.maxPlayers}`;

        if (waitingPlayersGrid) {
            waitingPlayersGrid.textContent = '';
            for (let i = 0; i < lobby.maxPlayers; i++) {
                const p = players[i];
                const slotCard = document.createElement('div');
                slotCard.className = p ? 'arena-roster-slot' : 'arena-roster-slot is-empty-slot';

                if (p) {
                    slotCard.style.borderColor = p.color || 'var(--gold-primary)';
                    slotCard.appendChild(buildAvatarElement(p.avatarImagePath, p.name, 34, p.color));

                    const info = document.createElement('div');
                    info.style.minWidth = '0';

                    const nameEl = document.createElement('div');
                    nameEl.style.cssText = 'font-weight:700; font-size:0.86rem; color:var(--text-white); overflow:hidden; text-overflow:ellipsis; white-space:nowrap;';
                    nameEl.textContent = p.name;

                    const badgesLine = document.createElement('div');
                    badgesLine.style.cssText = 'display:flex; gap:0.3rem; font-size:0.7rem; color:var(--gold-bright);';
                    if (p.isHost) badgesLine.textContent = `${t('SudokuArena_HostBadge')}`;
                    if (p.slotIndex === mySlotIndex) {
                        badgesLine.textContent += (badgesLine.textContent ? ' • ' : '') + t('SudokuArena_YouBadge');
                    }

                    info.appendChild(nameEl);
                    info.appendChild(badgesLine);
                    slotCard.appendChild(info);
                } else {
                    const placeholderAv = buildAvatarElement(null, '?', 34, 'rgba(197,160,89,0.3)');
                    const waitTxt = document.createElement('span');
                    waitTxt.style.cssText = 'font-size:0.8rem; color:var(--text-muted);';
                    waitTxt.textContent = '...';
                    slotCard.appendChild(placeholderAv);
                    slotCard.appendChild(waitTxt);
                }

                waitingPlayersGrid.appendChild(slotCard);
            }
        }

        const me = players.find((p) => p.slotIndex === mySlotIndex);
        const amIHost = Boolean(me && me.isHost);
        if (startArenaMatchBtn) {
            startArenaMatchBtn.style.display = amIHost ? 'inline-flex' : 'none';
            startArenaMatchBtn.disabled = !lobby.canStart;
            startArenaMatchBtn.style.opacity = lobby.canStart ? '1' : '0.45';
        }
    }

    function exitToMainLobbyUi() {
        clearSeat();
        matchActive = false;
        stopAllTimers();
        roomCode = '';
        activeMatchId = '';
        pendingGuestClaimToken = '';
        remoteCursors.clear();
        coopOwners.clear();

        if (summaryModal) summaryModal.classList.remove('show');
        if (arenaSection) arenaSection.style.display = 'none';
        if (lobbySection) lobbySection.style.display = 'grid';
        if (waitingBox) waitingBox.style.display = 'none';
        if (createRoomPanel) createRoomPanel.style.display = 'block';
        connection.invoke('GetPublicRooms').catch(() => {});
    }

    // Buzlanma (Hamle Kilidi) Yönetimi
    function startFreezeLock(durationMs) {
        if (!durationMs || durationMs <= 0) return;
        const targetEnd = performance.now() + durationMs;
        if (targetEnd <= freezeEndsAtMs) return;
        freezeEndsAtMs = targetEnd;

        if (freezeOverlayEl) freezeOverlayEl.style.display = 'flex';
        clearInterval(freezeInterval);
        const tick = () => {
            const rem = freezeEndsAtMs - performance.now();
            if (rem <= 0) {
                freezeEndsAtMs = 0;
                clearInterval(freezeInterval);
                if (freezeOverlayEl) freezeOverlayEl.style.display = 'none';
                return;
            }
            if (freezeTimerTextEl) {
                freezeTimerTextEl.textContent = `${(rem / 1000).toFixed(1)}s`;
            }
        };
        tick();
        freezeInterval = setInterval(tick, 100);
    }

    function clearFreezeLock() {
        freezeEndsAtMs = 0;
        clearInterval(freezeInterval);
        if (freezeOverlayEl) freezeOverlayEl.style.display = 'none';
    }

    // Battle Royale 45 Sn Son Geri Sayım Bandı
    function startFinalCountdown(finisherName, remainingSec) {
        if (!remainingSec || remainingSec <= 0) return;
        finalCountdownFinisherName = finisherName || '';
        finalCountdownEndsAtMs = performance.now() + remainingSec * 1000;
        if (finalCountdownBar) finalCountdownBar.style.display = 'block';

        clearInterval(finalCountdownInterval);
        const tick = () => {
            const remMs = Math.max(0, finalCountdownEndsAtMs - performance.now());
            const remSec = Math.ceil(remMs / 1000);
            if (finalCountdownText) {
                finalCountdownText.textContent = fmt(
                    t('SudokuArena_FinalCountdownText'),
                    finalCountdownFinisherName || T('Oyuncu', 'Player'),
                    remSec
                );
            }
            if (finalCountdownFill) {
                const pct = Math.max(0, Math.min(100, (remMs / 45000) * 100));
                finalCountdownFill.style.width = `${pct}%`;
            }
            if (remMs <= 0) {
                clearInterval(finalCountdownInterval);
            }
        };
        tick();
        finalCountdownInterval = setInterval(tick, 200);
    }

    function stopAllTimers() {
        clearInterval(timerHandle);
        clearFreezeLock();
        clearInterval(finalCountdownInterval);
        if (finalCountdownBar) finalCountdownBar.style.display = 'none';
    }

    // Yüzen Puan Rozeti (Floating Score Popup)
    function spawnFloatingPopup(cellIndex, text, variantClass = 'is-positive', offsetY = 0) {
        if (!floatingPopupsEl || !text) return;
        const pop = document.createElement('div');
        pop.className = `arena-float-popup ${variantClass}`;
        pop.textContent = text;

        let leftPct = 50;
        let topPct = 50;
        if (typeof cellIndex === 'number' && cellIndex >= 0 && cellIndex < 81) {
            const r = Math.floor(cellIndex / 9);
            const c = cellIndex % 9;
            leftPct = ((c + 0.5) / 9) * 100;
            topPct = ((r + 0.5) / 9) * 100;
        }

        pop.style.left = `${leftPct}%`;
        pop.style.top = `calc(${topPct}% + ${offsetY}px)`;
        floatingPopupsEl.appendChild(pop);

        setTimeout(() => {
            pop.remove();
        }, 1280);
    }

    // Bölge Tamamlama Kutlama Parıltısı
    function flashCompletedRegions(regions) {
        if (!boardEl || !Array.isArray(regions) || regions.length === 0) return;
        const cells = boardEl.querySelectorAll('.sudoku-cell');
        if (cells.length !== 81) return;

        const targetIndices = new Set();
        regions.forEach((reg) => {
            const type = (reg.type || reg.Type || '').toLowerCase();
            const idx = Number(reg.index ?? reg.Index ?? -1);
            if (idx < 0 || idx > 8) return;

            if (type === 'row') {
                for (let c = 0; c < 9; c++) targetIndices.add(idx * 9 + c);
            } else if (type === 'col') {
                for (let r = 0; r < 9; r++) targetIndices.add(r * 9 + idx);
            } else if (type === 'box') {
                const br = Math.floor(idx / 3) * 3;
                const bc = (idx % 3) * 3;
                for (let r = 0; r < 3; r++) {
                    for (let c = 0; c < 3; c++) {
                        targetIndices.add((br + r) * 9 + (bc + c));
                    }
                }
            }
        });

        targetIndices.forEach((i) => {
            const el = cells[i];
            if (!el) return;
            el.classList.remove('is-region-flash');
            void el.offsetWidth;
            el.classList.add('is-region-flash');
            setTimeout(() => el.classList.remove('is-region-flash'), 980);
        });
    }

    function flashErrorCell(cellIndex) {
        if (!boardEl || cellIndex < 0 || cellIndex >= 81) return;
        const cells = boardEl.querySelectorAll('.sudoku-cell');
        const el = cells[cellIndex];
        if (!el) return;
        el.classList.remove('is-error');
        void el.offsetWidth;
        el.classList.add('is-error');
        setTimeout(() => el.classList.remove('is-error'), 680);
    }

    function prunePeerNotesOnSolve(solvedIdx, digit) {
        const sr = Math.floor(solvedIdx / 9);
        const sc = solvedIdx % 9;
        const sb = Math.floor(sr / 3) * 3 + Math.floor(sc / 3);
        if (notes[solvedIdx]) notes[solvedIdx].clear();

        for (let i = 0; i < 81; i++) {
            if (!notes[i] || notes[i].size === 0) continue;
            const r = Math.floor(i / 9);
            const c = i % 9;
            const b = Math.floor(r / 3) * 3 + Math.floor(c / 3);
            if (r === sr || c === sc || b === sb) {
                notes[i].delete(digit);
            }
        }
    }

    // Üst HUD & Canlı Skor Tablosu Güncelleme
    function renderLivesHearts(lives) {
        const safe = Math.max(0, Math.min(3, Number(lives ?? 3)));
        return '❤️'.repeat(safe) + '🖤'.repeat(3 - safe);
    }

    function updateHudAndScoreboard(players, teamScore, teamProgress) {
        playersState = Array.isArray(players) ? players : playersState;
        if (typeof teamScore === 'number') teamScoreState = teamScore;
        if (typeof teamProgress === 'number') teamProgressState = teamProgress;

        const isCoop = activeMode.toLowerCase() === 'coop';
        const me = playersState.find((p) => p.slotIndex === mySlotIndex);

        if (myScoreLabelEl) {
            myScoreLabelEl.textContent = isCoop ? t('SudokuArena_HudTeamScore') : t('SudokuArena_HudScore');
        }
        if (myScoreValEl) {
            const val = isCoop ? teamScoreState : (me ? me.score : 0);
            myScoreValEl.textContent = String(val);
            myScoreValEl.classList.toggle('is-negative', val < 0);
        }

        if (me) {
            if (myComboValEl) {
                const mult = Number(me.comboMultiplier || 1.0);
                myComboValEl.textContent = `${mult.toFixed(1)}x`;
                myComboValEl.className = 'sudoku-hud-value arena-combo-val';
                if (mult >= 2.0) myComboValEl.classList.add('is-combo-max');
                else if (mult >= 1.5) myComboValEl.classList.add('is-combo-high');
                else if (mult >= 1.2) myComboValEl.classList.add('is-combo-mid');
            }
            if (myLivesValEl) {
                myLivesValEl.textContent = isCoop
                    ? `⚠ ${me.mistakes}`
                    : renderLivesHearts(me.livesRemaining);
            }

            isEliminatedSelf = Boolean(me.isEliminated);
            if (spectatorBanner) {
                spectatorBanner.style.display = isEliminatedSelf ? 'block' : 'none';
            }
            if (me.lockRemainingMs > 0) {
                startFreezeLock(me.lockRemainingMs);
            }
        }

        // Co-op Takım Özeti
        if (coopTeamBanner) {
            coopTeamBanner.style.display = isCoop ? 'block' : 'none';
            if (isCoop) {
                if (coopTeamScoreBig) coopTeamScoreBig.textContent = String(teamScoreState);
                if (coopTeamProgressText) coopTeamProgressText.textContent = `%${teamProgressState}`;
                if (coopTeamProgressFill) coopTeamProgressFill.style.width = `${teamProgressState}%`;
            }
        }

        // Oyuncu Kartları Listesi
        if (!scoreboardListEl) return;
        scoreboardListEl.textContent = '';

        const sorted = playersState.slice().sort((a, b) => {
            if (b.score !== a.score) return b.score - a.score;
            return a.slotIndex - b.slotIndex;
        });

        sorted.forEach((p, idx) => {
            const card = document.createElement('div');
            card.className = 'arena-player-card';
            if (p.slotIndex === mySlotIndex) card.classList.add('is-self');
            if (p.isEliminated || p.isDisconnected) card.classList.add('is-eliminated');
            card.style.setProperty('--slot-color', p.color || '#eab308');

            const top = document.createElement('div');
            top.className = 'arena-player-top';

            const idWrap = document.createElement('div');
            idWrap.className = 'arena-player-id';
            idWrap.appendChild(buildAvatarElement(p.avatarImagePath, p.name, 36, p.color));

            const nameMeta = document.createElement('div');
            nameMeta.style.minWidth = '0';

            const nameLine = document.createElement('div');
            nameLine.className = 'arena-player-name';
            const rankPrefix = !isCoop ? `#${idx + 1} ` : '';
            const selfTag = p.slotIndex === mySlotIndex ? ` (${t('SudokuArena_YouBadge')})` : '';
            nameLine.textContent = `${rankPrefix}${p.name}${selfTag}`;

            const subLine = document.createElement('div');
            subLine.className = 'arena-player-sub';

            const statusParts = [];
            if (isCoop) {
                statusParts.push(`✔ ${p.correctMoves}`);
                if (p.synergyCount > 0) statusParts.push(`🤝 ${p.synergyCount}`);
                statusParts.push(`⚠ ${p.mistakes}`);
            } else {
                statusParts.push(renderLivesHearts(p.livesRemaining));
                statusParts.push(`%${p.progressPercent}`);
            }
            if (p.isCompleted) statusParts.push(`🏁 ${t('SudokuArena_StatusSolved')}`);
            else if (p.isEliminated) statusParts.push(`💀 ${t('SudokuArena_StatusEliminated')}`);
            else if (p.lockRemainingMs > 0) statusParts.push('❄️');

            subLine.textContent = statusParts.join(' • ');

            nameMeta.appendChild(nameLine);
            nameMeta.appendChild(subLine);
            idWrap.appendChild(nameMeta);

            const scoreBox = document.createElement('div');
            scoreBox.className = 'arena-player-score-box';

            const scoreNum = document.createElement('div');
            scoreNum.className = 'arena-player-score-num';
            scoreNum.textContent = `${p.score} p`;

            const comboPill = document.createElement('span');
            comboPill.className = 'arena-combo-pill';
            comboPill.textContent = `🔥 ${Number(p.comboMultiplier || 1.0).toFixed(1)}x`;

            scoreBox.appendChild(scoreNum);
            scoreBox.appendChild(comboPill);

            top.appendChild(idWrap);
            top.appendChild(scoreBox);
            card.appendChild(top);

            if (!isCoop) {
                const track = document.createElement('div');
                track.className = 'arena-mini-progress-track';
                const fill = document.createElement('div');
                fill.className = 'arena-mini-progress-fill';
                fill.style.width = `${Math.max(0, Math.min(100, p.progressPercent || 0))}%`;
                if (p.color) {
                    fill.style.background = `linear-gradient(90deg, ${p.color}, #10b981)`;
                }
                track.appendChild(fill);
                card.appendChild(track);
            }

            scoreboardListEl.appendChild(card);
        });
    }

    // 9x9 Tahta ve Numpad Render
    function renderBoard() {
        if (!boardEl) return;
        const isCoop = activeMode.toLowerCase() === 'coop';
        const selRow = selectedIdx >= 0 ? Math.floor(selectedIdx / 9) : -1;
        const selCol = selectedIdx >= 0 ? selectedIdx % 9 : -1;
        const selBox = selectedIdx >= 0 ? Math.floor(selRow / 3) * 3 + Math.floor(selCol / 3) : -1;
        const selVal = selectedIdx >= 0 ? board[selectedIdx] : 0;

        boardEl.textContent = '';

        for (let i = 0; i < 81; i++) {
            const r = Math.floor(i / 9);
            const c = i % 9;
            const b = Math.floor(r / 3) * 3 + Math.floor(c / 3);
            const val = board[i] || 0;

            const cell = document.createElement('button');
            cell.type = 'button';
            cell.className = 'sudoku-cell';
            cell.dataset.idx = String(i);

            if (c === 2 || c === 5) cell.classList.add('box-right');
            if (r === 2 || r === 5) cell.classList.add('box-bottom');

            if (fixed[i]) {
                cell.classList.add('is-given');
            } else if (val !== 0) {
                cell.classList.add('is-player-solved');
            }

            if (i === selectedIdx) {
                cell.classList.add('is-selected');
            } else if (selectedIdx >= 0) {
                if (selVal !== 0 && val === selVal) {
                    cell.classList.add('is-same-digit');
                } else if (r === selRow || c === selCol || b === selBox) {
                    cell.classList.add('is-peer');
                }
            }

            if (val !== 0) {
                cell.textContent = String(val);

                // Co-op: Doğru yerleştiren oyuncunun renk tonu + mini avatar rozeti
                if (isCoop && !fixed[i] && coopOwners.has(i)) {
                    const owner = coopOwners.get(i);
                    cell.style.color = owner.color || '#6ee7b7';
                    if (i !== selectedIdx) {
                        cell.style.background = `${owner.color}18`;
                    }

                    const badge = document.createElement('span');
                    badge.className = 'arena-cell-owner-badge';
                    badge.style.borderColor = owner.color || '#eab308';
                    badge.title = owner.name || '';
                    if (owner.avatarImagePath) {
                        const img = document.createElement('img');
                        img.src = owner.avatarImagePath;
                        img.alt = owner.name || '';
                        img.decoding = 'async';
                        img.addEventListener('error', () => {
                            badge.textContent = getInitial(owner.name);
                        });
                        badge.appendChild(img);
                    } else {
                        badge.textContent = getInitial(owner.name);
                    }
                    cell.appendChild(badge);
                }
            } else if (notes[i] && notes[i].size > 0) {
                const notesGrid = document.createElement('div');
                notesGrid.className = 'sudoku-notes';
                for (let d = 1; d <= 9; d++) {
                    const nd = document.createElement('span');
                    nd.className = 'sudoku-note-digit';
                    nd.textContent = notes[i].has(d) ? String(d) : '';
                    notesGrid.appendChild(nd);
                }
                cell.appendChild(notesGrid);
            }

            // Co-op Canlı Takım Arkadaşı İmleci
            if (isCoop) {
                remoteCursors.forEach((cur) => {
                    if (cur.cellIndex === i && cur.slotIndex !== mySlotIndex) {
                        const ring = document.createElement('span');
                        ring.className = 'arena-remote-cursor-ring';
                        ring.style.setProperty('--cursor-color', cur.color || '#38bdf8');
                        cell.appendChild(ring);

                        const tag = document.createElement('span');
                        tag.className = 'arena-remote-cursor-tag';
                        tag.style.setProperty('--cursor-color', cur.color || '#38bdf8');
                        if (cur.avatarImagePath) {
                            const avImg = document.createElement('img');
                            avImg.src = cur.avatarImagePath;
                            avImg.alt = cur.name || '';
                            avImg.addEventListener('error', () => avImg.remove());
                            tag.appendChild(avImg);
                        }
                        const nm = document.createElement('span');
                        nm.textContent = cur.name || '';
                        tag.appendChild(nm);
                        cell.appendChild(tag);
                    }
                });
            }

            cell.addEventListener('click', () => selectCell(i));
            boardEl.appendChild(cell);
        }

        updateNumpadCounts();
    }

    function buildNumpad() {
        if (!numpadEl) return;
        numpadEl.textContent = '';
        for (let n = 1; n <= 9; n++) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'sudoku-num-btn';
            btn.dataset.digit = String(n);

            const main = document.createElement('span');
            main.className = 'num-main';
            main.textContent = String(n);

            const rem = document.createElement('span');
            rem.className = 'num-rem';
            rem.textContent = '9';

            btn.appendChild(main);
            btn.appendChild(rem);
            btn.addEventListener('click', () => enterNumber(n));
            numpadEl.appendChild(btn);
        }
    }

    function updateNumpadCounts() {
        if (!numpadEl) return;
        const counts = new Array(10).fill(0);
        for (let i = 0; i < 81; i++) {
            const v = board[i] || 0;
            if (v >= 1 && v <= 9) counts[v]++;
        }

        numpadEl.querySelectorAll('.sudoku-num-btn').forEach((btn) => {
            const d = Number(btn.dataset.digit || 0);
            if (d < 1 || d > 9) return;
            const remaining = Math.max(0, 9 - counts[d]);
            const remEl = btn.querySelector('.num-rem');
            if (remEl) remEl.textContent = String(remaining);
            btn.classList.toggle('is-completed', remaining === 0);
            btn.disabled = remaining === 0 && !notesMode;
        });
    }

    function broadcastMyCursor(idx) {
        if (!matchActive || activeMode.toLowerCase() !== 'coop' || !roomCode) return;
        const now = performance.now();
        if (idx !== -1 && (now - lastCursorSentAt) < 55) return;
        lastCursorSentAt = now;
        connection.invoke('BroadcastCursor', roomCode, idx).catch(() => {});
    }

    function selectCell(idx) {
        if (idx < 0 || idx >= 81) return;
        selectedIdx = idx;
        renderBoard();
        broadcastMyCursor(idx);
    }

    function toggleNotesMode() {
        notesMode = !notesMode;
        if (notesToggleBtn) {
            notesToggleBtn.classList.toggle('is-active', notesMode);
        }
        updateNumpadCounts();
    }

    function clearSelectedNotes() {
        if (!matchActive || selectedIdx < 0 || board[selectedIdx] !== 0) return;
        if (notes[selectedIdx] && notes[selectedIdx].size > 0) {
            notes[selectedIdx].clear();
            renderBoard();
        }
    }

    function enterNumber(num) {
        if (!matchActive || isEliminatedSelf || selectedIdx < 0) return;
        if (freezeEndsAtMs > performance.now()) return;
        if (fixed[selectedIdx] || board[selectedIdx] !== 0) return;
        if (num < 1 || num > 9) return;

        if (notesMode) {
            if (!notes[selectedIdx]) notes[selectedIdx] = new Set();
            if (notes[selectedIdx].has(num)) notes[selectedIdx].delete(num);
            else notes[selectedIdx].add(num);
            renderBoard();
            return;
        }

        if (pendingMoveCellIdx === selectedIdx) return;
        pendingMoveCellIdx = selectedIdx;

        connection.invoke('SubmitCellMove', roomCode, selectedIdx, num)
            .catch((err) => {
                pendingMoveCellIdx = -1;
                showNotice(String(err), true);
            });
    }

    // Aynı odanın paketleri ters sırayla ulaşabilir; eskisi yenisinin üzerine yazılmaz
    let lastRevision = { code: '', value: 0 };
    function isStale(packet) {
        if (packet.code === lastRevision.code && packet.revision < lastRevision.value) return true;
        lastRevision = { code: packet.code, value: packet.revision };
        return false;
    }

    // SignalR Olay Dinleyicileri
    connection.on('PublicRoomsUpdated', (rooms) => {
        renderPublicRooms(rooms);
    });

    connection.on('DuelNotice', (msg) => showNotice(pick(msg), false));
    connection.on('DuelError', (msg) => {
        pendingMoveCellIdx = -1;
        showNotice(msg, true);
    });

    connection.on('InviteReceived', (data) => {
        pendingInviteCode = data.code;
        if (inviteText) {
            inviteText.textContent = `${fmt(
                t('SudokuArena_InviteIncoming'),
                data.fromName || T('Oyuncu', 'Player'),
                localizeMode(data.mode),
                localizeDiff(data.difficulty)
            )}`;
        }
        if (inviteBanner) inviteBanner.style.display = 'block';
    });

    connection.on('InviteDeclined', (data) => {
        showNotice(pick(data.message) || T('Davet reddedildi.', 'The invitation was declined.'), true);
    });

    connection.on('RoomCreated', (data) => {
        mySlotIndex = Number(data.yourSlotIndex ?? 0);
        showNotice('', false);
        if (data.lobby) renderWaitingLobby(data.lobby);
    });

    connection.on('RoomJoined', (data) => {
        mySlotIndex = Number(data.yourSlotIndex ?? 0);
        showNotice('', false);
        // Oda bu sırada dolup maç başlamış ya da daha yeni bir liste gelmiş olabilir
        if (!matchActive && data.lobby && !isStale(data.lobby)) renderWaitingLobby(data.lobby);
    });

    connection.on('RoomLobbyUpdated', (lobby) => {
        if (!matchActive && lobby && lobby.code === roomCode && !isStale(lobby)) {
            renderWaitingLobby(lobby);
        }
    });

    connection.on('ReturnedToLobby', (lobby) => {
        matchActive = false;
        stopAllTimers();
        if (summaryModal) summaryModal.classList.remove('show');
        if (arenaSection) arenaSection.style.display = 'none';
        if (lobbySection) lobbySection.style.display = 'grid';
        renderWaitingLobby(lobby);
    });

    connection.on('MatchStarted', (data) => {
        stopAllTimers();
        roomCode = data.code;
        const sameMatch = Boolean(activeMatchId) && activeMatchId === data.matchId;
        activeMatchId = data.matchId || '';
        activeMode = data.mode || 'Duel';
        activeDifficulty = data.difficulty || 'medium';
        mySlotIndex = Number(data.yourSlotIndex ?? 0);

        puzzle = Array.isArray(data.puzzle) ? data.puzzle.slice() : new Array(81).fill(0);
        board = Array.isArray(data.currentBoard) && data.currentBoard.length === 81
            ? data.currentBoard.slice()
            : puzzle.slice();
        fixed = puzzle.map((v) => v !== 0);
        if (!sameMatch) notes = Array.from({ length: 81 }, () => new Set());
        coopOwners.clear();
        remoteCursors.clear();

        if (Array.isArray(data.coopCellOwners)) {
            data.coopCellOwners.forEach((o) => {
                coopOwners.set(o.cellIndex, {
                    slotIndex: o.slotIndex,
                    name: o.name,
                    color: o.color,
                    avatarImagePath: o.avatarImagePath
                });
            });
        }

        selectedIdx = -1;
        notesMode = false;
        if (notesToggleBtn) notesToggleBtn.classList.remove('is-active');
        pendingMoveCellIdx = -1;
        pendingGuestClaimToken = '';
        isEliminatedSelf = false;
        elapsedSeconds = Number(data.elapsedSeconds || 0);
        matchActive = true;

        if (activeCodeEl) activeCodeEl.textContent = roomCode;
        if (activeModePill) activeModePill.textContent = localizeModeShort(activeMode);
        if (timerEl) timerEl.textContent = formatDuration(elapsedSeconds);
        if (spectatorBanner) spectatorBanner.style.display = 'none';
        if (summaryModal) summaryModal.classList.remove('show');
        if (inviteBanner) inviteBanner.style.display = 'none';
        if (lobbySection) lobbySection.style.display = 'none';
        if (arenaSection) arenaSection.style.display = 'block';
        showNotice('', false);

        if (data.countdownRemainingSeconds && data.countdownRemainingSeconds > 0) {
            startFinalCountdown('', data.countdownRemainingSeconds);
        }

        timerHandle = setInterval(() => {
            if (!matchActive) return;
            elapsedSeconds += 1;
            if (timerEl) timerEl.textContent = formatDuration(elapsedSeconds);
        }, 1000);

        buildNumpad();
        updateHudAndScoreboard(data.players || [], data.teamScore || 0, 0);
        renderBoard();
    });

    connection.on('MoveResult', (res) => {
        pendingMoveCellIdx = -1;
        if (!res) return;

        if (res.rejected) {
            if (res.reason === 'locked' && res.lockRemainingMs > 0) {
                startFreezeLock(res.lockRemainingMs);
            }
            return;
        }

        const isCoop = activeMode.toLowerCase() === 'coop';

        if (res.isCorrect) {
            // Co-op modunda tahta ve yüzen puan güncellemesi tüm takıma CoopBoardEvent üzerinden tekil olarak gelir
            if (!isCoop) {
                board[res.cellIndex] = res.value;
                prunePeerNotesOnSolve(res.cellIndex, res.value);
                renderBoard();

                let offset = 0;
                const comboTag = res.comboMultiplier > 1.0 ? ` (${Number(res.comboMultiplier).toFixed(1)}x)` : '';
                spawnFloatingPopup(res.cellIndex, `+${res.movePoints}${comboTag}`, 'is-positive', offset);

                if (res.regionBonus > 0) {
                    offset -= 26;
                    spawnFloatingPopup(res.cellIndex, `🏆 +${res.regionBonus} ${t('SudokuArena_PopupRegion')}`, 'is-region', offset);
                    flashCompletedRegions(res.completedRegions);
                }

                if (res.finishBonus > 0) {
                    offset -= 26;
                    spawnFloatingPopup(res.cellIndex, `🏁 +${res.finishBonus} ${t('SudokuArena_PopupFirstFinish')}`, 'is-finish', offset);
                }
            }
        } else {
            // Hatalı giriş: Rakam tahtaya yazılmaz!
            flashErrorCell(res.cellIndex);
            if (!isCoop) {
                let penText = `${res.penalty}`;
                if (res.isEliminated) {
                    penText = `${res.penalty} 💀 ${t('SudokuArena_PopupEliminated')}`;
                } else if (res.lockSeconds > 0) {
                    penText = `${res.penalty} ❄️ ${res.lockSeconds}s`;
                }
                spawnFloatingPopup(res.cellIndex, penText, 'is-penalty', 0);
            }

            if (res.lockRemainingMs > 0) {
                startFreezeLock(res.lockRemainingMs);
            }
            if (res.isEliminated) {
                isEliminatedSelf = true;
                if (spectatorBanner) spectatorBanner.style.display = 'block';
            }
        }
    });

    connection.on('CoopBoardEvent', (evt) => {
        if (!evt) return;

        if (evt.isPenalty) {
            flashErrorCell(evt.cellIndex);
            const lockPart = evt.lockSeconds > 0 ? ` ❄️ ${evt.lockSeconds}s` : '';
            spawnFloatingPopup(evt.cellIndex, `${evt.playerName}: ${evt.penalty}${lockPart}`, 'is-penalty', 0);
            return;
        }

        board[evt.cellIndex] = evt.value;
        coopOwners.set(evt.cellIndex, {
            slotIndex: evt.ownerSlot,
            name: evt.ownerName,
            color: evt.ownerColor,
            avatarImagePath: evt.ownerAvatarImagePath
        });
        prunePeerNotesOnSolve(evt.cellIndex, evt.value);
        renderBoard();

        let offset = 0;
        const comboTag = evt.comboMultiplier > 1.0 ? ` (${Number(evt.comboMultiplier).toFixed(1)}x)` : '';
        const whoPrefix = evt.ownerSlot === mySlotIndex ? '' : `${evt.ownerName}: `;
        spawnFloatingPopup(evt.cellIndex, `${whoPrefix}+${evt.movePoints}${comboTag}`, 'is-positive', offset);

        if (evt.regionBonus > 0) {
            offset -= 26;
            spawnFloatingPopup(evt.cellIndex, `🏆 +${evt.regionBonus} ${t('SudokuArena_PopupRegion')}`, 'is-region', offset);
            flashCompletedRegions(evt.completedRegions);
        }

        if (evt.synergyBonus > 0) {
            offset -= 26;
            spawnFloatingPopup(
                evt.cellIndex,
                `🤝 +${evt.synergyBonus} ${t('SudokuArena_PopupSynergy')}`,
                'is-synergy',
                offset
            );
        }
    });

    connection.on('SynergyAssistEarned', (data) => {
        if (!data) return;
        spawnFloatingPopup(
            data.cellIndex,
            `🤝 +${data.bonus} ${t('SudokuArena_PopupSynergy')} (${data.scorerName})`,
            'is-synergy',
            -52
        );
    });

    connection.on('CursorUpdated', (cur) => {
        if (!cur || cur.slotIndex === mySlotIndex) return;
        if (cur.cellIndex < 0) {
            remoteCursors.delete(cur.slotIndex);
        } else {
            remoteCursors.set(cur.slotIndex, cur);
        }
        renderBoard();
    });

    connection.on('ScoreboardUpdated', (sb) => {
        if (!sb || isStale(sb)) return;
        updateHudAndScoreboard(sb.players || [], sb.teamScore, sb.teamProgressPercent);
    });

    connection.on('FinalCountdownStarted', (data) => {
        if (!data) return;
        startFinalCountdown(data.firstFinisherName, data.remainingSeconds || 45);
    });

    // Liderlik Tablosu Yenileme
    function renderArenaLeaderboard(entries) {
        if (!arenaLbContainer || !Array.isArray(entries)) return;
        arenaLbContainer.textContent = '';

        if (entries.length === 0) {
            const empty = document.createElement('div');
            empty.style.cssText = 'padding:1.25rem 0.5rem; text-align:center; color:var(--text-muted); font-size:0.86rem;';
            empty.textContent = t('Games_EmptyLeaderboard');
            arenaLbContainer.appendChild(empty);
            return;
        }

        entries.forEach((item) => {
            const row = document.createElement('div');
            row.className = 'tier-row';
            row.style.padding = '0.55rem 0.75rem';
            if (item.rank === 1) row.classList.add('is-top-1');
            else if (item.rank === 2) row.classList.add('is-top-2');
            else if (item.rank === 3) row.classList.add('is-top-3');
            if (item.isCurrentUser) row.classList.add('is-current-player');

            const badge = document.createElement('span');
            badge.className = 'tier-rank-badge';
            badge.textContent = String(item.rank);

            const meta = document.createElement('div');
            meta.className = 'tier-player-meta';

            const nameRow = document.createElement('div');
            nameRow.className = 'tier-player-name';
            nameRow.style.fontSize = '0.86rem';
            const nm = document.createElement('span');
            nm.textContent = item.playerDisplayName || T('Oyuncu', 'Player');
            nameRow.appendChild(nm);

            if (item.isGuestSession) {
                const pill = document.createElement('span');
                pill.className = 'guest-pill';
                pill.textContent = t('Games_GuestPill', 'Misafir');
                nameRow.appendChild(pill);
            }

            const sub = document.createElement('div');
            sub.className = 'tier-player-sub';
            sub.style.fontSize = '0.73rem';
            sub.textContent = `${localizeDiff(item.difficulty)} • ${formatDuration(item.durationSeconds)} • ${t('Games_Mistakes')}: ${item.mistakes}`;

            meta.appendChild(nameRow);
            meta.appendChild(sub);

            const pts = document.createElement('div');
            pts.className = 'tier-points-box';
            const val = document.createElement('div');
            val.className = 'tier-points-val';
            val.style.fontSize = '0.95rem';
            val.textContent = String(item.score);
            const lbl = document.createElement('div');
            lbl.className = 'tier-points-lbl';
            lbl.textContent = T(`+${item.tierPoints} puan`, `+${item.tierPoints} pts`);
            pts.appendChild(val);
            pts.appendChild(lbl);

            row.appendChild(badge);
            row.appendChild(meta);
            row.appendChild(pts);
            arenaLbContainer.appendChild(row);
        });
    }

    async function refreshSudokuLeaderboard() {
        try {
            const resp = await fetch('/api/games/sudoku/leaderboard?difficulty=all', {
                headers: { 'Accept': 'application/json' }
            });
            if (!resp.ok) return;
            const data = await resp.json();
            if (data && data.success && Array.isArray(data.entries)) {
                renderArenaLeaderboard(data.entries);
            }
        } catch {
            // Ağ hatası sessiz geçilir
        }
    }

    connection.on('MatchEnded', (data) => {
        matchActive = false;
        stopAllTimers();
        if (!data) return;

        const isCoop = String(data.mode || activeMode).toLowerCase() === 'coop';
        const standings = Array.isArray(data.standings) ? data.standings : playersState;
        updateHudAndScoreboard(standings, data.teamScore, isCoop && data.isCoopVictory ? 100 : teamProgressState);

        if (persistenceBanner) {
            persistenceBanner.style.display = 'none';
            persistenceBanner.textContent = '';
        }
        if (guestClaimBox) {
            guestClaimBox.style.display = 'none';
        }

        if (modalIconEl) {
            const won = isCoop ? data.isCoopVictory : data.winnerSlotIndex === mySlotIndex;
            modalIconEl.style.opacity = won ? '1' : '0.35';
        }

        if (modalTitleEl) {
            if (isCoop) {
                modalTitleEl.textContent = `${T(data.winnerName, data.winnerNameEn || data.winnerName)} — ${data.teamScore} ${T('puan', 'pts')}`;
            } else {
                modalTitleEl.textContent = data.winnerName;
            }
        }

        if (modalReasonEl) {
            modalReasonEl.textContent = `${T(data.reasonText, data.reasonTextEn) || ''} (${localizeMode(data.mode)} • ${localizeDiff(data.difficulty)} • ${formatDuration(data.elapsedSeconds)})`;
        }

        if (modalStandingsBody) {
            modalStandingsBody.textContent = '';
            standings.forEach((p, idx) => {
                const tr = document.createElement('tr');
                if (p.slotIndex === mySlotIndex) tr.classList.add('is-self-row');

                // 1. Sıra
                const tdRank = document.createElement('td');
                tdRank.style.fontWeight = '800';
                tdRank.style.color = 'var(--gold-bright)';
                tdRank.textContent = `#${p.finishRank || (idx + 1)}`;

                // 2. Oyuncu + Avatar + MVP Rozeti
                const tdPlayer = document.createElement('td');
                tdPlayer.style.textAlign = 'left';
                const pWrap = document.createElement('div');
                pWrap.style.cssText = 'display:flex; align-items:center; gap:0.55rem;';
                pWrap.appendChild(buildAvatarElement(p.avatarImagePath, p.name, 30, p.color));

                const nameCol = document.createElement('div');
                const topRow = document.createElement('div');
                topRow.style.cssText = 'display:flex; align-items:center; gap:0.4rem; flex-wrap:wrap;';
                const nm = document.createElement('strong');
                nm.textContent = p.name + (p.slotIndex === mySlotIndex ? ` (${t('SudokuArena_YouBadge')})` : '');
                topRow.appendChild(nm);

                if (p.isMvp) {
                    const mvp = document.createElement('span');
                    mvp.className = 'arena-mvp-badge';
                    mvp.textContent = `${t('SudokuArena_MvpBadge')}`;
                    topRow.appendChild(mvp);
                }

                const statusSub = document.createElement('div');
                statusSub.style.cssText = 'font-size:0.71rem; color:var(--text-muted);';
                const statusTxt = p.isCompleted
                    ? t('SudokuArena_StatusSolved')
                    : (p.isEliminated ? t('SudokuArena_StatusEliminated') : t('SudokuArena_StatusAlive'));
                const extraParts = [statusTxt];
                if (p.regionsCompleted > 0) extraParts.push(`🏆×${p.regionsCompleted}`);
                if (p.synergyCount > 0) extraParts.push(`🤝×${p.synergyCount}`);
                statusSub.textContent = extraParts.join(' • ');

                nameCol.appendChild(topRow);
                nameCol.appendChild(statusSub);
                pWrap.appendChild(nameCol);
                tdPlayer.appendChild(pWrap);

                // 3. Toplam Puan
                const tdScore = document.createElement('td');
                tdScore.style.fontWeight = '800';
                tdScore.style.color = p.score < 0 ? '#fca5a5' : '#6ee7b7';
                tdScore.textContent = `${p.score} p`;

                // 4. Doğru Hücre
                const tdCorrect = document.createElement('td');
                tdCorrect.textContent = String(p.correctMoves ?? 0);

                // 5. Maks. Kombo
                const tdCombo = document.createElement('td');
                tdCombo.textContent = `${Number(p.maxComboMultiplier || 1.0).toFixed(1)}x (${p.maxComboStreak || 0})`;

                // 6. Hata
                const tdMistakes = document.createElement('td');
                tdMistakes.style.color = p.mistakes > 0 ? '#fca5a5' : '#6ee7b7';
                tdMistakes.textContent = String(p.mistakes ?? 0);

                tr.appendChild(tdRank);
                tr.appendChild(tdPlayer);
                tr.appendChild(tdScore);
                tr.appendChild(tdCorrect);
                tr.appendChild(tdCombo);
                tr.appendChild(tdMistakes);
                modalStandingsBody.appendChild(tr);
            });
        }

        if (summaryModal) {
            summaryModal.classList.add('show');
        }
    });

    connection.on('ArenaScoreSaved', async (info) => {
        if (!info || !info.eligible) return;

        if (info.isSavedPermanently) {
            if (persistenceBanner) {
                const rankPart = info.currentRank ? ` • #${info.currentRank} (+${info.earnedTierPoints} ${T('puan', 'pts')})` : '';
                persistenceBanner.textContent = `${info.message}${rankPart}`;
                persistenceBanner.style.display = 'block';
            }
            await refreshSudokuLeaderboard();
            return;
        }

        if (info.isGuestSession && info.claimToken) {
            pendingGuestClaimToken = info.claimToken;
            const savedNick = sessionStorage.getItem('divan_guest_nick') || '';
            if (guestNickInput && savedNick) {
                guestNickInput.value = savedNick;
            }
            if (guestClaimBox) {
                guestClaimBox.style.display = 'block';
            }
            if (claimGuestScoreBtn) {
                claimGuestScoreBtn.disabled = false;
            }
        }
    });

    // Misafir Oturumu Skor Kayıt İsteği (Tek Kullanımlık ClaimToken ile Anti-Cheat / Replay Korumalı)
    claimGuestScoreBtn?.addEventListener('click', async () => {
        if (!pendingGuestClaimToken) return;
        const nick = guestNickInput ? guestNickInput.value.trim() : '';
        if (nick) {
            sessionStorage.setItem('divan_guest_nick', nick);
        }

        claimGuestScoreBtn.disabled = true;
        try {
            const resp = await fetch('/Oyunhane/ClaimSudokuArenaScore', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'Accept': 'application/json',
                    'RequestVerificationToken': getCsrfToken()
                },
                body: JSON.stringify({
                    claimToken: pendingGuestClaimToken,
                    displayName: nick
                })
            });

            const data = await resp.json().catch(() => ({}));
            if (resp.ok && data.success) {
                pendingGuestClaimToken = '';
                if (guestClaimBox) guestClaimBox.style.display = 'none';
                if (persistenceBanner) {
                    const rankPart = data.currentRank ? ` • #${data.currentRank} (+${data.earnedTierPoints} ${T('puan', 'pts')})` : '';
                    persistenceBanner.textContent = `${data.message}${rankPart}`;
                    persistenceBanner.style.display = 'block';
                }
                if (Array.isArray(data.leaderboard)) {
                    renderArenaLeaderboard(data.leaderboard);
                } else {
                    await refreshSudokuLeaderboard();
                }
            } else {
                claimGuestScoreBtn.disabled = false;
                if (persistenceBanner) {
                    persistenceBanner.textContent = `${data.message || T('Skor kaydedilemedi.', 'The score could not be saved.')}`;
                    persistenceBanner.style.display = 'block';
                }
            }
        } catch {
            claimGuestScoreBtn.disabled = false;
        }
    });

    // Buton ve Klavye Etkileşimleri
    createRoomBtn?.addEventListener('click', () => {
        const diff = diffSelect?.value || 'medium';
        const maxPlayers = Number(maxPlayersSelect?.value || 2);
        const isPublic = (visibilitySelect?.value || 'public') === 'public';
        const target = inviteUserInput?.value?.trim() || null;

        connection.invoke('CreateArenaRoom', selectedSetupMode, diff, maxPlayers, isPublic, target)
            .catch((err) => showNotice(String(err), true));
    });

    joinRoomBtn?.addEventListener('click', () => {
        const code = joinCodeInput?.value?.trim().toUpperCase();
        if (!code) {
            showNotice(t('SudokuArena_InvalidCodeMsg'), true);
            return;
        }
        connection.invoke('JoinRoom', code).catch((err) => showNotice(String(err), true));
    });

    joinCodeInput?.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') {
            e.preventDefault();
            joinRoomBtn?.click();
        }
    });

    refreshPublicRoomsBtn?.addEventListener('click', () => {
        connection.invoke('GetPublicRooms').catch(() => {});
    });

    copyRoomCodeBtn?.addEventListener('click', () => {
        if (!roomCode) return;
        navigator.clipboard?.writeText(roomCode).then(() => {
            const orig = copyRoomCodeBtn.textContent;
            copyRoomCodeBtn.textContent = `${t('SudokuArena_CodeCopied')}`;
            setTimeout(() => {
                copyRoomCodeBtn.textContent = orig;
            }, 1500);
        }).catch(() => {});
    });

    startArenaMatchBtn?.addEventListener('click', () => {
        if (!roomCode) return;
        connection.invoke('StartMatch', roomCode).catch((err) => showNotice(String(err), true));
    });

    leaveWaitingRoomBtn?.addEventListener('click', () => {
        if (roomCode) {
            connection.invoke('LeaveRoom', roomCode).catch(() => {});
        }
        exitToMainLobbyUi();
    });

    leaveActiveMatchBtn?.addEventListener('click', () => {
        if (roomCode) {
            connection.invoke('LeaveRoom', roomCode).catch(() => {});
        }
        exitToMainLobbyUi();
    });

    backToLobbyBtn?.addEventListener('click', () => {
        if (roomCode) {
            connection.invoke('LeaveRoom', roomCode).catch(() => {});
        }
        exitToMainLobbyUi();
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
        connection.invoke('RequestRematch', roomCode).catch((err) => showNotice(String(err), true));
    });

    notesToggleBtn?.addEventListener('click', toggleNotesMode);
    clearNoteBtn?.addEventListener('click', clearSelectedNotes);

    document.addEventListener('keydown', (e) => {
        if (!matchActive) return;
        const tag = (e.target && e.target.tagName) ? e.target.tagName.toLowerCase() : '';
        if (tag === 'input' || tag === 'textarea' || tag === 'select') return;

        if (e.key === 'n' || e.key === 'N' || e.key === 'p' || e.key === 'P') {
            e.preventDefault();
            toggleNotesMode();
            return;
        }

        if (selectedIdx >= 0) {
            if (e.key >= '1' && e.key <= '9') {
                e.preventDefault();
                enterNumber(Number(e.key));
                return;
            }
            if (e.key === 'Backspace' || e.key === 'Delete') {
                e.preventDefault();
                clearSelectedNotes();
                return;
            }

            const r = Math.floor(selectedIdx / 9);
            const c = selectedIdx % 9;
            if (e.key === 'ArrowUp' && r > 0) {
                e.preventDefault();
                selectCell((r - 1) * 9 + c);
            } else if (e.key === 'ArrowDown' && r < 8) {
                e.preventDefault();
                selectCell((r + 1) * 9 + c);
            } else if (e.key === 'ArrowLeft' && c > 0) {
                e.preventDefault();
                selectCell(r * 9 + (c - 1));
            } else if (e.key === 'ArrowRight' && c < 8) {
                e.preventDefault();
                selectCell(r * 9 + (c + 1));
            }
        }
    });

    const setBadge = (key) => {
        if (connBadge) connBadge.textContent = t(key);
    };

    connection.onreconnecting(() => setBadge('SudokuArena_BadgeConnecting'));

    connection.onreconnected(() => {
        setBadge('SudokuArena_BadgeConnected');
        pendingMoveCellIdx = -1;
        resumeSeat();
        connection.invoke('GetPublicRooms').catch(() => {});
    });

    connection.onclose(() => {
        setBadge('SudokuArena_BadgeError');
        showNotice(t('SudokuArena_ConnFailedMsg'), true);
    });

    async function startConnection(attempt) {
        try {
            await connection.start();
            setBadge('SudokuArena_BadgeConnected');
            showNotice('', false);
            await resumeSeat();
        } catch {
            setBadge('SudokuArena_BadgeError');
            showNotice(t('SudokuArena_ConnFailedMsg'), true);
            if (attempt < 10) setTimeout(() => startConnection(attempt + 1), 3000);
        }
    }

    startConnection(0);
})();
