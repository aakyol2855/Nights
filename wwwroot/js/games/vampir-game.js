(() => {
    'use strict';

    const mount = document.getElementById('gameBoardMount');
    if (!mount || typeof signalR === 'undefined') return;

    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);
    // Sunucunun odadaki herkese gönderdiği metin iki dilde gelir
    const pick = (msg) => (msg && typeof msg === 'object' ? T(msg.tr, msg.en) : msg);

    function esc(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    const roleMeta = {
        Vampir: { icon: '🧛', label: T('Vampir', 'Vampire'), desc: T('Her gece gizlice bir köylüyü hedef seç. Sayıca üstünlüğü ele geçir!', 'Secretly pick a villager each night. Outnumber the village!') },
        Doktor: { icon: '🩺', label: T('Doktor', 'Doctor'), desc: T('Her gece bir oyuncuyu koru. Üst üste iki gece aynı kişiyi koruyamazsın.', 'Protect one player each night. You cannot protect the same person two nights in a row.') },
        Gozcu: { icon: '🔭', label: T('Gözcü', 'Seer'), desc: T('Her gece bir oyuncuyu araştır ve Vampir olup olmadığını öğren.', 'Inspect one player each night to learn whether they are a Vampire.') },
        Koylu: { icon: '🌾', label: T('Köylü', 'Villager'), desc: T('Gündüz tartışmalarında ipuçlarını birleştir ve vampirleri oyla!', 'Piece the clues together by day and vote the vampires out!') },
        Deli: { icon: '🃏', label: T('Deli', 'Fool'), desc: T('Gözcü olduğunu sanıyorsun...', 'You believe you are the Seer...') }
    };

    let state = null;
    let myRole = null;
    let myRoleImage = null;
    let lastNotice = '';
    let chatMessages = [];
    let phaseSeconds = 0;
    let phaseTimer = null;
    let soloPending = false;

    // Koltuk anahtarı: sayfa yenilense ya da bağlantı kopsa da oyuncu aynı rolle devam eder
    const SEAT_STORE = 'divanVampirSeat';
    const readSeat = () => {
        try { return JSON.parse(sessionStorage.getItem(SEAT_STORE) || 'null'); } catch { return null; }
    };
    const clearSeat = () => {
        try { sessionStorage.removeItem(SEAT_STORE); } catch { /* depolama kapalı */ }
    };
    const resumeSeat = () => {
        const seat = readSeat();
        if (seat?.code && seat?.key) return hub.invoke('ResumeSeat', seat.code, seat.key).catch(() => {});
        return Promise.resolve();
    };

    const hub = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/vampir-koylu')
        .withAutomaticReconnect({
            nextRetryDelayInMilliseconds: (ctx) => Math.min(5000, 500 * (ctx.previousRetryCount + 1))
        })
        .build();

    hub.on('SeatAssigned', (seat) => {
        try { sessionStorage.setItem(SEAT_STORE, JSON.stringify(seat)); } catch { /* depolama kapalı */ }
    });

    hub.on('SeatLost', () => {
        clearSeat();
        if (state) {
            state = null;
            myRole = null;
            clearInterval(phaseTimer);
            lastNotice = T('⚠️ Oda kapandı veya süresi doldu.', '⚠️ The room closed or expired.');
            render();
        }
    });

    hub.onreconnecting(() => {
        lastNotice = T('⚠️ Bağlantı koptu, yeniden bağlanılıyor…', '⚠️ Connection lost, reconnecting…');
        render();
    });

    hub.onreconnected(() => {
        lastNotice = '';
        render();
        return resumeSeat();
    });

    // Sunucunun reddettiği ya da bağlantı yokken yapılan işlemler sessizce kaybolmasın
    const call = (method, ...args) => hub.invoke(method, ...args).catch((err) => {
        const text = String(err?.message || err);
        const reason = text.split('HubException: ')[1];
        lastNotice = `⚠️ ${reason || T('İşlem gönderilemedi. Bağlantınızı kontrol edip tekrar deneyin.', 'That did not go through. Check your connection and try again.')}`;
        render();
    });

    hub.on('VampireError', (msg) => {
        soloPending = false;
        lastNotice = `⚠️ ${msg}`;
        render();
    });

    hub.on('RoleAssigned', (data) => {
        myRole = data.role;
        myRoleImage = data.imagePath;
        render();
    });

    hub.on('NightActionConfirmed', (msg) => {
        lastNotice = `✅ ${msg}`;
        render();
    });

    hub.on('InspectionResult', (msg) => {
        lastNotice = pick(msg);
        render();
    });

    hub.on('ChatReceived', (msg) => {
        msg.text = pick(msg.text); // botların sözü iki dilde gelir
        chatMessages.push(msg);
        if (chatMessages.length > 40) chatMessages.shift();
        const box = document.getElementById('vkChatBox');
        if (box) {
            const line = document.createElement('div');
            line.style.marginBottom = '0.35rem';
            line.innerHTML = `<span style="color:var(--text-muted);font-size:0.75rem;">[${esc(msg.time)}]</span> <strong style="color:var(--gold-bright);">${esc(msg.sender)}:</strong> ${esc(msg.text)}`;
            box.appendChild(line);
            box.scrollTop = box.scrollHeight;
        }
    });

    hub.on('VampireStateUpdated', (nextState) => {
        const prevPhase = state?.phase;
        state = nextState;
        if (state.phase === 'Ended') clearSeat();
        if (state.phase !== prevPhase) {
            clearInterval(phaseTimer);
            // Eski onay ve uyarılar yeni faza taşınmasın (Gözcü raporu kalır)
            if (/^(✅|⚠️)/.test(lastNotice)) lastNotice = '';
            if (state.phase === 'Night' || state.phase === 'Day') {
                phaseSeconds = state.phase === 'Night' ? 30 : 60;
                phaseTimer = setInterval(() => {
                    phaseSeconds = Math.max(0, phaseSeconds - 1);
                    const el = document.getElementById('vkPhaseTimer');
                    if (el) el.textContent = `${phaseSeconds} ${T('sn', 's')}`;
                    // Süre dolunca fazı oda sahibinin tarayıcısı bitirir; sunucuda zamanlayıcı çalışmaz
                    if (phaseSeconds === 0) {
                        clearInterval(phaseTimer);
                        if (state?.hostConnectionId === hub.connectionId) call(state.phase === 'Night' ? 'ResolveNight' : 'ResolveDayVote', state.code);
                    }
                }, 1000);
            }
        }
        render();
        if (soloPending && state.phase === 'Lobby') {
            soloPending = false;
            call('SetBots', state.code, 6).then(() => call('StartGame', state.code));
        }
    });

    function render() {
        const gameHost = document.getElementById('divanGameHost');
        const isMember = gameHost?.dataset.isAuthenticated === 'true';
        const hostName = isMember ? gameHost.dataset.playerName || '' : localStorage.getItem('divan_guest_nick') || '';
        // Üye kendi adıyla oynar, misafir rumuz seçer
        const nameField = (id) => `<input id="${id}" class="divan-input" maxlength="24" value="${esc(hostName)}" ${isMember ? 'readonly' : ''} aria-label="${T('Rumuzun', 'Your nickname')}" placeholder="${T('Rumuzun', 'Your nickname')}" />`;

        if (!state) {
            mount.innerHTML = `
                <div style="max-width:520px; margin:0 auto;">
                    ${lastNotice ? `<div style="padding:0.75rem; border-radius:8px; background:rgba(239,68,68,0.16); color:#fca5a5; margin-bottom:0.9rem;">${esc(lastNotice)}</div>` : ''}
                    <div style="display:grid; grid-template-columns:repeat(auto-fit,minmax(220px,1fr)); gap:1rem;">
                        <div style="padding:1rem; border-radius:10px; background:rgba(255,255,255,0.03); border:1px solid rgba(255,255,255,0.1); display:flex; flex-direction:column; gap:0.6rem;">
                            <h3 style="margin:0; color:var(--gold-bright);">${T('🧛 Yeni Köy Kur', '🧛 Create a Village')}</h3>
                            ${nameField('vkCreateName')}
                            <label class="open-room-check"><input type="checkbox" id="vkPublic" /> ${T('Herkese açık oda', 'Public room')}</label>
                            <button type="button" id="vkCreateBtn" class="btn-divan-primary">${T('Oda Oluştur', 'Create Room')}</button>
                        </div>
                        <div style="padding:1rem; border-radius:10px; background:rgba(255,255,255,0.03); border:1px solid rgba(255,255,255,0.1); display:flex; flex-direction:column; gap:0.6rem;">
                            <h3 style="margin:0; color:var(--gold-bright);">${T('🔑 Köye Katıl', '🔑 Join a Village')}</h3>
                            <input id="vkJoinCode" class="divan-input" placeholder="${T('Oda Kodu (Örn: VK-12345)', 'Room code (e.g. VK-12345)')}" style="text-transform:uppercase;" />
                            ${nameField('vkJoinName')}
                            <button type="button" id="vkJoinBtn" class="btn-ottoman-outline">${T('Odaya Katıl', 'Join Room')}</button>
                        </div>
                    </div>
                    <div style="margin-top:1rem; padding:1rem; border-radius:10px; background:rgba(255,255,255,0.03); border:1px solid rgba(255,255,255,0.1); display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:0.75rem;">
                        <span>${T('Yanında kimse yok mu? 6 botla hemen başla.', 'Nobody around? Start right away with 6 bots.')}</span>
                        <button type="button" id="vkSoloBtn" class="btn-divan-primary">🤖 ${T('Tek Başına Oyna', 'Play Solo')}</button>
                    </div>
                    <div id="vkOpenRooms"></div>
                </div>
            `;
            const nick = (id) => {
                const value = document.getElementById(id)?.value?.trim() || null;
                if (!isMember && value) localStorage.setItem('divan_guest_nick', value);
                return value;
            };
            document.getElementById('vkCreateBtn')?.addEventListener('click', () => {
                call('CreateRoom', nick('vkCreateName'), document.getElementById('vkPublic').checked);
            });
            document.getElementById('vkSoloBtn')?.addEventListener('click', () => {
                soloPending = true;
                call('CreateRoom', nick('vkCreateName'), false);
            });
            window.DivanOpenRooms?.mount(document.getElementById('vkOpenRooms'), 'vampirKoylu', {
                onJoin: (room) => call('JoinRoom', room.id, nick('vkJoinName')),
                onCreate: () => {
                    document.getElementById('vkPublic').checked = true;
                    document.getElementById('vkCreateBtn').focus();
                }
            });
            document.getElementById('vkJoinBtn')?.addEventListener('click', () => {
                const c = document.getElementById('vkJoinCode')?.value?.trim().toUpperCase();
                if (c) call('JoinRoom', c, nick('vkJoinName'));
            });
            return;
        }

        const myId = hub.connectionId;
        const isHost = state.hostConnectionId === myId;
        const me = state.players.find((p) => p.connectionId === myId);
        const botCount = state.players.filter((p) => p.isBot).length;
        const info = myRole ? (roleMeta[myRole] || roleMeta.Koylu) : null;

        // Ekran her güncellemede baştan çizilir; yazılmakta olan mesaj ve kaydırma konumu korunur
        const oldInput = document.getElementById('vkChatInput');
        const draft = oldInput ? oldInput.value : '';
        const hadFocus = !!oldInput && document.activeElement === oldInput;
        const caret = hadFocus ? oldInput.selectionStart : 0;

        mount.innerHTML = `
            <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:0.5rem; margin-bottom:0.9rem;">
                <span class="badge-ottoman">🔑 ${T('Oda', 'Room')}: <strong>${esc(state.code)}</strong></span>
                <span class="badge-ottoman">${T('Faz', 'Phase')}: <strong>${esc(state.phase === 'Night' ? T(`🌙 ${state.dayNumber}. Gece`, `🌙 Night ${state.dayNumber}`) : state.phase === 'Day' ? T(`☀️ ${state.dayNumber}. Gündüz`, `☀️ Day ${state.dayNumber}`) : state.phase === 'Ended' ? T('🏆 Oyun Bitti', '🏆 Game Over') : T('🏟️ Lobi', '🏟️ Lobby'))}</strong></span>
                ${state.phase === 'Night' || state.phase === 'Day' ? `<span class="badge-ottoman">⏱ <strong id="vkPhaseTimer">${phaseSeconds} ${T('sn', 's')}</strong></span>` : ''}
            </div>

            ${lastNotice ? `<div style="padding:0.75rem 1rem; border-radius:10px; background:rgba(212,175,55,0.16); border:1px solid var(--gold-bright); color:var(--gold-bright); margin-bottom:0.9rem; font-weight:600;">${esc(lastNotice)}</div>` : ''}

            ${info ? `
                <div style="display:flex; align-items:center; gap:0.9rem; padding:0.9rem; border-radius:12px; background:rgba(15,23,42,0.85); border:1px solid var(--gold-bright); margin-bottom:1rem;">
                    <div id="vkRoleAvatarBox" style="width:54px; height:54px; border-radius:12px; background:rgba(212,175,55,0.18); display:flex; align-items:center; justify-content:center; font-size:1.85rem; overflow:hidden; flex-shrink:0;">
                        <span>${info.icon}</span>
                    </div>
                    <div>
                        <div style="font-size:0.78rem; color:var(--text-muted);">${T('GİZLİ ROLÜN', 'YOUR SECRET ROLE')}</div>
                        <div style="font-size:1.15rem; font-weight:800; color:var(--gold-bright);">${info.icon} ${esc(info.label)}</div>
                        <div style="font-size:0.82rem; color:var(--text-muted);">${esc(info.desc)}</div>
                    </div>
                </div>
            ` : ''}

            ${state.phase === 'Ended' ? `
                <div style="padding:1.25rem; border-radius:12px; background:rgba(16,185,129,0.16); border:1px solid rgba(16,185,129,0.5); text-align:center; margin-bottom:1rem;">
                    <h2 style="margin:0; color:#6ee7b7;">🏆 ${T('Kazanan Taraf', 'Winning Side')}: ${esc(state.winnerSide === 'Vampirler' ? T('Vampirler', 'Vampires') : T('Köylüler', 'Villagers'))}</h2>
                    <button type="button" id="vkNewGameBtn" class="btn-divan-primary" style="margin-top:0.9rem;">${T('↻ Yeni Oyun', '↻ New Game')}</button>
                </div>
            ` : ''}

            <div style="display:grid; grid-template-columns:repeat(auto-fit,minmax(240px,1fr)); gap:1rem;">
                <div>
                    <h4 style="margin:0 0 0.55rem; color:var(--gold-bright);">👥 ${T('Oyuncular', 'Players')} (${state.players.length}/12)</h4>
                    <div style="display:flex; flex-direction:column; gap:0.45rem;">
                        ${state.players.map((p) => {
                            const canNightAct = state.phase === 'Night' && me?.isAlive && p.isAlive && p.connectionId !== myId && (myRole === 'Vampir' || myRole === 'Doktor' || myRole === 'Gozcu');
                            const canVote = state.phase === 'Day' && me?.isAlive && p.isAlive && p.connectionId !== myId;
                            const initial = esc(((p.name || 'O').trim().charAt(0) || 'O').toUpperCase());
                            const safeAvatar = typeof p.avatarImagePath === 'string' && /^\/images\/avatars\/[a-z0-9_-]+\.webp$/i.test(p.avatarImagePath)
                                ? p.avatarImagePath
                                : '';
                            return `
                                <div style="display:flex; justify-content:space-between; align-items:center; padding:0.55rem 0.75rem; border-radius:8px; background:${p.isAlive ? 'rgba(255,255,255,0.04)' : 'rgba(239,68,68,0.12)'}; border:1px solid rgba(255,255,255,0.09); opacity:${p.isAlive ? '1' : '0.6'};">
                                    <div style="display:flex; align-items:center; gap:0.55rem;">
                                        <span class="vk-player-avatar" data-avatar="${esc(safeAvatar)}" data-initial="${initial}" style="width:30px; height:30px; border-radius:50%; overflow:hidden; display:inline-flex; align-items:center; justify-content:center; flex-shrink:0; border:1px solid rgba(197,160,89,0.55); background:rgba(197,160,89,0.16); color:var(--gold-bright); font-weight:700; font-size:0.82rem;">${initial}</span>
                                        <div>
                                            <strong>${esc(p.name)}</strong> ${p.isBot ? '<span class="guest-pill">🤖 bot</span>' : ''} ${p.connectionId === state.hostConnectionId ? '👑' : ''}
                                            <div style="font-size:0.75rem; color:var(--text-muted);">
                                                ${state.phase === 'Lobby' ? (p.isReady ? T('✅ Hazır', '✅ Ready') : T('⏳ Bekliyor', '⏳ Waiting')) : (p.isAlive ? T('❤️ Hayatta', '❤️ Alive') : `💀 ${T('Elendi', 'Out')} (${esc(roleMeta[p.revealedRole]?.label || '?')})`)}${p.isConnected === false ? ` • 📴 ${T('Bağlantı koptu', 'Disconnected')}` : ''}
                                            </div>
                                        </div>
                                    </div>
                                    ${canNightAct ? `<button type="button" class="btn-ottoman-outline vk-night-btn" data-target="${esc(p.connectionId)}" style="padding:0.3rem 0.65rem; font-size:0.78rem;">${T('🎯 Seç', '🎯 Choose')}</button>` : ''}
                                    ${canVote ? `<button type="button" class="btn-divan-primary vk-vote-btn" data-target="${esc(p.connectionId)}" style="padding:0.3rem 0.65rem; font-size:0.78rem;">${T('🗳 Oy Ver', '🗳 Vote')}</button>` : ''}
                                </div>
                            `;
                        }).join('')}
                    </div>

                    <div style="display:flex; gap:0.5rem; flex-wrap:wrap; margin-top:0.85rem;">
                        ${state.phase === 'Lobby' ? `<button type="button" id="vkReadyBtn" class="btn-ottoman-outline">${T('✅ Hazırım / İptal', '✅ Ready / Cancel')}</button>` : ''}
                        ${state.phase === 'Lobby' && isHost ? `
                            <button type="button" class="btn-ottoman-outline vk-bot-btn" data-count="${botCount + 1}" ${state.players.length >= 12 ? 'disabled' : ''}>🤖 ${T('Bot ekle', 'Add bot')}</button>
                            <button type="button" class="btn-ottoman-outline vk-bot-btn" data-count="${botCount - 1}" ${botCount === 0 ? 'disabled' : ''}>${T('Bot çıkar', 'Remove bot')}</button>` : ''}
                        ${state.phase === 'Lobby' && isHost ? `<button type="button" id="vkStartBtn" class="btn-divan-primary">🌙 ${T('Oyunu Başlat (en az 4)', 'Start Game (min. 4)')}</button>` : ''}
                        ${state.phase === 'Night' && isHost ? `<button type="button" id="vkResolveNightBtn" class="btn-divan-primary">☀️ ${T('Geceyi Bitir', 'End the Night')}</button>` : ''}
                        ${state.phase === 'Day' && isHost ? `<button type="button" id="vkResolveDayBtn" class="btn-divan-primary">${T('⚖️ Oylamayı Sonuçlandır', '⚖️ Close the Vote')}</button>` : ''}
                        ${state.phase !== 'Ended' ? `<button type="button" id="vkLeaveBtn" class="btn-ottoman-outline">${T('🚪 Odadan Ayrıl', '🚪 Leave Room')}</button>` : ''}
                    </div>
                    ${botCount > 0 ? `<p style="margin:0.7rem 0 0; font-size:0.78rem; color:var(--text-muted);">${T('Botlu oyunlar istatistiklere sayılmaz.', 'Games with bots do not count towards your statistics.')}</p>` : ''}
                </div>

                <div>
                    <h4 style="margin:0 0 0.55rem; color:var(--gold-bright);">📜 ${T('Köy Günlüğü ve Sohbet', 'Village Log and Chat')}</h4>
                    <div id="vkLogBox" style="padding:0.65rem; border-radius:8px; background:rgba(0,0,0,0.28); max-height:150px; overflow-y:auto; font-size:0.82rem; margin-bottom:0.75rem;">
                        ${(state.logs || []).map((l) => `<div style="margin-bottom:0.3rem;">• ${esc(pick(l))}</div>`).join('')}
                    </div>
                    <div id="vkChatBox" style="padding:0.65rem; border-radius:8px; background:rgba(0,0,0,0.28); height:150px; overflow-y:auto; font-size:0.84rem; margin-bottom:0.5rem;">
                        ${chatMessages.map((m) => `<div style="margin-bottom:0.35rem;"><span style="color:var(--text-muted);font-size:0.75rem;">[${esc(m.time)}]</span> <strong style="color:var(--gold-bright);">${esc(m.sender)}:</strong> ${esc(m.text)}</div>`).join('')}
                    </div>
                    <div style="display:flex; gap:0.45rem;">
                        <input id="vkChatInput" class="divan-input" placeholder="${T('Köy sohbetine yaz...', 'Write to the village chat...')}" style="flex:1;" />
                        <button type="button" id="vkSendChatBtn" class="btn-ottoman-outline" style="padding:0.45rem 0.9rem;">${T('Gönder', 'Send')}</button>
                    </div>
                </div>
            </div>
        `;

        const chatInput = document.getElementById('vkChatInput');
        if (chatInput) {
            chatInput.value = draft;
            if (hadFocus) {
                chatInput.focus({ preventScroll: true });
                chatInput.setSelectionRange(caret, caret);
            }
        }
        ['vkChatBox', 'vkLogBox'].forEach((id) => {
            const box = document.getElementById(id);
            if (box) box.scrollTop = box.scrollHeight;
        });

        // Rol görseli varsa yüklemeyi dene, yoksa emoji fallback korunur
        if (myRoleImage && info) {
            const box = document.getElementById('vkRoleAvatarBox');
            if (box) {
                const img = new Image();
                img.src = myRoleImage;
                img.alt = info.label;
                img.style.width = '100%';
                img.style.height = '100%';
                img.style.objectFit = 'cover';
                img.onload = () => {
                    box.innerHTML = '';
                    box.appendChild(img);
                };
            }
        }

        // Oyuncu karakter avatarlarını yükle (kayıtlı değilse baş harf fallback korunur)
        document.querySelectorAll('.vk-player-avatar').forEach((holder) => {
            const avatarUrl = holder.getAttribute('data-avatar');
            if (!avatarUrl) return;
            const img = new Image();
            img.src = avatarUrl;
            img.alt = '';
            img.style.width = '100%';
            img.style.height = '100%';
            img.style.objectFit = 'cover';
            img.onload = () => {
                holder.textContent = '';
                holder.appendChild(img);
            };
        });

        ['vkNewGameBtn', 'vkLeaveBtn'].forEach((id) => {
            document.getElementById(id)?.addEventListener('click', () => {
                if (id === 'vkLeaveBtn' && state.phase !== 'Lobby' && !window.confirm(T('Oyundan ayrılmak istediğine emin misin? Geri dönemezsin.', 'Leave the game? You cannot come back.'))) return;
                clearSeat();
                const reload = () => window.location.reload();
                hub.invoke('LeaveRoom', state.code).then(reload, reload);
            });
        });
        document.getElementById('vkReadyBtn')?.addEventListener('click', () => call('ToggleReady', state.code));
        document.querySelectorAll('.vk-bot-btn').forEach((btn) => btn.addEventListener('click', () => call('SetBots', state.code, Number(btn.dataset.count))));
        document.getElementById('vkStartBtn')?.addEventListener('click', () => call('StartGame', state.code));
        document.getElementById('vkResolveNightBtn')?.addEventListener('click', () => call('ResolveNight', state.code));
        document.getElementById('vkResolveDayBtn')?.addEventListener('click', () => call('ResolveDayVote', state.code));

        document.querySelectorAll('.vk-night-btn').forEach((btn) => {
            btn.addEventListener('click', () => {
                const targetId = btn.getAttribute('data-target');
                if (targetId) call('SubmitNightAction', state.code, targetId);
            });
        });
        document.querySelectorAll('.vk-vote-btn').forEach((btn) => {
            btn.addEventListener('click', () => {
                const targetId = btn.getAttribute('data-target');
                if (targetId) call('CastVote', state.code, targetId);
            });
        });

        const sendChat = () => {
            const input = document.getElementById('vkChatInput');
            const txt = input?.value?.trim();
            if (!txt) return;
            call('SendChat', state.code, txt);
            if (input) input.value = '';
        };
        document.getElementById('vkSendChatBtn')?.addEventListener('click', sendChat);
        document.getElementById('vkChatInput')?.addEventListener('keydown', (e) => {
            if (e.key === 'Enter') sendChat();
        });
    }

    async function connect() {
        try {
            await hub.start();
        } catch {
            mount.innerHTML = `<div style="padding:1.5rem; text-align:center; color:#fca5a5;">${T('Canlı oyun sunucusuna bağlanılamadı, tekrar deneniyor…', 'Could not reach the live game server, trying again…')}</div>`;
            setTimeout(connect, 3000);
            return;
        }
        render();
        await resumeSeat();
    }

    connect();
})();
