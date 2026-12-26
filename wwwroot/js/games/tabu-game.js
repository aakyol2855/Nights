(() => {
    'use strict';

    const mount = document.getElementById('gameBoardMount');
    if (!mount) return;

    function esc(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    // Koltuk: sayfa yenilense ya da bağlantı kopsa da cihaz aynı odaya aynı rolle döner
    const SEAT_STORE = 'divanTabuSeat';
    const readSeat = () => {
        try { return JSON.parse(sessionStorage.getItem(SEAT_STORE) || 'null'); } catch { return null; }
    };
    const saveSeat = (seat) => {
        try { sessionStorage.setItem(SEAT_STORE, JSON.stringify(seat)); } catch { /* depolama kapalı */ }
    };
    const clearSeat = () => {
        try { sessionStorage.removeItem(SEAT_STORE); } catch { /* depolama kapalı */ }
    };
    const newKey = () => Array.from(crypto.getRandomValues(new Uint8Array(16)), (b) => b.toString(16).padStart(2, '0')).join('');

    let mode = readSeat() ? 'multi' : 'passplay'; // passplay | multi
    let deck = [];
    let cardIdx = 0;

    // Pass & Play durumu
    const pp = {
        team1: 'Takım 1',
        team2: 'Takım 2',
        score1: 0,
        score2: 0,
        activeTeam: 1,
        turnSeconds: 60,
        timeLeft: 60,
        maxPasses: 3,
        passesLeft: 3,
        state: 'setup', // setup | curtain | playing
        timer: null
    };

    // Çoklu Cihaz (SignalR) durumu
    let hub = null;
    let multiState = null;
    let multiRole = readSeat()?.role || 'narrator';
    let seatKey = readSeat()?.key || newKey();
    let hubReady = null;
    let multiError = '';
    let multiTimer = null;
    let multiTimeLeft = 60;

    async function loadDeck() {
        try {
            const resp = await fetch('/api/games/tabu/deck?count=120');
            if (resp.ok) {
                deck = await resp.json();
                cardIdx = 0;
            }
        } catch {
            deck = [];
        }
    }

    function renderShell() {
        mount.innerHTML = `
            <div style="display:flex; gap:0.6rem; justify-content:center; flex-wrap:wrap; margin-bottom:1.15rem;">
                <button type="button" id="tabuModePassBtn" class="${mode === 'passplay' ? 'btn-divan-primary' : 'btn-ottoman-outline'}" style="padding:0.5rem 1.05rem;">📱 Tek Cihaz (Pass &amp; Play)</button>
                <button type="button" id="tabuModeMultiBtn" class="${mode === 'multi' ? 'btn-divan-primary' : 'btn-ottoman-outline'}" style="padding:0.5rem 1.05rem;">📡 Çoklu Cihaz (Canlı Oda)</button>
            </div>
            <div id="tabuStage"></div>
        `;

        document.getElementById('tabuModePassBtn')?.addEventListener('click', () => {
            mode = 'passplay';
            renderShell();
            if (pp.state === 'playing') startPassTimer(); // yarıda bırakılan tur kaldığı saniyeden sürsün
        });
        document.getElementById('tabuModeMultiBtn')?.addEventListener('click', () => {
            mode = 'multi';
            clearInterval(pp.timer);
            renderShell();
            ensureHub();
        });

        if (mode === 'passplay') renderPassPlay();
        else renderMulti();
    }

    function startPassTimer() {
        clearInterval(pp.timer);
        pp.timer = setInterval(() => {
            pp.timeLeft -= 1;
            const tEl = document.getElementById('ppTimeLeft');
            if (tEl) tEl.textContent = `${pp.timeLeft} sn`;
            if (pp.timeLeft <= 0) {
                clearInterval(pp.timer);
                pp.activeTeam = pp.activeTeam === 1 ? 2 : 1;
                cardIdx = (cardIdx + 1) % Math.max(1, deck.length);
                pp.state = 'curtain';
                renderPassPlay();
            }
        }, 1000);
    }

    function renderPassPlay() {
        const stage = document.getElementById('tabuStage');
        if (!stage) return;

        if (pp.state === 'setup') {
            stage.innerHTML = `
                <div style="max-width:480px; margin:0 auto; display:flex; flex-direction:column; gap:0.75rem;">
                    <h3 style="margin:0; color:var(--gold-bright); text-align:center;">🎴 Tek Cihaz Tabu Kurulumu</h3>
                    <input type="text" id="ppTeam1" class="divan-input" value="${esc(pp.team1)}" placeholder="1. Takım Adı" />
                    <input type="text" id="ppTeam2" class="divan-input" value="${esc(pp.team2)}" placeholder="2. Takım Adı" />
                    <div style="display:grid; grid-template-columns:1fr 1fr; gap:0.6rem;">
                        <select id="ppSeconds" class="divan-input">
                            <option value="60" ${pp.turnSeconds === 60 ? 'selected' : ''}>60 Saniye</option>
                            <option value="90" ${pp.turnSeconds === 90 ? 'selected' : ''}>90 Saniye</option>
                        </select>
                        <select id="ppPasses" class="divan-input">
                            <option value="3" ${pp.maxPasses === 3 ? 'selected' : ''}>3 Pas Hakkı</option>
                            <option value="5" ${pp.maxPasses === 5 ? 'selected' : ''}>5 Pas Hakkı</option>
                        </select>
                    </div>
                    <button type="button" id="ppStartBtn" class="btn-divan-primary" style="padding:0.85rem; font-size:1rem;">🚀 Oyunu Başlat</button>
                </div>
            `;
            document.getElementById('ppStartBtn')?.addEventListener('click', async () => {
                pp.team1 = document.getElementById('ppTeam1')?.value?.trim() || 'Takım 1';
                pp.team2 = document.getElementById('ppTeam2')?.value?.trim() || 'Takım 2';
                pp.turnSeconds = Number(document.getElementById('ppSeconds')?.value || 60);
                pp.maxPasses = Number(document.getElementById('ppPasses')?.value || 3);
                pp.score1 = 0;
                pp.score2 = 0;
                pp.activeTeam = 1;
                if (!deck.length) await loadDeck();
                pp.state = 'curtain';
                renderPassPlay();
            });
            return;
        }

        const activeName = pp.activeTeam === 1 ? pp.team1 : pp.team2;
        const scoreboardHtml = `
            <div style="display:grid; grid-template-columns:1fr 1fr; gap:0.65rem; margin-bottom:1rem;">
                <div style="padding:0.7rem; border-radius:10px; text-align:center; background:${pp.activeTeam === 1 ? 'rgba(212,175,55,0.2)' : 'rgba(255,255,255,0.04)'}; border:1px solid ${pp.activeTeam === 1 ? 'var(--gold-bright)' : 'rgba(255,255,255,0.1)'};">
                    <div style="font-size:0.82rem; color:var(--text-muted);">${esc(pp.team1)}</div>
                    <div style="font-size:1.5rem; font-weight:800; color:var(--gold-bright);">${pp.score1}</div>
                </div>
                <div style="padding:0.7rem; border-radius:10px; text-align:center; background:${pp.activeTeam === 2 ? 'rgba(212,175,55,0.2)' : 'rgba(255,255,255,0.04)'}; border:1px solid ${pp.activeTeam === 2 ? 'var(--gold-bright)' : 'rgba(255,255,255,0.1)'};">
                    <div style="font-size:0.82rem; color:var(--text-muted);">${esc(pp.team2)}</div>
                    <div style="font-size:1.5rem; font-weight:800; color:var(--gold-bright);">${pp.score2}</div>
                </div>
            </div>
        `;

        if (pp.state === 'finished') {
            const result = pp.score1 === pp.score2
                ? '🤝 Berabere!'
                : `🏆 Kazanan: ${esc(pp.score1 > pp.score2 ? pp.team1 : pp.team2)}`;
            stage.innerHTML = `
                ${scoreboardHtml}
                <div style="padding:2rem 1.2rem; border-radius:14px; background:rgba(15,23,42,0.85); border:2px solid var(--gold-bright); text-align:center;">
                    <h3 style="color:var(--gold-bright); margin:0 0 1rem; font-size:1.5rem;">${result}</h3>
                    <button type="button" id="ppNewGameBtn" class="btn-divan-primary" style="padding:0.8rem 1.6rem;">↻ Yeni Oyun</button>
                </div>
            `;
            document.getElementById('ppNewGameBtn')?.addEventListener('click', () => {
                pp.state = 'setup';
                renderPassPlay();
            });
            return;
        }

        if (pp.state === 'curtain') {
            stage.innerHTML = `
                ${scoreboardHtml}
                <div style="padding:2.2rem 1.2rem; border-radius:14px; background:rgba(15,23,42,0.85); border:2px dashed var(--gold-bright); text-align:center;">
                    <div style="font-size:2.4rem; margin-bottom:0.5rem;">🙈</div>
                    <h3 style="color:var(--gold-bright); margin:0 0 0.5rem;">Sıra ${esc(activeName)} takımında!</h3>
                    <p style="color:var(--text-muted); margin:0 0 1.25rem;">Kart gizlendi. Cihazı anlatıcıya teslim edin ve hazır olduğunuzda dokunun.</p>
                    <button type="button" id="ppRevealBtn" class="btn-divan-primary" style="padding:0.9rem 1.8rem; font-size:1.05rem;">▶️ Hazırım — Turu Başlat (${pp.turnSeconds} sn)</button>
                    <div style="margin-top:0.9rem;">
                        <button type="button" id="ppFinishBtn" class="btn-ottoman-outline" style="padding:0.5rem 1.1rem;">🏁 Oyunu Bitir</button>
                    </div>
                </div>
            `;
            document.getElementById('ppRevealBtn')?.addEventListener('click', () => {
                pp.state = 'playing';
                pp.timeLeft = pp.turnSeconds;
                pp.passesLeft = pp.maxPasses;
                startPassTimer();
                renderPassPlay();
            });
            document.getElementById('ppFinishBtn')?.addEventListener('click', () => {
                pp.state = 'finished';
                renderPassPlay();
            });
            return;
        }

        const card = deck[cardIdx % Math.max(1, deck.length)] || { word: 'Kart Bulunamadı', forbidden: [], category: '' };
        stage.innerHTML = `
            ${scoreboardHtml}
            <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:0.75rem;">
                <span class="badge-ottoman">⏱ Süre: <strong id="ppTimeLeft">${pp.timeLeft} sn</strong></span>
                <span class="badge-ottoman">⏭ Pas: <strong>${pp.passesLeft}</strong></span>
            </div>
            <div style="max-width:440px; margin:0 auto 1rem; border-radius:14px; overflow:hidden; border:2px solid var(--gold-bright); background:rgba(15,23,42,0.92);">
                <div style="padding:1rem; background:linear-gradient(135deg,#b45309,#78350f); text-align:center;">
                    <div style="font-size:0.75rem; opacity:0.85;">${esc(card.category || 'TABU')}</div>
                    <div style="font-size:1.75rem; font-weight:800; color:#fff; letter-spacing:1px;">${esc(card.word)}</div>
                </div>
                <ul style="list-style:none; padding:1rem 1.25rem; margin:0; display:flex; flex-direction:column; gap:0.55rem; text-align:center; font-size:1.05rem; font-weight:600; color:#fca5a5;">
                    ${(card.forbidden || []).map((w) => `<li style="padding:0.35rem; border-bottom:1px solid rgba(255,255,255,0.08);">${esc(w)}</li>`).join('')}
                </ul>
            </div>
            <div style="display:grid; grid-template-columns:1fr 1fr 1fr; gap:0.6rem; max-width:440px; margin:0 auto;">
                <button type="button" id="ppTabooBtn" style="padding:1rem 0.5rem; border-radius:12px; border:none; background:#dc2626; color:#fff; font-weight:800; font-size:1rem; cursor:pointer;">🚫 TABU (-1)</button>
                <button type="button" id="ppPassBtn" ${pp.passesLeft <= 0 ? 'disabled' : ''} style="padding:1rem 0.5rem; border-radius:12px; border:none; background:#d97706; color:#fff; font-weight:800; font-size:1rem; cursor:pointer; opacity:${pp.passesLeft <= 0 ? '0.45' : '1'};">⏭ PAS</button>
                <button type="button" id="ppCorrectBtn" style="padding:1rem 0.5rem; border-radius:12px; border:none; background:#16a34a; color:#fff; font-weight:800; font-size:1rem; cursor:pointer;">✅ DOĞRU (+1)</button>
            </div>
        `;

        document.getElementById('ppCorrectBtn')?.addEventListener('click', () => {
            if (pp.activeTeam === 1) pp.score1 += 1; else pp.score2 += 1;
            cardIdx = (cardIdx + 1) % Math.max(1, deck.length);
            renderPassPlay();
        });
        document.getElementById('ppTabooBtn')?.addEventListener('click', () => {
            if (pp.activeTeam === 1) pp.score1 -= 1; else pp.score2 -= 1;
            cardIdx = (cardIdx + 1) % Math.max(1, deck.length);
            renderPassPlay();
        });
        document.getElementById('ppPassBtn')?.addEventListener('click', () => {
            if (pp.passesLeft <= 0) return;
            pp.passesLeft -= 1;
            cardIdx = (cardIdx + 1) % Math.max(1, deck.length);
            renderPassPlay();
        });
    }

    function ensureHub() {
        if (hub || typeof signalR === 'undefined') return;
        hub = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/tabu')
            .withAutomaticReconnect({
                nextRetryDelayInMilliseconds: (ctx) => Math.min(5000, 500 * (ctx.previousRetryCount + 1))
            })
            .build();

        hub.on('TabooError', (msg) => {
            showMultiError(msg);
        });

        hub.on('TabooStateUpdated', (state) => {
            multiError = '';
            saveSeat({ code: state.code, role: multiRole, key: seatKey });
            multiState = state;
            multiTimeLeft = state.remainingSeconds ?? state.turnSeconds ?? 60;
            if (state.turnRunning) {
                clearInterval(multiTimer);
                multiTimer = setInterval(() => {
                    multiTimeLeft = Math.max(0, multiTimeLeft - 1);
                    const el = document.getElementById('multiTimeLeft');
                    if (el) el.textContent = `${multiTimeLeft} sn`;
                    if (multiTimeLeft === 0) {
                        clearInterval(multiTimer);
                        hub.invoke('TimeUp', state.code).catch(() => {});
                    }
                }, 1000);
            } else {
                clearInterval(multiTimer);
            }
            if (mode === 'multi') renderMulti();
        });

        hub.onreconnecting(() => showMultiError('Bağlantı koptu, yeniden bağlanılıyor…'));
        // Yeniden bağlanınca kimlik değişir; aynı rolle odaya geri dön
        hub.onreconnected(() => rejoin());

        hubReady = connectHub();
        hubReady.then(() => rejoin());
    }

    async function connectHub() {
        for (;;) {
            try {
                await hub.start();
                showMultiError('');
                return;
            } catch {
                showMultiError('Canlı oyun sunucusuna bağlanılamadı, tekrar deneniyor…');
                await new Promise((done) => setTimeout(done, 3000));
            }
        }
    }

    function showMultiError(msg) {
        multiError = msg || '';
        const err = document.getElementById('multiTabooErr');
        if (!err) return;
        err.style.display = multiError ? 'block' : 'none';
        err.textContent = multiError;
    }

    // Bağlantı kurulmadan basılan düğmeler kaybolmaz: önce bağlantı beklenir, hata ekrana yazılır
    async function call(method, ...args) {
        ensureHub();
        if (!hub) return undefined;
        try {
            await hubReady;
            return await hub.invoke(method, ...args);
        } catch (err) {
            const reason = String(err?.message || err).split('HubException: ')[1];
            showMultiError(reason || 'İşlem gönderilemedi. Bağlantınızı kontrol edip tekrar deneyin.');
            return undefined;
        }
    }

    async function rejoin() {
        const seat = readSeat();
        if (!seat?.code) return;
        const ok = await call('JoinRoom', seat.code, seat.role, seat.key);
        if (ok === false) leaveMulti(false);
    }

    function leaveMulti(tellServer = true) {
        const code = multiState?.code;
        if (tellServer && code) call('LeaveRoom', code);
        clearSeat();
        clearInterval(multiTimer);
        multiState = null;
        seatKey = newKey();
        renderMulti();
    }

    function renderMulti() {
        const stage = document.getElementById('tabuStage');
        if (!stage) return;

        if (!multiState) {
            stage.innerHTML = `
                <div id="multiTabooErr" style="display:${multiError ? 'block' : 'none'}; padding:0.7rem; margin-bottom:0.8rem; border-radius:8px; background:rgba(239,68,68,0.16); color:#fca5a5;">${esc(multiError)}</div>
                <div style="display:grid; grid-template-columns:repeat(auto-fit,minmax(240px,1fr)); gap:1rem;">
                    <div style="padding:1rem; border-radius:10px; background:rgba(255,255,255,0.03); border:1px solid rgba(255,255,255,0.1); display:flex; flex-direction:column; gap:0.6rem;">
                        <h4 style="margin:0; color:var(--gold-bright);">📡 Canlı Oda Kur (Anlatıcı)</h4>
                        <input id="mtTeam1" class="divan-input" value="Takım 1" placeholder="Takım 1" />
                        <input id="mtTeam2" class="divan-input" value="Takım 2" placeholder="Takım 2" />
                        <button type="button" id="mtCreateBtn" class="btn-divan-primary">Oda Oluştur</button>
                    </div>
                    <div style="padding:1rem; border-radius:10px; background:rgba(255,255,255,0.03); border:1px solid rgba(255,255,255,0.1); display:flex; flex-direction:column; gap:0.6rem;">
                        <h4 style="margin:0; color:var(--gold-bright);">🔑 Odaya Katıl</h4>
                        <input id="mtCode" class="divan-input" placeholder="Oda Kodu (Örn: TB-12345)" style="text-transform:uppercase;" />
                        <select id="mtRole" class="divan-input">
                            <option value="referee">Hakem / Kontrolcü (Yasak Kelime Takibi)</option>
                            <option value="narrator">Anlatıcı</option>
                        </select>
                        <button type="button" id="mtJoinBtn" class="btn-ottoman-outline">Odaya Katıl</button>
                    </div>
                </div>
            `;
            document.getElementById('mtCreateBtn')?.addEventListener('click', () => {
                multiRole = 'narrator';
                const t1 = document.getElementById('mtTeam1')?.value || 'Takım 1';
                const t2 = document.getElementById('mtTeam2')?.value || 'Takım 2';
                call('CreateRoom', t1, t2, 60, 3, seatKey);
            });
            document.getElementById('mtJoinBtn')?.addEventListener('click', () => {
                const code = document.getElementById('mtCode')?.value?.trim().toUpperCase();
                multiRole = document.getElementById('mtRole')?.value || 'referee';
                if (code) call('JoinRoom', code, multiRole, seatKey);
            });
            return;
        }

        const s = multiState;
        const card = s.card;
        const otherMissing = multiRole === 'referee' ? !s.narratorConnected : !s.refereeConnected;
        const result = s.team1Score === s.team2Score
            ? '🤝 Berabere!'
            : `🏆 Kazanan: ${esc(s.team1Score > s.team2Score ? s.team1Name : s.team2Name)}`;
        stage.innerHTML = `
            <div id="multiTabooErr" style="display:${multiError ? 'block' : 'none'}; padding:0.7rem; margin-bottom:0.8rem; border-radius:8px; background:rgba(239,68,68,0.16); color:#fca5a5;">${esc(multiError)}</div>
            <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:0.5rem; margin-bottom:0.85rem;">
                <span class="badge-ottoman">🔑 Oda: <strong>${esc(s.code)}</strong></span>
                <span class="badge-ottoman">Rolün: <strong>${multiRole === 'referee' ? '⚖️ Hakem' : '🎙️ Anlatıcı'}</strong></span>
                <span class="badge-ottoman">⏱ <strong id="multiTimeLeft">${multiTimeLeft} sn</strong></span>
            </div>
            <div style="display:grid; grid-template-columns:1fr 1fr; gap:0.6rem; margin-bottom:1rem;">
                <div style="padding:0.65rem; border-radius:8px; text-align:center; background:${s.activeTeam === 1 ? 'rgba(212,175,55,0.2)' : 'rgba(255,255,255,0.04)'};">
                    <div>${esc(s.team1Name)}</div><strong>${s.team1Score}</strong>
                </div>
                <div style="padding:0.65rem; border-radius:8px; text-align:center; background:${s.activeTeam === 2 ? 'rgba(212,175,55,0.2)' : 'rgba(255,255,255,0.04)'};">
                    <div>${esc(s.team2Name)}</div><strong>${s.team2Score}</strong>
                </div>
            </div>
            ${otherMissing && !s.finished ? `<p style="text-align:center; color:var(--text-muted); font-size:0.86rem; margin:0 0 0.8rem;">${multiRole === 'referee' ? 'Anlatıcı' : 'Hakem'} cihazı bağlı değil. Diğer telefonda oda kodunu (${esc(s.code)}) girin.</p>` : ''}
            ${s.finished ? `
                <div style="text-align:center; padding:1.5rem; border-radius:12px; border:2px solid var(--gold-bright);">
                    <h3 style="color:var(--gold-bright); margin:0 0 1rem;">${result}</h3>
                    <button type="button" id="mtNewGameBtn" class="btn-divan-primary">↻ Yeni Oyun</button>
                </div>
            ` : !s.turnRunning ? `
                <div style="text-align:center; padding:1.5rem; border-radius:12px; border:1px dashed var(--gold-bright);">
                    <p style="color:var(--text-muted); margin-bottom:0.9rem;">Sıra: <strong>${esc(s.activeTeam === 1 ? s.team1Name : s.team2Name)}</strong></p>
                    <button type="button" id="mtStartTurnBtn" class="btn-divan-primary">▶️ Turu Başlat</button>
                    <div style="margin-top:0.9rem;">
                        <button type="button" id="mtFinishBtn" class="btn-ottoman-outline" style="padding:0.5rem 1.1rem;">🏁 Oyunu Bitir</button>
                    </div>
                </div>
            ` : `
                <div style="max-width:440px; margin:0 auto 1rem; border-radius:14px; overflow:hidden; border:2px solid var(--gold-bright); background:rgba(15,23,42,0.92);">
                    <div style="padding:0.9rem; background:linear-gradient(135deg,#b45309,#78350f); text-align:center;">
                        <div style="font-size:1.6rem; font-weight:800; color:#fff;">${esc(card?.word || '')}</div>
                    </div>
                    <ul style="list-style:none; padding:0.9rem; margin:0; text-align:center; color:#fca5a5; font-weight:600;">
                        ${(card?.forbidden || []).map((w) => `<li style="padding:0.3rem;">${esc(w)}</li>`).join('')}
                    </ul>
                </div>
                <div style="display:grid; grid-template-columns:1fr 1fr 1fr; gap:0.55rem; max-width:440px; margin:0 auto 0.75rem;">
                    <button type="button" id="mtTabooBtn" style="padding:0.9rem; border-radius:10px; border:none; background:#dc2626; color:#fff; font-weight:800; cursor:pointer;">🚫 TABU (-1)</button>
                    <button type="button" id="mtPassBtn" ${s.passesLeft <= 0 ? 'disabled' : ''} style="opacity:${s.passesLeft <= 0 ? 0.45 : 1}; padding:0.9rem; border-radius:10px; border:none; background:#d97706; color:#fff; font-weight:800; cursor:pointer;">⏭ PAS (${s.passesLeft})</button>
                    <button type="button" id="mtCorrectBtn" style="padding:0.9rem; border-radius:10px; border:none; background:#16a34a; color:#fff; font-weight:800; cursor:pointer;">✅ DOĞRU (+1)</button>
                </div>
                <div style="text-align:center;">
                    <button type="button" id="mtEndTurnBtn" class="btn-ottoman-outline" style="padding:0.45rem 1rem;">⏹ Turu Bitir &amp; Sırayı Devret</button>
                </div>
            `}
            <div style="text-align:center; margin-top:0.9rem;">
                <button type="button" id="mtLeaveBtn" class="btn-ottoman-outline" style="padding:0.45rem 1rem;">🚪 Odadan Ayrıl</button>
            </div>
        `;

        document.getElementById('mtStartTurnBtn')?.addEventListener('click', () => call('StartTurn', s.code));
        document.getElementById('mtCorrectBtn')?.addEventListener('click', () => call('SubmitAction', s.code, 'correct', s.cardNo));
        document.getElementById('mtTabooBtn')?.addEventListener('click', () => call('SubmitAction', s.code, 'taboo', s.cardNo));
        document.getElementById('mtPassBtn')?.addEventListener('click', () => call('SubmitAction', s.code, 'pass', s.cardNo));
        document.getElementById('mtEndTurnBtn')?.addEventListener('click', () => call('EndTurn', s.code));
        document.getElementById('mtFinishBtn')?.addEventListener('click', () => call('FinishGame', s.code));
        document.getElementById('mtNewGameBtn')?.addEventListener('click', () => call('NewGame', s.code));
        document.getElementById('mtLeaveBtn')?.addEventListener('click', () => leaveMulti());
    }

    loadDeck().then(() => {
        renderShell();
        if (mode === 'multi') ensureHub();
    });
})();
