/**
 * DİVAN MÜBAREZE - İleri Seviye Osmanlı-Türk Taktik Kart Savaş Motoru
 * Kurulum & PvP Davet/Kod Lobisi | Temiz Raunt/30sn Zamanlayıcı Kilidi | PC + Mobil Optimize
 */

document.addEventListener('DOMContentLoaded', () => {
    const mount = document.getElementById('gameBoardMount');
    const i18nEl = document.getElementById('divanGameI18n');
    const hostEl = document.getElementById('divanGameHost');
    if (!mount || !hostEl) return;

    const isAuthenticated = hostEl.dataset.isAuthenticated === 'true';
    const currentPlayerDisplayName = hostEl.dataset.playerName || '';
    const currentPlayerAvatarPath = hostEl.dataset.playerAvatar || '';

    let I18N = {};
    try {
        if (i18nEl && i18nEl.dataset.i18n) I18N = JSON.parse(i18nEl.dataset.i18n);
    } catch {
        I18N = {};
    }

    const t = (key, fallback) => (I18N[key] && I18N[key].length > 0 ? I18N[key] : fallback);
    const getCsrfToken = () => {
        const el = document.querySelector('input[name="__RequestVerificationToken"]');
        return el ? el.value : '';
    };
    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);
    const isMobileViewport = () => window.innerWidth <= 768;

    const DIFF_CONFIG = {
        apprentice: { label: t('Mubareze_Diff_Apprentice', 'Acemi'), multiplier: 0.85 },
        tactician: { label: t('Mubareze_Diff_Tactician', 'Serdar'), multiplier: 1.15 },
        grandmaster: { label: t('Mubareze_Diff_Grandmaster', 'Veziriazam'), multiplier: 1.50 }
    };

    const GEOGRAPHIES = ['MountainPass', 'SwampMarsh', 'MistyValley', 'OpenSteppe'];
    const HISTORICAL_SCENARIOS = [
        {
            key: 'plevne_defense',
            icon: '🛡',
            titleKey: 'Mubareze_Scenario_Plevne_Title',
            titleFallback: 'Plevne Müdafaası',
            descKey: 'Mubareze_Scenario_Plevne_Desc',
            descFallback: 'Sarp Geçit üzerinde 8 savunma kartıyla 10 kartlık düşman taarruzunu 2 tur durdur!',
            geography: 'MountainPass',
            geoMode: 'FixedPerMatch',
            difficulty: 'tactician',
            bonusMultiplier: 1.25,
            guaranteedCards: ['has_oda_muhafizi', 'yeniceri_ortasi', 'balyemez_topu', 'mehter_takimi'],
            playerHandSize: 8,
            aiHandSize: 10
        },
        {
            key: 'vienna_siege',
            icon: '💣',
            titleKey: 'Mubareze_Scenario_Vienna_Title',
            titleFallback: 'Viyana Kuşatması',
            descKey: 'Mubareze_Scenario_Vienna_Desc',
            descFallback: 'Puslu Vadi altında ağır topçu bataryalarıyla (Şahi + Balyemez + Humbaracı) surları yar!',
            geography: 'MistyValley',
            geoMode: 'FixedPerMatch',
            difficulty: 'grandmaster',
            bonusMultiplier: 1.45,
            guaranteedCards: ['sahi_topu', 'balyemez_topu', 'humbaraci_birligi', 'lagimci_ocagi'],
            playerHandSize: 9,
            aiHandSize: 10
        },
        {
            key: 'mohacs_charge',
            icon: '🐎',
            titleKey: 'Mubareze_Scenario_Mohacs_Title',
            titleFallback: 'Mohaç Akını',
            descKey: 'Mubareze_Scenario_Mohacs_Desc',
            descFallback: 'Açık Bozkırda süvari ve akıncı öncüleriyle yüksek kritik bonusunu kullanarak zafer kazan!',
            geography: 'OpenSteppe',
            geoMode: 'FixedPerMatch',
            difficulty: 'tactician',
            bonusMultiplier: 1.30,
            guaranteedCards: ['delibasi_suvarisi', 'timarli_sipahi', 'akinci_beyi', 'mehter_takimi'],
            playerHandSize: 9,
            aiHandSize: 10
        }
    ];
    let activeScenario = null;
    const ROWS = ['melee', 'ranged', 'siege'];
    const IMG_BASE = '/images/games/mubareze/';

    const CARD_TEMPLATES = [
        // Piyade (Melee) - 6 kart
        { id: 'azap_neferi', img: 'azap-neferi.webp', row: 'melee', role: 'infantry', power: 4, ability: 'none', isHero: false, critChance: 15, critDamage: 2, maxCooldown: 0, count: 2 },
        { id: 'sekban_bolugu', img: 'sekban-bolugu.webp', row: 'melee', role: 'infantry', power: 5, ability: 'none', isHero: false, critChance: 18, critDamage: 2, maxCooldown: 0, count: 2 },
        { id: 'yeniceri_ortasi', img: 'yeniceri-ortasi.webp', row: 'melee', role: 'infantry', power: 7, ability: 'none', isHero: false, critChance: 22, critDamage: 3, maxCooldown: 0, count: 1 },
        { id: 'has_oda_muhafizi', img: 'has-oda-muhafizi.webp', row: 'melee', role: 'infantry', power: 10, ability: 'hero', isHero: true, critChance: 25, critDamage: 3, maxCooldown: 0, count: 1 },

        // Okçu (Ranged) - 5 kart
        { id: 'yaya_kemankes', img: 'yaya-kemankes.webp', row: 'ranged', role: 'ranged', power: 4, ability: 'none', isHero: false, critChance: 20, critDamage: 2, maxCooldown: 0, count: 2 },
        { id: 'timarli_sipahi', img: 'timarli-sipahi.webp', row: 'ranged', role: 'cavalry', power: 6, ability: 'none', isHero: false, critChance: 24, critDamage: 3, maxCooldown: 0, count: 1 },
        { id: 'solak_muhafizlari', img: 'solak-muhafizlari.webp', row: 'ranged', role: 'ranged', power: 8, ability: 'none', isHero: false, critChance: 25, critDamage: 3, maxCooldown: 0, count: 1 },
        { id: 'delibasi_suvarisi', img: 'delibasi-suvarisi.webp', row: 'ranged', role: 'cavalry', power: 10, ability: 'hero', isHero: true, critChance: 28, critDamage: 4, maxCooldown: 0, count: 1 },

        // Topçu & Kuşatma (Siege) - 4 kart
        { id: 'lagimci_ocagi', img: 'lagimci-ocagi.webp', row: 'siege', role: 'siege', power: 5, ability: 'none', isHero: false, critChance: 15, critDamage: 2, maxCooldown: 1, count: 1 },
        { id: 'humbaraci_birligi', img: 'humbaraci-birligi.webp', row: 'siege', role: 'siege', power: 6, ability: 'none', isHero: false, critChance: 18, critDamage: 2, maxCooldown: 2, count: 1 },
        { id: 'balyemez_topu', img: 'balyemez-topu.webp', row: 'siege', role: 'siege', power: 8, ability: 'none', isHero: false, critChance: 20, critDamage: 3, maxCooldown: 2, count: 1 },
        { id: 'sahi_topu', img: 'sahi-topu.webp', row: 'siege', role: 'siege', power: 10, ability: 'hero', isHero: true, critChance: 25, critDamage: 4, maxCooldown: 2, count: 1 },

        // Özel Yetenekli Kartlar - 5 kart
        { id: 'akinci_beyi', img: 'akinci-beyi.webp', row: 'ranged', role: 'cavalry', power: 4, ability: 'spy', isHero: false, critChance: 18, critDamage: 2, maxCooldown: 0, count: 1 },
        { id: 'ulak', img: 'ulak.webp', row: 'melee', role: 'support', power: 2, ability: 'spy', isHero: false, critChance: 15, critDamage: 1, maxCooldown: 0, count: 1 },
        { id: 'ordu_cerrahi', img: 'ordu-cerrahi.webp', row: 'ranged', role: 'support', power: 3, ability: 'medic', isHero: false, critChance: 15, critDamage: 2, maxCooldown: 0, count: 1 },
        { id: 'mehter_takimi', img: 'mehter-takimi.webp', row: 'special', role: 'support', power: 0, ability: 'horn', isHero: false, critChance: 0, critDamage: 0, maxCooldown: 0, count: 2 },

        // Hava Durumu - 4 kart
        { id: 'balkan_ayazi', img: 'balkan-ayazi.webp', row: 'weather', role: 'support', power: 0, ability: 'weather_melee', isHero: false, critChance: 0, critDamage: 0, maxCooldown: 0, count: 1 },
        { id: 'bogaz_sisi', img: 'bogaz-sisi.webp', row: 'weather', role: 'support', power: 0, ability: 'weather_ranged', isHero: false, critChance: 0, critDamage: 0, maxCooldown: 0, count: 1 },
        { id: 'saganak_yagmur', img: 'saganak-yagmur.webp', row: 'weather', role: 'support', power: 0, ability: 'weather_siege', isHero: false, critChance: 0, critDamage: 0, maxCooldown: 0, count: 1 },
        { id: 'gunesli_sancak', img: 'gunesli-sancak.webp', row: 'weather', role: 'support', power: 0, ability: 'clear_weather', isHero: false, critChance: 0, critDamage: 0, maxCooldown: 0, count: 1 }
    ];

    const cardName = (c) => t(`Mubareze_Card_${c.id}`, c.id.replace(/_/g, ' '));
    const roleLabel = (role) => t(`Mubareze_Role_${role}`, role);
    const geoLabel = (geo) => t(`Mubareze_Geo_${geo}`, geo);
    const geoDesc = (geo) => t(`Mubareze_Geo_${geo}_Desc`, '');

    const rowIcon = (row) => (row === 'melee' ? '⚔' : row === 'ranged' ? '🏹' : row === 'siege' ? '💣' : row === 'weather' ? '☁' : '🎺');
    const abilityIcon = (ab) => (ab === 'hero' ? '★' : ab === 'spy' ? '👁' : ab === 'medic' ? '✚' : ab === 'horn' ? '🎺' : ab === 'clear_weather' ? '☀' : (ab || '').startsWith('weather_') ? '❄' : '');
    const rowLabel = (row) => (row === 'melee' ? t('Mubareze_Row_Melee', 'Piyade Hattı') : row === 'ranged' ? t('Mubareze_Row_Ranged', 'Okçu Hattı') : t('Mubareze_Row_Siege', 'Topçu & Kuşatma Hattı'));

    const shuffle = (arr) => {
        for (let i = arr.length - 1; i > 0; i--) {
            const j = Math.floor(Math.random() * (i + 1));
            [arr[i], arr[j]] = [arr[j], arr[i]];
        }
        return arr;
    };

    const getGeographyPowerMod = (card, geo) => {
        if (!card || card.power <= 0) return 0;
        const r = card.role || 'infantry';
        if (geo === 'MountainPass') return r === 'cavalry' ? -2 : (r === 'infantry' || r === 'ranged' ? 1 : 0);
        if (geo === 'SwampMarsh') return (r === 'siege' || r === 'cavalry') ? -2 : (r === 'infantry' || r === 'support' ? 1 : 0);
        if (geo === 'MistyValley') return r === 'ranged' ? -2 : (r === 'infantry' || r === 'support' ? 1 : 0);
        if (geo === 'OpenSteppe') return r === 'cavalry' ? 2 : (r === 'siege' ? 1 : 0);
        return 0;
    };

    const getEffectiveCritChance = (card, geo) => {
        if (!card || !card.critChance) return 0;
        const r = card.role || 'infantry';
        let mod = 0;
        if (geo === 'MountainPass') mod = r === 'cavalry' ? -10 : (r === 'infantry' || r === 'ranged' ? 5 : 0);
        else if (geo === 'SwampMarsh') mod = (r === 'siege' || r === 'cavalry') ? -8 : 5;
        else if (geo === 'MistyValley') mod = r === 'ranged' ? -12 : 8;
        else if (geo === 'OpenSteppe') mod = r === 'cavalry' ? 12 : (r === 'siege' ? 8 : 0);
        return Math.max(5, Math.min(85, card.critChance + mod));
    };

    // --- Merkezi Durum & Epoch Tabanlı Zamanlayıcı Kontrolü ---
    let viewMode = 'setup'; // 'setup' | 'game'
    let setupTab = 'ai'; // 'ai' | 'pvp'
    let playMode = 'ai'; // 'ai' | 'pvp'

    let currentDiffKey = (hostEl.dataset.defaultDifficulty && DIFF_CONFIG[hostEl.dataset.defaultDifficulty])
        ? hostEl.dataset.defaultDifficulty
        : 'apprentice';
    let selectedGeoMode = 'FixedPerMatch';
    let selectedPreferredGeo = 'Random';

    let state = null;
    let pvpState = null;
    let activePvpMatchId = null;
    let waitingInviteMatch = null;
    // Açık meydan okuma: kutu, şu an bekliyor muyuz, beklemeye başlarken zaten süren maçlar
    let openRoomsEl = null;
    let waitingOpen = false;
    let knownActiveMatches = null;
    let pvpPendingHornCard = null;
    let selectedMobileCard = null;
    let lastTimeoutPollVersion = -1;

    let matchToken = 0;
    let turnEpoch = 0;
    let actionLock = false;
    let lastPvpTimeoutPollAt = 0;
    let pendingTimeouts = [];
    let turnTimerId = null;
    let pvpPollTimer = null;
    let lobbyPollTimer = null;

    const activeGeography = () => (playMode === 'pvp' && pvpState ? pvpState.currentGeography : (state ? state.geography : 'OpenSteppe'));

    const cardAbilityDesc = (card) => {
        const base = (() => {
            switch (card.ability) {
                case 'hero': return t('Mubareze_Ability_Hero', 'Kahraman: Hava durumu ve özel etkilerden etkilenmez.');
                case 'spy': return t('Mubareze_Ability_Spy', 'Casus: Rakip sahaya oynanır, size desteden 2 yeni kart çektirir.');
                case 'medic': return t('Mubareze_Ability_Medic', 'Hekim: Mezarlıktaki kahraman olmayan bir birliği sahaya geri çağırır.');
                case 'horn': return t('Mubareze_Ability_Horn', 'Komutan Borusu: Seçilen hattaki kahraman olmayan birliklerin gücünü 2 katına çıkarır.');
                case 'weather_melee': return t('Mubareze_Ability_WeatherMelee', 'İklim: Piyade hattındaki kahraman olmayan birliklerin gücünü 1\'e düşürür.');
                case 'weather_ranged': return t('Mubareze_Ability_WeatherRanged', 'İklim: Okçu hattındaki kahraman olmayan birliklerin gücünü 1\'e düşürür.');
                case 'weather_siege': return t('Mubareze_Ability_WeatherSiege', 'İklim: Topçu hattındaki kahraman olmayan birliklerin gücünü 1\'e düşürür.');
                case 'clear_weather': return t('Mubareze_Ability_ClearWeather', 'Güneşli Sancak: Sahadaki tüm hava durumu etkilerini temizler.');
                default: return t('Mubareze_Ability_Unit', 'Standart Birlik: Kendi savaş hattına doğrudan savaş gücü ekler.');
            }
        })();
        const cdNote = card.maxCooldown > 0 ? ` | ${t('Mubareze_CooldownLabel', 'Bekleme')}: ${card.maxCooldown} tur` : '';
        const critNote = card.critChance > 0 ? ` | ⚡ %${getEffectiveCritChance(card, activeGeography())} (+${card.critDamage})` : '';
        return `[${roleLabel(card.role || 'infantry')}] ${base}${critNote}${cdNote}`;
    };

    const scheduleTimeout = (fn, delayMs) => {
        const tok = matchToken;
        const id = setTimeout(() => {
            pendingTimeouts = pendingTimeouts.filter((x) => x !== id);
            if (tok !== matchToken) return;
            fn();
        }, delayMs);
        pendingTimeouts.push(id);
        return id;
    };

    const clearPendingTimeouts = () => {
        pendingTimeouts.forEach((id) => clearTimeout(id));
        pendingTimeouts = [];
    };

    const stopTurnTimer = () => {
        turnEpoch++;
        if (turnTimerId) {
            clearInterval(turnTimerId);
            turnTimerId = null;
        }
    };

    const stopPvpPolling = () => {
        if (pvpPollTimer) {
            clearInterval(pvpPollTimer);
            pvpPollTimer = null;
        }
    };

    const stopLobbyPolling = () => {
        if (lobbyPollTimer) {
            clearInterval(lobbyPollTimer);
            lobbyPollTimer = null;
        }
    };

    const startTurnTimer = () => {
        stopTurnTimer();
        const myEpoch = turnEpoch;

        turnTimerId = setInterval(() => {
            if (myEpoch !== turnEpoch) {
                clearInterval(turnTimerId);
                turnTimerId = null;
                return;
            }
            if (document.hidden || viewMode !== 'game') return;

            if (playMode === 'ai') {
                if (!state || state.isMatchOver || state.phase !== 'playing') {
                    stopTurnTimer();
                    return;
                }
                state.elapsedSeconds++;
                // Yalnızca oyuncunun aktif sırası iken 30 sn geri say!
                if (state.turn === 'player' && !state.player.passed) {
                    state.turnRemainingSeconds = Math.max(0, state.turnRemainingSeconds - 1);
                    updateTimerDisplay(state.turnRemainingSeconds, false);
                    if (state.turnRemainingSeconds <= 0) {
                        // ÖNCE geçerlilik ve kilit kontrolü yap; SONRA zamanlayıcıyı durdur (turnEpoch++ önce çağrılırsa kontrol her zaman başarısız olurdu!)
                        if (myEpoch !== turnEpoch || actionLock || !state || state.isMatchOver || state.phase !== 'playing' || state.turn !== 'player') {
                            stopTurnTimer();
                            return;
                        }
                        actionLock = true;
                        stopTurnTimer();
                        state.player.passed = true;
                        state.pendingHornCard = null;
                        selectedMobileCard = null;
                        appendAiLog(`⏱ ${t('Mubareze_TimeoutNotice', '30 sn süre doldu! Otomatik pas geçildi.')}`);
                        showRoundBanner(`⏱ ${t('Mubareze_TimeoutNotice', '30 sn süre doldu!')}`);
                        afterAiModeAction('player');
                    }
                }
            } else if (playMode === 'pvp') {
                if (!pvpState || pvpState.status !== 'Active') {
                    stopTurnTimer();
                    return;
                }
                pvpState.turnRemainingSeconds = Math.max(0, pvpState.turnRemainingSeconds - 1);
                updateTimerDisplay(pvpState.turnRemainingSeconds, false);
                if (pvpState.turnRemainingSeconds <= 0) {
                    const nowMs = Date.now();
                    if (pvpState.isMyTurn && !pvpState.myPassed && !actionLock && lastTimeoutPollVersion !== pvpState.stateVersion) {
                        // Sıra bizdeyken 30 sn doldu: sunucuya yetkili otomatik pas gönder
                        lastTimeoutPollVersion = pvpState.stateVersion;
                        lastPvpTimeoutPollAt = nowMs;
                        sendPvpMove({ moveType: 'Pass', expectedStateVersion: pvpState.stateVersion });
                    } else if (nowMs - lastPvpTimeoutPollAt >= 1500) {
                        // Rakip sırası dolduysa veya ağ gecikmesi olduysa sunucu authoritative timeout'unu düzenli sorgula
                        lastPvpTimeoutPollAt = nowMs;
                        pollPvpMatch();
                    }
                }
            }
        }, 1000);
    };

    let uidCounter = 1;
    const createDeck = () => {
        const deck = [];
        CARD_TEMPLATES.forEach((tpl) => {
            for (let i = 0; i < tpl.count; i++) {
                deck.push({ ...tpl, uid: uidCounter++, damageTaken: 0, moraleBonus: 0, cooldownLeft: 0 });
            }
        });
        return shuffle(deck);
    };

    const createFreshSide = () => ({
        deck: createDeck(),
        hand: [],
        graveyard: [],
        rows: { melee: [], ranged: [], siege: [] },
        horns: { melee: false, ranged: false, siege: false },
        gems: 2,
        passed: false,
        nizamUsedThisRound: false,
        nizamActive: false
    });

    const drawCards = (side, count) => {
        for (let i = 0; i < count; i++) {
            if (side.deck.length > 0) side.hand.push(side.deck.pop());
        }
    };

    const getEffectiveCardPower = (card, sideHorns, weatherObj, geo, rowName) => {
        if (!card || card.power <= 0) return 0;
        if (card.isHero) return Math.max(1, card.power + (card.moraleBonus || 0));
        let p = weatherObj[rowName] ? 1 : card.power;
        p += getGeographyPowerMod(card, geo);
        p += (card.moraleBonus || 0) - (card.damageTaken || 0);
        p = Math.max(1, p);
        if (sideHorns[rowName]) p *= 2;
        return p;
    };

    const getRowPower = (rowCards, sideHorns, weatherObj, geo, rowName) =>
        rowCards.reduce((sum, c) => sum + getEffectiveCardPower(c, sideHorns, weatherObj, geo, rowName), 0);

    const getTotalPower = (rowsObj, hornsObj, weatherObj, geo) =>
        ROWS.reduce((sum, r) => sum + getRowPower(rowsObj[r] || [], hornsObj, weatherObj, geo, r), 0);

    // =========================================================================
    // DOM İSKELETİ
    // =========================================================================
    mount.textContent = '';
    const rootEl = document.createElement('div');
    rootEl.className = 'mub-root';

    // Senaryo ve coğrafya görselleri (wwwroot/images/divan); dosya yoksa sade görünüm kalır
    let sceneImages = {};
    try { sceneImages = JSON.parse(document.getElementById('divanGameHost')?.dataset.images || '{}'); } catch { /* sade görünüm */ }

    // 1. Oyun Öncesi Kurulum & PvP Davet Lobisi Ekranı
    const setupScreenEl = document.createElement('div');
    setupScreenEl.className = 'mub-setup-screen';

    // 2. Aktif Savaş Sahnesi Kapsayıcısı
    const gameStageWrap = document.createElement('div');
    gameStageWrap.style.cssText = 'display: none; flex-direction: column; gap: 0.65rem;';

    const geoBannerEl = document.createElement('div');
    geoBannerEl.className = 'mub-geo-banner';

    const topbarEl = document.createElement('div');
    topbarEl.className = 'mub-topbar';
    const turnBannerEl = document.createElement('div');
    turnBannerEl.className = 'mub-turn-banner';
    const topActionsEl = document.createElement('div');
    topActionsEl.className = 'mub-topbar-actions';

    const roundBadgeEl = document.createElement('span');
    roundBadgeEl.className = 'badge-ottoman';

    const turnTimerPillEl = document.createElement('span');
    turnTimerPillEl.className = 'mub-turn-timer';
    turnTimerPillEl.textContent = '⏱ 30s';

    const nizamBtn = document.createElement('button');
    nizamBtn.type = 'button';
    nizamBtn.className = 'mub-nizam-btn';

    const passBtn = document.createElement('button');
    passBtn.type = 'button';
    passBtn.className = 'btn-ottoman-outline mub-pass-desktop';
    passBtn.style.cssText = 'padding: 0.36rem 0.85rem; font-size: 0.84rem; border-color: var(--danger-rose); color: var(--danger-rose) !important;';
    passBtn.textContent = t('Mubareze_PassBtn', 'Pas Geç');

    const backSetupBtn = document.createElement('button');
    backSetupBtn.type = 'button';
    backSetupBtn.className = 'btn-ottoman-outline';
    backSetupBtn.style.cssText = 'padding: 0.36rem 0.82rem; font-size: 0.82rem;';
    backSetupBtn.textContent = `← ${t('Mubareze_Setup_BackToSetup', 'Kurulum / Lobi')}`;

    const newMatchBtn = document.createElement('button');
    newMatchBtn.type = 'button';
    newMatchBtn.className = 'btn-ottoman-outline';
    newMatchBtn.style.cssText = 'padding: 0.36rem 0.82rem; font-size: 0.82rem;';
    newMatchBtn.textContent = `↻ ${t('Mubareze_NewMatch', 'Yeni Maç')}`;

    topActionsEl.appendChild(roundBadgeEl);
    topActionsEl.appendChild(turnTimerPillEl);
    topActionsEl.appendChild(nizamBtn);
    topActionsEl.appendChild(passBtn);
    topActionsEl.appendChild(newMatchBtn);
    topActionsEl.appendChild(backSetupBtn);
    topbarEl.appendChild(turnBannerEl);
    topbarEl.appendChild(topActionsEl);

    // Mobil Kompakt Özet Şeridi
    const mobileHudEl = document.createElement('div');
    mobileHudEl.className = 'mub-mobile-hud';

    // Ana Savaş Alanı
    const arenaEl = document.createElement('div');
    arenaEl.className = 'mub-arena';

    const sidebarEl = document.createElement('div');
    sidebarEl.className = 'mub-sidebar';

    const oppCmdBox = document.createElement('div');
    oppCmdBox.className = 'mub-commander-box';

    const weatherBox = document.createElement('div');
    weatherBox.className = 'mub-weather-box';

    const inspectorBox = document.createElement('div');
    inspectorBox.className = 'mub-inspector';
    const inspNameEl = document.createElement('div');
    inspNameEl.className = 'mub-inspector-name';
    inspNameEl.textContent = t('Mubareze_Title', 'Mübareze');
    const inspDescEl = document.createElement('div');
    inspDescEl.className = 'mub-inspector-desc';
    inspDescEl.textContent = t('Mubareze_Subtitle', 'Osmanlı-Türk Ordusu Taktik Kart Savaşı (3 Tur)');
    inspectorBox.appendChild(inspNameEl);
    inspectorBox.appendChild(inspDescEl);

    const battleLogEl = document.createElement('div');
    battleLogEl.className = 'mub-log-box';

    const playerCmdBox = document.createElement('div');
    playerCmdBox.className = 'mub-commander-box';

    sidebarEl.appendChild(oppCmdBox);
    sidebarEl.appendChild(weatherBox);
    sidebarEl.appendChild(inspectorBox);
    sidebarEl.appendChild(battleLogEl);
    sidebarEl.appendChild(playerCmdBox);

    const boardEl = document.createElement('div');
    boardEl.className = 'mub-board';

    arenaEl.appendChild(sidebarEl);
    arenaEl.appendChild(boardEl);

    // Oyuncu Eli + Mobil Önizleme + Mobil Başparmak Aksiyon Barı
    const handPanelEl = document.createElement('div');
    handPanelEl.className = 'mub-hand-panel';

    const mobilePreviewEl = document.createElement('div');
    mobilePreviewEl.className = 'mub-mobile-preview';

    const handHeaderEl = document.createElement('div');
    handHeaderEl.className = 'mub-hand-header';
    const handCardsEl = document.createElement('div');
    handCardsEl.className = 'mub-hand-cards';

    const mobileThumbBarEl = document.createElement('div');
    mobileThumbBarEl.className = 'mub-mobile-thumbbar';
    const mobileNizamBtn = document.createElement('button');
    mobileNizamBtn.type = 'button';
    mobileNizamBtn.className = 'mub-nizam-btn';
    const mobilePassBtn = document.createElement('button');
    mobilePassBtn.type = 'button';
    mobilePassBtn.className = 'btn-ottoman-outline';
    mobilePassBtn.style.cssText = 'border-color: var(--danger-rose); color: var(--danger-rose) !important;';
    mobilePassBtn.textContent = `🏳 ${t('Mubareze_PassBtn', 'Pas Geç')}`;
    mobileThumbBarEl.appendChild(mobileNizamBtn);
    mobileThumbBarEl.appendChild(mobilePassBtn);

    handPanelEl.appendChild(mobilePreviewEl);
    handPanelEl.appendChild(handHeaderEl);
    handPanelEl.appendChild(handCardsEl);
    handPanelEl.appendChild(mobileThumbBarEl);

    gameStageWrap.appendChild(geoBannerEl);
    gameStageWrap.appendChild(topbarEl);
    gameStageWrap.appendChild(mobileHudEl);
    gameStageWrap.appendChild(arenaEl);
    gameStageWrap.appendChild(handPanelEl);

    rootEl.appendChild(setupScreenEl);
    rootEl.appendChild(gameStageWrap);
    mount.appendChild(rootEl);

    // Overlay Modal & Toast
    const overlayEl = document.createElement('div');
    overlayEl.className = 'mub-overlay';
    const overlayBox = document.createElement('div');
    overlayBox.className = 'divan-corner-box ottoman-frame mub-overlay-box';
    overlayEl.appendChild(overlayBox);
    document.body.appendChild(overlayEl);

    const roundToastEl = document.createElement('div');
    roundToastEl.className = 'mub-round-toast';
    document.body.appendChild(roundToastEl);

    const showRoundBanner = (text, ms = 1600) => {
        roundToastEl.textContent = text;
        roundToastEl.classList.add('show');
        scheduleTimeout(() => roundToastEl.classList.remove('show'), ms);
    };

    const updateTimerDisplay = (seconds, isStopped) => {
        if (isStopped) {
            turnTimerPillEl.textContent = `⏱ ${t('Mubareze_MatchEnded', 'Maç Sona Erdi')}`;
            turnTimerPillEl.classList.remove('is-urgent');
            turnTimerPillEl.classList.add('is-stopped');
            return;
        }
        const s = Math.max(0, seconds);
        turnTimerPillEl.textContent = `⏱ ${t('Mubareze_TurnTimer', 'Sıra')}: ${s}s`;
        turnTimerPillEl.classList.remove('is-stopped');
        turnTimerPillEl.classList.toggle('is-urgent', s <= 8);
    };

    const inspectCard = (card) => {
        if (!card) return;
        const pwrText = card.power > 0 ? ` (${card.power})` : '';
        inspNameEl.textContent = `${cardName(card)}${pwrText}`;
        inspDescEl.textContent = cardAbilityDesc(card);
    };

    const renderMobilePreview = (onPlaySelected) => {
        mobilePreviewEl.textContent = '';
        if (!selectedMobileCard || !isMobileViewport()) {
            mobilePreviewEl.classList.remove('show');
            return;
        }
        mobilePreviewEl.classList.add('show');
        const info = document.createElement('div');
        info.className = 'mub-mobile-preview-info';
        const title = document.createElement('div');
        title.className = 'mub-mobile-preview-title';
        title.textContent = `${cardName(selectedMobileCard)}${selectedMobileCard.power > 0 ? ` (${selectedMobileCard.power})` : ''}`;
        const desc = document.createElement('div');
        desc.className = 'mub-mobile-preview-desc';
        desc.textContent = cardAbilityDesc(selectedMobileCard);
        info.appendChild(title);
        info.appendChild(desc);

        const acts = document.createElement('div');
        acts.style.cssText = 'display:flex; gap:0.4rem; align-items:center; flex-shrink:0;';

        const playBtn = document.createElement('button');
        playBtn.type = 'button';
        playBtn.className = 'btn-divan-primary';
        playBtn.style.cssText = 'padding:0.48rem 0.9rem; font-size:0.84rem;';
        playBtn.textContent = `⚔ ${t('Mubareze_PlayCardBtn', 'Kartı Oyna')}`;
        playBtn.addEventListener('click', () => {
            const c = selectedMobileCard;
            selectedMobileCard = null;
            mobilePreviewEl.classList.remove('show');
            if (c && typeof onPlaySelected === 'function') onPlaySelected(c);
        });

        const closeBtn = document.createElement('button');
        closeBtn.type = 'button';
        closeBtn.className = 'btn-ottoman-outline';
        closeBtn.style.cssText = 'padding:0.42rem 0.6rem; font-size:0.84rem;';
        closeBtn.textContent = '✕';
        closeBtn.addEventListener('click', () => {
            selectedMobileCard = null;
            mobilePreviewEl.classList.remove('show');
            if (playMode === 'ai') renderAiGame();
            else renderPvpGame();
        });

        acts.appendChild(playBtn);
        acts.appendChild(closeBtn);
        mobilePreviewEl.appendChild(info);
        mobilePreviewEl.appendChild(acts);
    };

    const renderMobileHud = (oppName, oppPower, oppGems, oppPassed, myName, myPower, myGems, myPassed, roundNum) => {
        mobileHudEl.textContent = '';

        const makeGemsStr = (gems, isPlayer) => {
            let s = '';
            for (let i = 0; i < 2; i++) s += i < gems ? (isPlayer ? '🟢' : '🔴') : '⚫';
            return s;
        };

        const left = document.createElement('div');
        left.className = 'mub-mobile-hud-side';
        const lName = document.createElement('div');
        lName.style.cssText = 'font-weight:700; color:var(--text-white); white-space:nowrap; overflow:hidden; text-overflow:ellipsis;';
        lName.textContent = oppName + (oppPassed ? ' (PAS)' : '');
        const lMeta = document.createElement('div');
        lMeta.innerHTML = '';
        lMeta.textContent = `${makeGemsStr(oppGems, false)}  `;
        const lScore = document.createElement('span');
        lScore.className = 'mub-mobile-hud-score';
        lScore.textContent = String(oppPower);
        lMeta.appendChild(lScore);
        left.appendChild(lName);
        left.appendChild(lMeta);

        const mid = document.createElement('div');
        mid.style.cssText = 'text-align:center; font-size:0.74rem; color:var(--gold-bright); font-weight:700;';
        mid.textContent = `T${roundNum}/3`;

        const right = document.createElement('div');
        right.className = 'mub-mobile-hud-side is-right';
        const rName = document.createElement('div');
        rName.style.cssText = 'font-weight:700; color:var(--text-white); white-space:nowrap; overflow:hidden; text-overflow:ellipsis;';
        rName.textContent = (myPassed ? '(PAS) ' : '') + myName;
        const rMeta = document.createElement('div');
        const rScore = document.createElement('span');
        rScore.className = 'mub-mobile-hud-score';
        rScore.textContent = String(myPower);
        rMeta.appendChild(rScore);
        rMeta.appendChild(document.createTextNode(`  ${makeGemsStr(myGems, true)}`));
        right.appendChild(rName);
        right.appendChild(rMeta);

        mobileHudEl.appendChild(left);
        mobileHudEl.appendChild(mid);
        mobileHudEl.appendChild(right);
    };

    const createCardElement = (card, options = {}) => {
        const {
            isHand = false,
            sideHorns = null,
            weatherObj = null,
            geo = 'OpenSteppe',
            rowName = null,
            disabled = false,
            canFireArtillery = false,
            isSelected = false,
            onClick = null
        } = options;

        const el = document.createElement('div');
        el.className = 'mub-card';
        if (card.isHero) el.classList.add('is-hero');
        if (isHand) el.classList.add('is-hand-card');
        if (disabled) el.classList.add('is-disabled');
        if (canFireArtillery) el.classList.add('is-cannon-ready');
        if (isSelected) el.classList.add('is-selected');

        const artWrap = document.createElement('div');
        artWrap.className = 'mub-card-art';
        const img = document.createElement('img');
        img.src = `${IMG_BASE}${card.img}`;
        img.alt = cardName(card);
        img.decoding = 'async';
        img.loading = isHand ? 'eager' : 'lazy';
        img.addEventListener('error', () => {
            img.remove();
            const fb = document.createElement('span');
            fb.className = 'mub-card-fallback';
            fb.textContent = '۞';
            artWrap.appendChild(fb);
        });
        artWrap.appendChild(img);

        const footer = document.createElement('div');
        footer.className = 'mub-card-footer';

        const nameEl = document.createElement('div');
        nameEl.className = 'mub-card-name';
        nameEl.textContent = cardName(card);
        nameEl.title = cardName(card);

        const metaEl = document.createElement('div');
        metaEl.className = 'mub-card-meta';

        const powerPill = document.createElement('span');
        powerPill.className = 'mub-power-pill';
        if (card.power > 0) {
            const effPower = (sideHorns && weatherObj && rowName)
                ? getEffectiveCardPower(card, sideHorns, weatherObj, geo, rowName)
                : Math.max(1, card.power + getGeographyPowerMod(card, geo));
            powerPill.textContent = String(effPower);
            if (card.isHero) powerPill.classList.add('is-hero');
            else if (effPower > card.power) powerPill.classList.add('is-buffed');
            else if (effPower < card.power) powerPill.classList.add('is-debuffed');
        } else {
            powerPill.textContent = abilityIcon(card.ability) || '✦';
        }

        const iconsEl = document.createElement('span');
        iconsEl.className = 'mub-card-icons';
        const abIcon = abilityIcon(card.ability);
        iconsEl.textContent = `${rowIcon(card.row)}${abIcon ? ' ' + abIcon : ''}`;

        metaEl.appendChild(powerPill);
        metaEl.appendChild(iconsEl);

        const subMeta = document.createElement('div');
        subMeta.className = 'mub-card-submeta';

        const critSpan = document.createElement('span');
        critSpan.textContent = card.critChance > 0 ? `⚡${getEffectiveCritChance(card, geo)}%` : roleLabel(card.role || 'support').slice(0, 8);
        subMeta.appendChild(critSpan);

        if (card.maxCooldown > 0) {
            const cdSpan = document.createElement('span');
            cdSpan.className = 'mub-cd-pill';
            if (!isHand && card.cooldownLeft > 0) {
                cdSpan.textContent = `⏳${card.cooldownLeft}`;
                cdSpan.title = `${t('Mubareze_CooldownLabel', 'Bekleme')}: ${card.cooldownLeft}`;
            } else if (!isHand && card.cooldownLeft === 0 && canFireArtillery) {
                cdSpan.classList.add('is-ready');
                cdSpan.textContent = '🔥';
                cdSpan.title = t('Mubareze_ArtilleryReady', 'Ateş Et');
            } else {
                cdSpan.textContent = `CD:${card.maxCooldown}`;
            }
            subMeta.appendChild(cdSpan);
        }

        footer.appendChild(nameEl);
        footer.appendChild(metaEl);
        footer.appendChild(subMeta);

        el.appendChild(artWrap);
        el.appendChild(footer);

        el.addEventListener('mouseenter', () => inspectCard(card));
        if (typeof onClick === 'function' && !disabled) {
            el.addEventListener('click', () => onClick(card));
        }

        return el;
    };

    const renderGeoBanner = (geo, geoMode) => {
        geoBannerEl.textContent = '';
        boardEl.classList.toggle('has-scene', Boolean(sceneImages[geo]));
        boardEl.style.setProperty('--sahne', sceneImages[geo] ? `url("${sceneImages[geo]}")` : 'none');
        const left = document.createElement('div');
        const nameSpan = document.createElement('span');
        nameSpan.className = 'mub-geo-name';
        nameSpan.textContent = `🗺 ${geoLabel(geo)}`;
        const modeSpan = document.createElement('span');
        modeSpan.className = 'badge-ottoman';
        modeSpan.style.cssText = 'margin-left: 0.5rem; font-size: 0.7rem; padding: 0.1rem 0.45rem;';
        modeSpan.textContent = geoMode === 'DynamicPerRound'
            ? t('Mubareze_Geo_Mode_DynamicPerRound', 'Her Raunt Değişen')
            : t('Mubareze_Geo_Mode_FixedPerMatch', 'Maç Boyu Sabit');
        left.appendChild(nameSpan);
        left.appendChild(modeSpan);

        const desc = document.createElement('div');
        desc.className = 'mub-geo-desc';
        desc.textContent = geoDesc(geo);

        geoBannerEl.appendChild(left);
        geoBannerEl.appendChild(desc);
    };

    // Sunucu kart ve arazi kimliklerini yollar; günlükte görünen adları yazılır
    const namedLog = (line) => String(line)
        .replace(/\[([a-z_]+)\]/g, (_, id) => `[${cardName({ id })}]`)
        .replace(new RegExp(GEOGRAPHIES.join('|'), 'g'), (geo) => geoLabel(geo));
    const renderBattleLog = (lines) => {
        battleLogEl.textContent = '';
        const hdr = document.createElement('div');
        hdr.style.cssText = 'font-size: 0.72rem; text-transform: uppercase; letter-spacing: 0.8px; color: var(--gold-bright); font-weight: 700; margin-bottom: 0.18rem;';
        hdr.textContent = `📜 ${t('Mubareze_BattleLog', 'Savaş Günlüğü')}`;
        battleLogEl.appendChild(hdr);

        (lines || []).slice(0, 5).forEach((ln) => {
            const row = document.createElement('div');
            row.className = 'mub-log-line';
            row.textContent = ln;
            battleLogEl.appendChild(row);
        });
    };

    const renderCommanderBox = (box, title, totalPower, gems, handCount, deckCount, graveCount, passed, isPlayer, isActiveTurn, avatarPath = '') => {
        box.textContent = '';
        box.classList.toggle('is-active-turn', isActiveTurn);

        const head = document.createElement('div');
        head.className = 'mub-cmd-head';
        const nameGroup = document.createElement('span');
        nameGroup.style.cssText = 'display:inline-flex; align-items:center; gap:0.45rem; min-width:0;';

        const avatarWrap = document.createElement('span');
        avatarWrap.style.cssText = 'width:26px; height:26px; border-radius:50%; overflow:hidden; display:inline-flex; align-items:center; justify-content:center; flex-shrink:0; border:1px solid rgba(197,160,89,0.55); background:rgba(197,160,89,0.16); color:var(--gold-bright); font-weight:700; font-size:0.75rem;';
        const initialChar = ((String(title || 'M').trim().charAt(0)) || 'M').toUpperCase();
        avatarWrap.textContent = initialChar;

        if (typeof avatarPath === 'string' && /^\/images\/avatars\/[a-z0-9_-]+\.webp$/i.test(avatarPath)) {
            const img = document.createElement('img');
            img.src = avatarPath;
            img.alt = '';
            img.style.cssText = 'width:100%; height:100%; object-fit:cover; display:block;';
            img.addEventListener('load', () => {
                avatarWrap.textContent = '';
                avatarWrap.appendChild(img);
            });
        }

        const nameSpan = document.createElement('span');
        nameSpan.className = 'mub-cmd-name';
        nameSpan.textContent = title;
        nameGroup.appendChild(avatarWrap);
        nameGroup.appendChild(nameSpan);

        const pwrSpan = document.createElement('span');
        pwrSpan.className = 'mub-total-power';
        pwrSpan.textContent = String(totalPower);
        head.appendChild(nameGroup);
        head.appendChild(pwrSpan);

        const gemsRow = document.createElement('div');
        gemsRow.className = 'mub-gems';
        for (let g = 0; g < 2; g++) {
            const gem = document.createElement('span');
            gem.className = 'mub-gem';
            if (isPlayer) gem.classList.add('is-player');
            if (g >= gems) gem.classList.add('is-lost');
            gemsRow.appendChild(gem);
        }

        const statsRow = document.createElement('div');
        statsRow.className = 'mub-cmd-stats';
        const s1 = document.createElement('span');
        s1.textContent = `🃏 ${handCount}`;
        const s2 = document.createElement('span');
        s2.textContent = `${t('Mubareze_Deck', 'Deste')}: ${deckCount}`;
        const s3 = document.createElement('span');
        s3.textContent = `${t('Mubareze_Graveyard', 'Mezarlık')}: ${graveCount}`;
        statsRow.appendChild(s1);
        statsRow.appendChild(s2);
        statsRow.appendChild(s3);

        box.appendChild(head);
        box.appendChild(gemsRow);
        box.appendChild(statsRow);

        if (passed) {
            const pTag = document.createElement('span');
            pTag.className = 'mub-pass-tag';
            pTag.textContent = t('Mubareze_Passed', 'PAS GEÇTİ');
            box.appendChild(pTag);
        }
    };

    const renderWeatherBox = (weatherObj) => {
        weatherBox.textContent = '';
        const title = document.createElement('div');
        title.className = 'mub-weather-title';
        title.textContent = t('Mubareze_Weather', 'İklim / Hava Durumu');

        const pills = document.createElement('div');
        pills.className = 'mub-weather-pills';

        const active = [];
        if (weatherObj.melee) active.push(`❄ ${t('Mubareze_Card_balkan_ayazi', 'Balkan Ayazı')}`);
        if (weatherObj.ranged) active.push(`🌫 ${t('Mubareze_Card_bogaz_sisi', 'Boğaz Sisi')}`);
        if (weatherObj.siege) active.push(`🌧 ${t('Mubareze_Card_saganak_yagmur', 'Sağanak Yağmur')}`);

        if (active.length === 0) {
            const clear = document.createElement('span');
            clear.style.cssText = 'font-size:0.8rem; color:var(--text-muted);';
            clear.textContent = `☀ ${t('Mubareze_Card_gunesli_sancak', 'Güneşli Sancak')}`;
            pills.appendChild(clear);
        } else {
            active.forEach((lbl) => {
                const pill = document.createElement('span');
                pill.className = 'mub-weather-pill';
                pill.textContent = lbl;
                pills.appendChild(pill);
            });
        }

        weatherBox.appendChild(title);
        weatherBox.appendChild(pills);
    };

    const syncNizamAndPassButtons = (canAct, nizamActive, nizamUsed) => {
        const label = nizamActive
            ? t('Mubareze_NizamActive', 'Nizam Aktif!')
            : (nizamUsed ? t('Mubareze_NizamUsed', 'Nizam Kullanıldı') : t('Mubareze_NizamBtn', '✦ Nizam (Odaklan)'));

        [nizamBtn, mobileNizamBtn].forEach((b) => {
            b.disabled = !canAct || nizamUsed;
            b.classList.toggle('is-active', nizamActive);
            b.textContent = label;
        });

        [passBtn, mobilePassBtn].forEach((b) => {
            b.disabled = !canAct;
        });
    };

    // =========================================================================
    // 1. OYUN ÖNCESİ KURULUM & ARKADAŞ DAVET / ONAY LOBİSİ EKRANI
    // =========================================================================
    const showSetupScreen = (initialTab = setupTab) => {
        matchToken++;
        actionLock = false;
        stopTurnTimer();
        clearPendingTimeouts();
        stopPvpPolling();
        stopLobbyPolling();
        overlayEl.classList.remove('show');

        viewMode = 'setup';
        setupTab = initialTab;
        selectedMobileCard = null;
        setupScreenEl.style.display = 'flex';
        gameStageWrap.style.display = 'none';
        renderSetupScreen();
    };

    const renderSetupScreen = () => {
        setupScreenEl.textContent = '';

        // Üst Başlık + Kurallar Butonu
        const head = document.createElement('div');
        head.className = 'mub-setup-head';
        const titles = document.createElement('div');
        const h2 = document.createElement('h2');
        h2.className = 'mub-setup-title';
        h2.textContent = `⚔ ${t('Mubareze_Setup_Title', 'Mübâreze Sefer Hazırlığı')}`;
        const sub = document.createElement('p');
        sub.className = 'mub-setup-sub';
        sub.textContent = t('Mubareze_Setup_Subtitle', 'Savaş modunu, meydan coğrafyasını seçin veya bir arkadaşınıza davet koduyla meydan okuyun.');
        titles.appendChild(h2);
        titles.appendChild(sub);

        const rulesBtn = document.createElement('button');
        rulesBtn.type = 'button';
        rulesBtn.className = 'btn-ottoman-outline';
        rulesBtn.style.cssText = 'padding: 0.5rem 1rem; font-size: 0.88rem;';
        rulesBtn.textContent = `📖 ${t('Mubareze_Setup_RulesBtn', 'Kurallar & Rehber')}`;
        rulesBtn.addEventListener('click', () => {
            if (window.DivanGameTutorial && typeof window.DivanGameTutorial.openManual === 'function') {
                window.DivanGameTutorial.openManual('mubareze');
            }
        });

        head.appendChild(titles);
        head.appendChild(rulesBtn);
        setupScreenEl.appendChild(head);

        // Mod Sekmeleri
        const tabs = document.createElement('div');
        tabs.className = 'mub-setup-tabs';

        const tabAi = document.createElement('button');
        tabAi.type = 'button';
        tabAi.className = 'mub-setup-tab' + (setupTab === 'ai' ? ' active' : '');
        tabAi.textContent = `🤖 ${t('Mubareze_Mode_AI', 'Yapay Zekaya Karşı (AI)')}`;
        tabAi.addEventListener('click', () => {
            setupTab = 'ai';
            stopLobbyPolling();
            renderSetupScreen();
        });

        const tabPvp = document.createElement('button');
        tabPvp.type = 'button';
        tabPvp.className = 'mub-setup-tab' + (setupTab === 'pvp' ? ' active' : '');
        tabPvp.textContent = `⚔ ${t('Mubareze_Mode_PvP', 'Sıra Tabanlı PvP (30 sn)')}`;
        tabPvp.addEventListener('click', () => {
            setupTab = 'pvp';
            renderSetupScreen();
        });

        const tabScenarios = document.createElement('button');
        tabScenarios.type = 'button';
        tabScenarios.className = 'mub-setup-tab' + (setupTab === 'scenarios' ? ' active' : '');
        tabScenarios.textContent = `📜 ${t('Mubareze_Mode_Scenarios', 'Tarihi Senaryolar')}`;
        tabScenarios.addEventListener('click', () => {
            setupTab = 'scenarios';
            stopLobbyPolling();
            renderSetupScreen();
        });

        tabs.appendChild(tabAi);
        tabs.appendChild(tabScenarios);
        tabs.appendChild(tabPvp);
        setupScreenEl.appendChild(tabs);

        if (setupTab === 'ai') {
            renderAiSetupBody();
        } else if (setupTab === 'scenarios') {
            renderScenariosSetupBody();
        } else {
            renderPvpSetupBody();
        }
    };

    const buildGeoAndModeFields = (container) => {
        // Meydan Coğrafyası
        const geoField = document.createElement('div');
        geoField.className = 'mub-setup-field';
        const geoLbl = document.createElement('div');
        geoLbl.className = 'mub-setup-label';
        geoLbl.textContent = `🗺 ${t('Mubareze_Setup_Geography', 'Başlangıç Meydan Coğrafyası')}`;
        const geoPills = document.createElement('div');
        geoPills.className = 'mub-pill-group';

        ['Random', ...GEOGRAPHIES].forEach((g) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'mub-choice-pill' + (selectedPreferredGeo === g ? ' active' : '');
            btn.textContent = g === 'Random' ? `🎲 ${t('Mubareze_Setup_GeoRandom', 'Rastgele Coğrafya')}` : geoLabel(g);
            btn.addEventListener('click', () => {
                selectedPreferredGeo = g;
                renderSetupScreen();
            });
            geoPills.appendChild(btn);
        });
        geoField.appendChild(geoLbl);
        geoField.appendChild(geoPills);

        // Coğrafya Değişim Modu
        const modeField = document.createElement('div');
        modeField.className = 'mub-setup-field';
        const modeLbl = document.createElement('div');
        modeLbl.className = 'mub-setup-label';
        modeLbl.textContent = `🌪 ${t('Mubareze_Setup_GeoMode', 'Coğrafya Değişim Modu')}`;
        const modePills = document.createElement('div');
        modePills.className = 'mub-pill-group';

        [
            { key: 'FixedPerMatch', label: `🗺 ${t('Mubareze_Geo_Mode_FixedPerMatch', 'Maç Boyu Sabit Coğrafya')}` },
            { key: 'DynamicPerRound', label: `🌪 ${t('Mubareze_Geo_Mode_DynamicPerRound', 'Her Raunt Değişen Coğrafya')}` }
        ].forEach((m) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'mub-choice-pill' + (selectedGeoMode === m.key ? ' active' : '');
            btn.textContent = m.label;
            btn.addEventListener('click', () => {
                selectedGeoMode = m.key;
                renderSetupScreen();
            });
            modePills.appendChild(btn);
        });
        modeField.appendChild(modeLbl);
        modeField.appendChild(modePills);

        container.appendChild(geoField);
        container.appendChild(modeField);
    };

    const renderAiSetupBody = () => {
        const grid = document.createElement('div');
        grid.className = 'mub-setup-grid';

        // Zorluk
        const diffField = document.createElement('div');
        diffField.className = 'mub-setup-field';
        const diffLbl = document.createElement('div');
        diffLbl.className = 'mub-setup-label';
        diffLbl.textContent = `♛ ${t('Mubareze_Setup_Difficulty', 'Zorluk Seviyesi')}`;
        const diffPills = document.createElement('div');
        diffPills.className = 'mub-pill-group';

        Object.keys(DIFF_CONFIG).forEach((k) => {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'mub-choice-pill' + (currentDiffKey === k ? ' active' : '');
            btn.textContent = DIFF_CONFIG[k].label;
            btn.addEventListener('click', () => {
                currentDiffKey = k;
                renderSetupScreen();
                if (window.DivanGameSDK && typeof window.DivanGameSDK.loadLeaderboard === 'function') {
                    window.DivanGameSDK.loadLeaderboard(currentDiffKey);
                }
            });
            diffPills.appendChild(btn);
        });
        diffField.appendChild(diffLbl);
        diffField.appendChild(diffPills);
        grid.appendChild(diffField);

        buildGeoAndModeFields(grid);
        setupScreenEl.appendChild(grid);

        const footer = document.createElement('div');
        footer.className = 'mub-setup-footer';
        const startBtn = document.createElement('button');
        startBtn.type = 'button';
        startBtn.className = 'btn-divan-primary';
        startBtn.style.cssText = 'padding: 0.72rem 1.8rem; font-size: 1rem;';
        startBtn.textContent = `⚔ ${t('Mubareze_Setup_StartAI', 'Seferi Başlat')}`;
        startBtn.addEventListener('click', () => {
            activeScenario = null;
            startNewAiMatch(currentDiffKey);
        });
        footer.appendChild(startBtn);
        setupScreenEl.appendChild(footer);
    };

    const renderScenariosSetupBody = () => {
        const grid = document.createElement('div');
        grid.className = 'mub-scenario-grid';

        HISTORICAL_SCENARIOS.forEach((sc) => {
            const card = document.createElement('div');
            card.className = 'mub-scenario-card';

            if (sceneImages[sc.key]) {
                const img = document.createElement('img');
                img.className = 'mub-scenario-img';
                img.src = sceneImages[sc.key];
                img.alt = '';
                img.loading = 'lazy';
                card.appendChild(img);
            }

            const top = document.createElement('div');
            const badge = document.createElement('span');
            badge.className = 'badge-ottoman';
            badge.style.cssText = 'font-size: 0.72rem; margin-bottom: 0.5rem; display: inline-block;';
            badge.textContent = `🗺 ${geoLabel(sc.geography)} • ${DIFF_CONFIG[sc.difficulty].label} (${sc.bonusMultiplier}x)`;

            const h3 = document.createElement('h3');
            h3.style.cssText = 'font-family: var(--font-serif); font-size: 1.25rem; color: var(--gold-bright); margin: 0.25rem 0 0.45rem;';
            h3.textContent = `${sc.icon} ${t(sc.titleKey, sc.titleFallback)}`;

            const desc = document.createElement('p');
            desc.style.cssText = 'font-size: 0.86rem; color: var(--text-muted); line-height: 1.5; margin: 0;';
            desc.textContent = t(sc.descKey, sc.descFallback);

            top.appendChild(badge);
            top.appendChild(h3);
            top.appendChild(desc);

            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'btn-divan-primary';
            btn.style.cssText = 'width: 100%; justify-content: center; padding: 0.58rem 1rem; font-size: 0.88rem;';
            btn.textContent = `⚔ ${t('Mubareze_Scenario_StartBtn', 'Senaryoyu Başlat')}`;
            btn.addEventListener('click', () => startScenarioMatch(sc));

            card.appendChild(top);
            card.appendChild(btn);
            grid.appendChild(card);
        });

        setupScreenEl.appendChild(grid);
    };

    const startScenarioMatch = (scenario) => {
        activeScenario = scenario;
        selectedPreferredGeo = scenario.geography;
        selectedGeoMode = scenario.geoMode;
        startNewAiMatch(scenario.difficulty, scenario);
    };

    const renderPvpSetupBody = () => {
        if (!isAuthenticated) {
            const notice = document.createElement('div');
            notice.className = 'divan-guest-notice';
            notice.style.marginTop = '0';
            notice.textContent = `🔒 ${t('Mubareze_PvP_LoginRequired', 'Kullanıcı adıyla PvP meydan okuması göndermek için giriş yapmalısınız.')}`;
            setupScreenEl.appendChild(notice);
            return;
        }

        // Bekleme Kartı (Gönderilmiş bekleyen davet varsa)
        const waitingSlot = document.createElement('div');
        setupScreenEl.appendChild(waitingSlot);

        // Coğrafya + Değişim Modu
        const geoRow = document.createElement('div');
        geoRow.className = 'mub-pvp-two-col';
        buildGeoAndModeFields(geoRow);
        setupScreenEl.appendChild(geoRow);

        // İki Sütun: Kullanıcı Adıyla Davet Gönder | Davet Kodu ile Katıl & Onayla
        const twoCol = document.createElement('div');
        twoCol.className = 'mub-pvp-two-col';

        // Sol: Davet Gönder
        const sendBox = document.createElement('div');
        sendBox.className = 'mub-pvp-box';
        const sendLbl = document.createElement('div');
        sendLbl.className = 'mub-setup-label';
        sendLbl.textContent = `⚔ ${t('Mubareze_PvP_ChallengeBtn', 'Meydan Oku')}`;
        const sendForm = document.createElement('div');
        sendForm.className = 'mub-pvp-challenge-form';
        const oppInput = document.createElement('input');
        oppInput.type = 'text';
        oppInput.className = 'form-control';
        oppInput.style.flex = '1';
        oppInput.placeholder = t('Mubareze_PvP_UsernamePlaceholder', 'Rakip kullanıcı adı');
        const btnSend = document.createElement('button');
        btnSend.type = 'button';
        btnSend.className = 'btn-divan-primary';
        btnSend.style.padding = '0.52rem 1.05rem';
        btnSend.textContent = t('Mubareze_PvP_ChallengeBtn', '⚔ Meydan Oku');
        const sendMsg = document.createElement('div');
        sendMsg.style.cssText = 'font-size:0.84rem; color:var(--gold-bright);';

        btnSend.addEventListener('click', async () => {
            const opp = oppInput.value.trim();
            if (!opp) return;
            btnSend.disabled = true;
            try {
                const payload = {
                    opponentUsername: opp,
                    geographyMode: selectedGeoMode,
                    preferredGeography: selectedPreferredGeo === 'Random' ? null : selectedPreferredGeo
                };
                const resp = await fetch('/api/games/mubareze/pvp/challenge', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': getCsrfToken() },
                    body: JSON.stringify(payload)
                });
                const data = await resp.json().catch(() => ({}));
                sendMsg.textContent = data.message || '';
                if (resp.ok && data.success && data.match) {
                    oppInput.value = '';
                    waitingInviteMatch = data.match;
                    refreshPvpLobbyLists(waitingSlot, listWrap);
                }
            } finally {
                btnSend.disabled = false;
            }
        });

        sendForm.appendChild(oppInput);
        sendForm.appendChild(btnSend);
        sendBox.appendChild(sendLbl);
        sendBox.appendChild(sendForm);
        sendBox.appendChild(sendMsg);

        // Sağ: Davet Koduyla Katıl & Onayla
        const codeBox = document.createElement('div');
        codeBox.className = 'mub-pvp-box';
        const codeLbl = document.createElement('div');
        codeLbl.className = 'mub-setup-label';
        codeLbl.textContent = `🔑 ${t('Mubareze_PvP_JoinByCodeBtn', 'Kodla Katıl & Onayla')}`;
        const codeForm = document.createElement('div');
        codeForm.className = 'mub-pvp-challenge-form';
        const codeInput = document.createElement('input');
        codeInput.type = 'text';
        codeInput.className = 'form-control';
        codeInput.style.cssText = 'flex:1; text-transform:uppercase; font-family:monospace;';
        codeInput.placeholder = t('Mubareze_PvP_InviteCodePlaceholder', 'Davet kodu (örn. MB-1A2B3C4D)');
        const btnJoinCode = document.createElement('button');
        btnJoinCode.type = 'button';
        btnJoinCode.className = 'btn-divan-primary';
        btnJoinCode.style.padding = '0.52rem 1.05rem';
        btnJoinCode.textContent = `✓ ${t('Mubareze_PvP_JoinByCodeBtn', 'Kodla Katıl')}`;
        const codeMsg = document.createElement('div');
        codeMsg.style.cssText = 'font-size:0.84rem; color:var(--gold-bright);';

        btnJoinCode.addEventListener('click', async () => {
            const code = codeInput.value.trim().toUpperCase();
            if (!code) return;
            btnJoinCode.disabled = true;
            try {
                const resp = await fetch('/api/games/mubareze/pvp/join-by-code', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': getCsrfToken() },
                    body: JSON.stringify({ matchCode: code })
                });
                const data = await resp.json().catch(() => ({}));
                codeMsg.textContent = data.message || '';
                if (resp.ok && data.success && data.state) {
                    openPvpMatch(data.state.matchId);
                }
            } finally {
                btnJoinCode.disabled = false;
            }
        });

        codeForm.appendChild(codeInput);
        codeForm.appendChild(btnJoinCode);
        codeBox.appendChild(codeLbl);
        codeBox.appendChild(codeForm);
        codeBox.appendChild(codeMsg);

        twoCol.appendChild(sendBox);
        twoCol.appendChild(codeBox);
        setupScreenEl.appendChild(twoCol);

        // Herkese açık meydan okumalar
        const openWrap = document.createElement('div');
        openWrap.className = 'open-rooms';
        setupScreenEl.appendChild(openWrap);
        openRoomsEl = openWrap;
        knownActiveMatches = null;

        // Gelen Davetler & Aktif Maçlar Listesi
        const listTitle = document.createElement('div');
        listTitle.className = 'mub-setup-label';
        listTitle.textContent = `📜 ${t('Mubareze_PvP_LobbyTitle', 'Meydan Okumalar & Aktif PvP Maçları')}`;
        setupScreenEl.appendChild(listTitle);

        const listWrap = document.createElement('div');
        listWrap.className = 'mub-pvp-list';
        setupScreenEl.appendChild(listWrap);

        refreshPvpLobbyLists(waitingSlot, listWrap);
        stopLobbyPolling();
        lobbyPollTimer = setInterval(() => {
            if (viewMode === 'setup' && setupTab === 'pvp' && !document.hidden) {
                refreshPvpLobbyLists(waitingSlot, listWrap);
            }
        }, 2500);
    };

    const renderWaitingInviteCard = (waitingSlot, matchSummary, listWrap) => {
        waitingSlot.textContent = '';
        if (!matchSummary) return;

        const card = document.createElement('div');
        card.className = 'mub-pvp-waiting-card';

        const pulse = document.createElement('div');
        pulse.className = 'mub-waiting-pulse';
        pulse.textContent = `⏳ ${t('Mubareze_PvP_WaitingApproval', 'Rakip onayı bekleniyor...')} (${matchSummary.opponentUserName})`;

        const codeBox = document.createElement('div');
        codeBox.className = 'mub-invite-code-box';
        codeBox.textContent = matchSummary.matchCode;

        const copyBtn = document.createElement('button');
        copyBtn.type = 'button';
        copyBtn.className = 'btn-ottoman-outline';
        copyBtn.style.cssText = 'padding:0.25rem 0.65rem; font-size:0.78rem;';
        copyBtn.textContent = `📋 ${t('Mubareze_PvP_CopyCode', 'Kodu Kopyala')}`;
        copyBtn.addEventListener('click', () => {
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(matchSummary.matchCode).catch(() => {});
            }
            copyBtn.textContent = `✓ ${t('Mubareze_PvP_CodeCopied', 'Kopyalandı!')}`;
            setTimeout(() => {
                copyBtn.textContent = `📋 ${t('Mubareze_PvP_CopyCode', 'Kodu Kopyala')}`;
            }, 1500);
        });
        codeBox.appendChild(copyBtn);

        const hint = document.createElement('div');
        hint.style.cssText = 'font-size:0.84rem; color:var(--text-muted); max-width:560px;';
        hint.textContent = t('Mubareze_PvP_ShareCodeHint', 'Bu davet kodunu rakibinizle paylaşın veya lobiden onaylamasını bekleyin. Onaylandığında maç otomatik başlar.');

        const cancelBtn = document.createElement('button');
        cancelBtn.type = 'button';
        cancelBtn.className = 'btn-danger-soft';
        cancelBtn.style.cssText = 'padding:0.42rem 1rem; font-size:0.84rem;';
        cancelBtn.textContent = `✕ ${t('Mubareze_PvP_CancelInvite', 'Daveti İptal Et')}`;
        cancelBtn.addEventListener('click', async () => {
            cancelBtn.disabled = true;
            await fetch(`/api/games/mubareze/pvp/matches/${matchSummary.matchId}/cancel`, {
                method: 'POST',
                headers: { 'RequestVerificationToken': getCsrfToken() }
            });
            waitingInviteMatch = null;
            refreshPvpLobbyLists(waitingSlot, listWrap);
        });

        card.appendChild(pulse);
        card.appendChild(codeBox);
        card.appendChild(hint);
        card.appendChild(cancelBtn);
        waitingSlot.appendChild(card);
    };

    const renderOpenChallenges = (rooms, waitingSlot, listWrap) => {
        if (!openRoomsEl) return;
        const post = async (path, body) => {
            const resp = await fetch(`/api/games/mubareze/pvp/open${path}`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': getCsrfToken() },
                body: JSON.stringify(body || {})
            });
            const result = await resp.json().catch(() => ({}));
            if (!resp.ok) {
                openRoomsEl.dataset.error = result.message || T('İşlem tamamlanamadı, tekrar deneyin.', 'That did not go through. Please try again.');
            } else {
                delete openRoomsEl.dataset.error;
            }
            return resp.ok ? result : null;
        };
        const button = (className, text, onClick) => {
            const b = document.createElement('button');
            b.type = 'button';
            b.className = className;
            b.textContent = text;
            b.addEventListener('click', async () => {
                b.disabled = true;
                await onClick();
                if (viewMode === 'setup') refreshPvpLobbyLists(waitingSlot, listWrap);
            });
            return b;
        };
        const line = (className, text) => {
            const p = document.createElement('p');
            p.className = className;
            p.textContent = text;
            return p;
        };

        const title = document.createElement('h3');
        title.textContent = T('Herkese açık meydan okumalar', 'Open challenges');
        const list = document.createElement('ul');
        rooms.forEach((room) => {
            const row = document.createElement('li');
            row.className = 'open-room';
            const name = document.createElement('strong');
            name.textContent = room.host;
            row.append(name, button('btn-divan-primary', T('Kabul et', 'Accept'), async () => {
                const joined = await post(`/${encodeURIComponent(room.id)}/join`);
                if (joined?.state) openPvpMatch(joined.state.matchId);
            }));
            list.append(row);
        });

        const parts = [title];
        if (openRoomsEl.dataset.error) parts.push(line('open-rooms-error', openRoomsEl.dataset.error));
        if (waitingOpen) {
            parts.push(line('open-rooms-empty', T('Meydan okuman listede. Biri kabul edince maç başlar; bu sayfayı açık tut.', 'Your challenge is listed. The match starts when someone accepts; keep this page open.')),
                button('btn-ottoman-outline', T('Listeden kaldır', 'Remove from the list'), () => post('/close')));
        }
        if (rooms.length) parts.push(list);
        else if (!waitingOpen) parts.push(line('open-rooms-empty', T('Şu an bekleyen kimse yok.', 'Nobody is waiting right now.')));
        if (!waitingOpen) {
            parts.push(button('btn-ottoman-outline', T('Herkese açık meydan oku', 'Open a public challenge'), () => post('', {
                geographyMode: selectedGeoMode,
                preferredGeography: selectedPreferredGeo === 'Random' ? null : selectedPreferredGeo
            })));
        }
        openRoomsEl.replaceChildren(...parts);
    };

    const refreshPvpLobbyLists = async (waitingSlot, listWrap) => {
        try {
            const resp = await fetch('/api/games/mubareze/pvp/lobby', { headers: { 'Accept': 'application/json' } });
            if (!resp.ok) return;
            const data = await resp.json();
            const matches = data.matches || [];
            const active = matches.filter((m) => m.status === 'Active').map((m) => m.matchId);
            if (waitingOpen && knownActiveMatches) {
                const started = active.find((id) => !knownActiveMatches.includes(id));
                if (started && !data.isOpen) {
                    waitingOpen = false;
                    openPvpMatch(started);
                    return;
                }
            }
            knownActiveMatches = active;
            waitingOpen = Boolean(data.isOpen);
            renderOpenChallenges(data.open || [], waitingSlot, listWrap);

            // Eğer beklediğimiz davet rakip tarafından onaylanıp 'Active' olduysa maçı otomatik aç!
            if (waitingInviteMatch) {
                const updated = matches.find((m) => m.matchId === waitingInviteMatch.matchId);
                if (updated && updated.status === 'Active') {
                    waitingInviteMatch = null;
                    openPvpMatch(updated.matchId);
                    return;
                }
                if (!updated || updated.status !== 'Pending') {
                    waitingInviteMatch = null;
                }
            }

            const outgoing = waitingInviteMatch || matches.find((m) => m.isOutgoingInvite);
            waitingInviteMatch = outgoing || null;
            renderWaitingInviteCard(waitingSlot, waitingInviteMatch, listWrap);

            listWrap.textContent = '';
            if (matches.length === 0) {
                const empty = document.createElement('div');
                empty.style.cssText = 'font-size: 0.88rem; color: var(--text-muted); padding: 0.4rem 0;';
                empty.textContent = t('Mubareze_PvP_NoMatches', 'Henüz aktif veya bekleyen bir PvP maçınız yok.');
                listWrap.appendChild(empty);
                return;
            }

            matches.forEach((m) => {
                const row = document.createElement('div');
                row.className = 'mub-pvp-row' + (m.isMyTurn ? ' is-my-turn' : '');

                const info = document.createElement('div');
                const h = document.createElement('strong');
                h.style.color = 'var(--text-white)';
                h.textContent = `${m.challengerUserName} vs ${m.opponentUserName} (${m.matchCode})`;
                const sub = document.createElement('div');
                sub.style.cssText = 'font-size: 0.82rem; color: var(--text-muted);';
                sub.textContent = `${m.status} • ${geoLabel(m.currentGeography)} • ${t('Mubareze_Round', 'Tur')} ${m.currentRound}${m.winnerUserName ? ' • ♛ ' + m.winnerUserName : ''}`;
                info.appendChild(h);
                info.appendChild(sub);

                const acts = document.createElement('div');
                acts.style.cssText = 'display:flex; gap:0.45rem; flex-wrap:wrap;';

                if (m.isIncomingInvite) {
                    const acc = document.createElement('button');
                    acc.type = 'button';
                    acc.className = 'btn-divan-primary';
                    acc.style.cssText = 'padding:0.38rem 0.9rem; font-size:0.82rem;';
                    acc.textContent = `✓ ${t('Mubareze_PvP_Accept', 'Onayla')}`;
                    acc.addEventListener('click', async () => {
                        const r = await fetch(`/api/games/mubareze/pvp/matches/${m.matchId}/accept`, {
                            method: 'POST', headers: { 'RequestVerificationToken': getCsrfToken() }
                        });
                        if (r.ok) openPvpMatch(m.matchId);
                    });

                    const dec = document.createElement('button');
                    dec.type = 'button';
                    dec.className = 'btn-danger-soft';
                    dec.style.cssText = 'padding:0.38rem 0.8rem; font-size:0.82rem;';
                    dec.textContent = `✕ ${t('Mubareze_PvP_Decline', 'Reddet')}`;
                    dec.addEventListener('click', async () => {
                        await fetch(`/api/games/mubareze/pvp/matches/${m.matchId}/decline`, {
                            method: 'POST', headers: { 'RequestVerificationToken': getCsrfToken() }
                        });
                        refreshPvpLobbyLists(waitingSlot, listWrap);
                    });
                    acts.appendChild(acc);
                    acts.appendChild(dec);
                } else if (m.isOutgoingInvite) {
                    const cnl = document.createElement('button');
                    cnl.type = 'button';
                    cnl.className = 'btn-danger-soft';
                    cnl.style.cssText = 'padding:0.38rem 0.8rem; font-size:0.82rem;';
                    cnl.textContent = `✕ ${t('Mubareze_PvP_CancelInvite', 'İptal Et')}`;
                    cnl.addEventListener('click', async () => {
                        await fetch(`/api/games/mubareze/pvp/matches/${m.matchId}/cancel`, {
                            method: 'POST', headers: { 'RequestVerificationToken': getCsrfToken() }
                        });
                        if (waitingInviteMatch && waitingInviteMatch.matchId === m.matchId) waitingInviteMatch = null;
                        refreshPvpLobbyLists(waitingSlot, listWrap);
                    });
                    acts.appendChild(cnl);
                } else if (m.status === 'Active' || m.status === 'Completed') {
                    const openBtn = document.createElement('button');
                    openBtn.type = 'button';
                    openBtn.className = 'btn-ottoman-outline';
                    openBtn.style.cssText = 'padding:0.38rem 0.9rem; font-size:0.82rem;';
                    openBtn.textContent = t('Mubareze_PvP_OpenMatch', 'Maça Gir');
                    openBtn.addEventListener('click', () => openPvpMatch(m.matchId));
                    acts.appendChild(openBtn);
                }

                row.appendChild(info);
                row.appendChild(acts);
                listWrap.appendChild(row);
            });
        } catch {
            // sessiz
        }
    };

    // =========================================================================
    // 2. AI MODU (TEMİZ RAUNT SIFIRLAMA + GAMEOVER KİLİDİ + 30 SN SIRA)
    // =========================================================================
    const appendAiLog = (msg) => {
        if (!state) return;
        state.battleLog.unshift(msg);
        if (state.battleLog.length > 10) state.battleLog.pop();
    };

    // Gücü zaten en düşük değerde (1) olan ya da kahraman olan kart topçudan etkilenmez
    const canBeDamaged = (c, geo, rowName) =>
        !c.isHero && c.power > 0 && getEffectiveCardPower(c, {}, state.weather, geo, rowName) > 1;

    const hasArtilleryTarget = (enemySide, geo) =>
        ROWS.some((r) => enemySide.rows[r].some((c) => canBeDamaged(c, geo, r)));

    const applyDamageToStrongestTarget = (enemySide, dmg, geo) => {
        let target = null;
        let bestPow = 0;
        ROWS.forEach((r) => {
            enemySide.rows[r].forEach((c) => {
                if (!canBeDamaged(c, geo, r)) return;
                const eff = getEffectiveCardPower(c, enemySide.horns, state.weather, geo, r);
                if (eff > bestPow) {
                    bestPow = eff;
                    target = c;
                }
            });
        });
        if (!target) return null;
        target.damageTaken = (target.damageTaken || 0) + dmg;
        return `${cardName(target)} (-${dmg})`;
    };

    const renderAiGame = () => {
        if (!state) return;
        const geo = state.geography;
        const diffCfg = DIFF_CONFIG[currentDiffKey] || DIFF_CONFIG.apprentice;
        const plTotal = getTotalPower(state.player.rows, state.player.horns, state.weather, geo);
        const aiTotal = getTotalPower(state.ai.rows, state.ai.horns, state.weather, geo);

        renderGeoBanner(geo, state.geoMode);
        roundBadgeEl.textContent = `✦ ${t('Mubareze_Round', 'Tur')} ${state.round} / 3 • ${diffCfg.label}`;
        updateTimerDisplay(state.turnRemainingSeconds, state.isMatchOver || state.phase === 'gameover');

        if (state.isMatchOver || state.phase === 'gameover') {
            if (state.winner === 'player') turnBannerEl.textContent = `♛ ${t('Mubareze_MatchWon', 'Zafer Sizin! Mübarezeyi Kazandınız!')}`;
            else if (state.winner === 'draw') turnBannerEl.textContent = `⚖ ${t('Mubareze_RoundDraw', 'Mübareze Berabere Bitti')}`;
            else turnBannerEl.textContent = `✕ ${t('Mubareze_MatchLost', 'Mağlubiyet — Rakip Ordu Üstün Geldi')}`;
        } else if (state.phase === 'resolving') {
            turnBannerEl.textContent = `⚖ ${t('Mubareze_Round', 'Tur')} ${state.round} ...`;
        } else if (state.pendingHornCard) {
            turnBannerEl.textContent = `🎺 ${t('Mubareze_ChooseRowForHorn', 'Mehter Takımı için kendi savaş hatlarınızdan birini seçin!')}`;
        } else if (state.turn === 'player') {
            turnBannerEl.textContent = `⚔ ${t('Mubareze_YourTurn', 'Sıra Sizde')}`;
        } else {
            turnBannerEl.textContent = `⏳ ${t('Mubareze_AiTurn', 'Rakip Düşünüyor...')}`;
        }

        const isPlayerActive = !state.isMatchOver && state.phase === 'playing' && state.turn === 'player' && !state.player.passed && !state.pendingHornCard;
        syncNizamAndPassButtons(isPlayerActive, state.player.nizamActive, state.player.nizamUsedThisRound);

        const playerLabel = currentPlayerDisplayName || t('Mubareze_Title', 'Mübareze');
        renderCommanderBox(oppCmdBox, `AI (${diffCfg.label})`, aiTotal,
            state.ai.gems, state.ai.hand.length, state.ai.deck.length, state.ai.graveyard.length, state.ai.passed, false, !state.isMatchOver && state.phase === 'playing' && state.turn === 'ai', '');
        renderWeatherBox(state.weather);
        renderBattleLog(state.battleLog);
        renderCommanderBox(playerCmdBox, playerLabel, plTotal,
            state.player.gems, state.player.hand.length, state.player.deck.length, state.player.graveyard.length, state.player.passed, true, !state.isMatchOver && state.phase === 'playing' && state.turn === 'player', currentPlayerAvatarPath);
        renderMobileHud(`AI (${diffCfg.label})`, aiTotal, state.ai.gems, state.ai.passed, playerLabel, plTotal, state.player.gems, state.player.passed, state.round);

        // 6 Savaş Şeridi
        boardEl.textContent = '';
        const buildRow = (side, rowName, isPlayerRow) => {
            const rowEl = document.createElement('div');
            rowEl.className = 'mub-row';
            if (state.weather[rowName]) rowEl.classList.add(`has-weather-${rowName}`);

            const isChoosingHorn = isPlayerRow && !state.isMatchOver && state.pendingHornCard != null && !side.horns[rowName];
            if (isChoosingHorn) {
                rowEl.classList.add('is-horn-target');
                rowEl.addEventListener('click', () => {
                    const card = state.pendingHornCard;
                    state.pendingHornCard = null;
                    executeAiModeCardPlay('player', card, rowName);
                });
            }

            const scoreEl = document.createElement('div');
            scoreEl.className = 'mub-row-score';
            scoreEl.textContent = String(getRowPower(side.rows[rowName], side.horns, state.weather, geo, rowName));

            const hornEl = document.createElement('div');
            hornEl.className = 'mub-horn-slot';
            if (side.horns[rowName]) {
                hornEl.classList.add('is-active');
                hornEl.textContent = '🎺 2x';
            } else {
                hornEl.textContent = rowIcon(rowName);
            }

            const cardsTray = document.createElement('div');
            cardsTray.className = 'mub-row-cards';
            side.rows[rowName].forEach((c) => {
                const canFire = isPlayerRow && isPlayerActive && rowName === 'siege' && c.maxCooldown > 0 && c.cooldownLeft === 0;
                cardsTray.appendChild(createCardElement(c, {
                    isHand: false,
                    sideHorns: side.horns,
                    weatherObj: state.weather,
                    geo,
                    rowName,
                    canFireArtillery: canFire,
                    onClick: canFire ? () => firePlayerArtillery(c) : null
                }));
            });

            const lblBg = document.createElement('span');
            lblBg.className = 'mub-row-label-bg';
            lblBg.textContent = rowLabel(rowName);

            rowEl.appendChild(scoreEl);
            rowEl.appendChild(hornEl);
            rowEl.appendChild(cardsTray);
            rowEl.appendChild(lblBg);
            return rowEl;
        };

        ['siege', 'ranged', 'melee'].forEach((r) => boardEl.appendChild(buildRow(state.ai, r, false)));
        const divider = document.createElement('div');
        divider.className = 'mub-divider';
        boardEl.appendChild(divider);
        ['melee', 'ranged', 'siege'].forEach((r) => boardEl.appendChild(buildRow(state.player, r, true)));

        // Oyuncu Eli
        const handlePlayAiCard = (c) => {
            if (c.ability === 'horn') {
                const avail = ROWS.filter((r) => !state.player.horns[r]);
                if (avail.length === 0) return executeAiModeCardPlay('player', c, 'melee');
                state.pendingHornCard = c;
                renderAiGame();
                return;
            }
            executeAiModeCardPlay('player', c);
        };

        renderMobilePreview(handlePlayAiCard);

        handHeaderEl.textContent = '';
        const hL = document.createElement('span');
        hL.textContent = `${t('Mubareze_Hand', 'Elinizdeki Kartlar')} (${state.player.hand.length})`;
        const hR = document.createElement('span');
        hR.style.color = 'var(--text-muted)';
        hR.textContent = state.pendingHornCard ? t('Mubareze_ChooseRowForHorn', 'Mehter Takımı için kendi savaş hatlarınızdan birini seçin!') : '';
        handHeaderEl.appendChild(hL);
        handHeaderEl.appendChild(hR);

        const handScroll = handCardsEl.scrollLeft;
        handCardsEl.textContent = '';
        state.player.hand.forEach((c) => {
            handCardsEl.appendChild(createCardElement(c, {
                isHand: true,
                geo,
                disabled: !isPlayerActive,
                isSelected: selectedMobileCard && selectedMobileCard.uid === c.uid,
                onClick: () => {
                    if (isMobileViewport()) {
                        selectedMobileCard = c;
                        inspectCard(c);
                        renderAiGame();
                        return;
                    }
                    handlePlayAiCard(c);
                }
            }));
        });
        handCardsEl.scrollLeft = handScroll;
    };

    const firePlayerArtillery = (cannon) => {
        if (actionLock || !state || state.isMatchOver || state.phase !== 'playing' || state.turn !== 'player' || cannon.cooldownLeft > 0) return;
        actionLock = true;
        stopTurnTimer();
        const dmg = cannon.critDamage + (state.player.nizamActive ? 2 : 0);
        state.player.nizamActive = false;
        const hit = applyDamageToStrongestTarget(state.ai, dmg, state.geography);
        cannon.cooldownLeft = cannon.maxCooldown + (state.geography === 'SwampMarsh' ? 1 : 0);
        appendAiLog(`🔥 ${cardName(cannon)} ${T('yaylım ateşi', 'volley')}: ${hit || T('Hedef yok', 'No target')} (${T('bekleme', 'cooldown')}: ${cannon.cooldownLeft})`);
        afterAiModeAction('player');
    };

    // Borunun en çok işe yarayacağı, henüz borusu olmayan hat
    const bestHornRow = (side) => {
        const gain = (r) => side.rows[r].reduce((sum, c) =>
            sum + (c.isHero ? 0 : getEffectiveCardPower(c, {}, state.weather, state.geography, r)), 0);
        return ROWS.filter((r) => !side.horns[r]).sort((a, b) => gain(b) - gain(a))[0];
    };

    const executeAiModeCardPlay = (actorKey, card, chosenHornRow = null) => {
        if (!state || state.isMatchOver || state.phase !== 'playing') return;
        if (actorKey === 'player') {
            if (actionLock || state.turn !== 'player' || state.player.passed) return;
            actionLock = true;
            stopTurnTimer();
        }
        const actor = actorKey === 'player' ? state.player : state.ai;
        const enemy = actorKey === 'player' ? state.ai : state.player;
        const idx = actor.hand.findIndex((c) => c.uid === card.uid);
        if (idx >= 0) actor.hand.splice(idx, 1);
        inspectCard(card);

        if (card.ability === 'weather_melee') { state.weather.melee = true; actor.graveyard.push(card); appendAiLog(`❄ ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'weather_ranged') { state.weather.ranged = true; actor.graveyard.push(card); appendAiLog(`🌫 ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'weather_siege') { state.weather.siege = true; actor.graveyard.push(card); appendAiLog(`🌧 ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'clear_weather') { state.weather = { melee: false, ranged: false, siege: false }; actor.graveyard.push(card); appendAiLog(`☀ ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'horn') {
            if (!chosenHornRow) chosenHornRow = bestHornRow(actor);
            actor.horns[chosenHornRow || 'melee'] = true; actor.graveyard.push(card); appendAiLog(`🎺 ${cardName(card)} (${rowLabel(chosenHornRow || 'melee')})`); return afterAiModeAction(actorKey); }
        if (card.ability === 'spy') {
            enemy.rows[card.row].push(card);
            drawCards(actor, 2);
            appendAiLog(`👁 ${cardName(card)} (+2 kart)`);
            return afterAiModeAction(actorKey);
        }

        actor.rows[card.row].push(card);

        const guaranteedCrit = actor.nizamActive;
        if (actor.nizamActive) {
            actor.nizamActive = false;
            if (state.weather[card.row]) state.weather[card.row] = false;
        }

        if (card.ability === 'medic') {
            const revivable = actor.graveyard.filter((g) => g.power > 0 && !g.isHero);
            if (revivable.length > 0) {
                if (actorKey === 'player') {
                    stopTurnTimer();
                    renderAiGame();
                    openMedicOverlay(revivable, (picked) => {
                        const gi = actor.graveyard.findIndex((x) => x.uid === picked.uid);
                        if (gi >= 0) actor.graveyard.splice(gi, 1);
                        picked.damageTaken = 0;
                        actor.rows[picked.row].push(picked);
                        appendAiLog(`✚ ${cardName(card)} -> ${cardName(picked)}`);
                        afterAiModeAction(actorKey);
                    });
                    return;
                } else {
                    revivable.sort((a, b) => b.power - a.power);
                    const picked = revivable[0];
                    const gi = actor.graveyard.findIndex((x) => x.uid === picked.uid);
                    if (gi >= 0) actor.graveyard.splice(gi, 1);
                    picked.damageTaken = 0;
                    actor.rows[picked.row].push(picked);
                }
            }
        }

        if (card.maxCooldown > 0) {
            card.cooldownLeft = card.maxCooldown + (state.geography === 'SwampMarsh' ? 1 : 0);
            const hit = applyDamageToStrongestTarget(enemy, card.critDamage, state.geography);
            appendAiLog(`💣 ${cardName(card)} salvo: ${hit || T('Hazır', 'Ready')} (${T('bekleme', 'cooldown')}: ${card.cooldownLeft})`);
        } else if (card.power > 0) {
            const effCrit = getEffectiveCritChance(card, state.geography);
            if (guaranteedCrit || Math.random() * 100 < effCrit) {
                const hit = applyDamageToStrongestTarget(enemy, card.critDamage, state.geography);
                if (hit) {
                    appendAiLog(`⚡ ${T('KRİTİK!', 'CRITICAL!')} ${cardName(card)} -> ${hit}`);
                } else {
                    card.moraleBonus = (card.moraleBonus || 0) + card.critDamage;
                    appendAiLog(`⚡ ${T('KRİTİK MORAL!', 'CRITICAL MORALE!')} ${cardName(card)} (+${card.critDamage})`);
                }
            }
        }

        afterAiModeAction(actorKey);
    };

    const afterAiModeAction = (actorKey) => {
        if (!state || state.isMatchOver || state.phase !== 'playing') {
            actionLock = false;
            return;
        }

        // Sadece elinde hiç kart kalmayan taraf pas durumuna geçer
        if (state.player.hand.length === 0) state.player.passed = true;
        if (state.ai.hand.length === 0) state.ai.passed = true;

        if (state.player.passed && state.ai.passed) {
            actionLock = false;
            resolveAiModeRound();
            return;
        }

        state.turn = actorKey === 'player'
            ? (state.ai.passed ? 'player' : 'ai')
            : (state.player.passed ? 'ai' : 'player');

        state.turnNumber = (state.turnNumber || 0) + 1;
        state.turnRemainingSeconds = 30;
        selectedMobileCard = null;
        actionLock = false;

        const nextSide = state.turn === 'player' ? state.player : state.ai;
        nextSide.rows.siege.forEach((c) => {
            if (c.cooldownLeft > 0) c.cooldownLeft--;
        });

        renderAiGame();

        if (state.phase === 'playing' && !state.isMatchOver) {
            if (state.turn === 'player') {
                startTurnTimer();
            } else {
                stopTurnTimer();
                const expectedTurn = state.turnNumber;
                scheduleTimeout(() => {
                    if (state && state.turnNumber === expectedTurn) {
                        runAiTurn();
                    }
                }, 620);
            }
        }
    };

    const runAiTurn = () => {
        if (!state || state.isMatchOver || state.phase !== 'playing' || state.turn !== 'ai' || state.ai.passed) return;
        const ai = state.ai;
        const pl = state.player;
        const geo = state.geography;
        const aiTotal = getTotalPower(ai.rows, ai.horns, state.weather, geo);
        const plTotal = getTotalPower(pl.rows, pl.horns, state.weather, geo);

        const readyCannon = ai.rows.siege.find((c) => c.maxCooldown > 0 && c.cooldownLeft === 0);
        // Hedef yokken ateş etme: oyuncu pas geçtiyse AI sonsuza dek boşa ateş eder ve tur hiç bitmezdi
        if (readyCannon && hasArtilleryTarget(pl, geo) && !(pl.passed && aiTotal > plTotal)) {
            const hit = applyDamageToStrongestTarget(pl, readyCannon.critDamage, geo);
            readyCannon.cooldownLeft = readyCannon.maxCooldown + (geo === 'SwampMarsh' ? 1 : 0);
            appendAiLog(`🔥 AI ${cardName(readyCannon)} salvo: ${hit || '-'}`);
            return afterAiModeAction('ai');
        }

        if (ai.hand.length === 0 || (pl.passed && aiTotal > plTotal)) {
            ai.passed = true;
            return afterAiModeAction('ai');
        }

        if (ai.gems === 2 && !pl.passed) {
            const leadThresh = currentDiffKey === 'grandmaster' ? 16 : currentDiffKey === 'tactician' ? 20 : 22;
            if ((plTotal - aiTotal >= leadThresh && ai.hand.length <= pl.hand.length) || (aiTotal - plTotal >= 20 && ai.hand.length <= 6)) {
                ai.passed = true;
                return afterAiModeAction('ai');
            }
        }

        if (currentDiffKey === 'apprentice') {
            const c = ai.hand[Math.floor(Math.random() * ai.hand.length)];
            return executeAiModeCardPlay('ai', c);
        }

        const spy = ai.hand.find((c) => c.ability === 'spy' && ai.deck.length >= 2);
        if (spy && (!pl.passed || ai.gems === 2)) return executeAiModeCardPlay('ai', spy);

        const ranked = ai.hand.map((c) => ({
            card: c,
            val: c.power > 0 ? Math.max(1, c.power + getGeographyPowerMod(c, geo)) : (c.ability === 'horn' ? 9 : 4)
        })).sort((a, b) => b.val - a.val);

        executeAiModeCardPlay('ai', ranked[0].card);
    };

    // Merkezi Temiz Raunt Başlatıcı (StartNextRound)
    const startNextAiRound = (nextStarter) => {
        if (!state || state.isMatchOver) return;
        stopTurnTimer();
        clearPendingTimeouts();

        ROWS.forEach((r) => {
            state.player.graveyard.push(...state.player.rows[r]);
            state.ai.graveyard.push(...state.ai.rows[r]);
            state.player.rows[r] = [];
            state.ai.rows[r] = [];
            state.player.horns[r] = false;
            state.ai.horns[r] = false;
        });

        state.weather = { melee: false, ranged: false, siege: false };
        state.pendingHornCard = null;
        selectedMobileCard = null;

        // İki tarafın da pas durumu kesinlikle sıfırlanır (yalnızca elinde 0 kart olan taraf pas sayılır)
        state.player.passed = state.player.hand.length === 0;
        state.ai.passed = state.ai.hand.length === 0;
        state.player.nizamUsedThisRound = false;
        state.player.nizamActive = false;
        state.ai.nizamUsedThisRound = false;
        state.ai.nizamActive = false;

        state.round++;

        if (state.geoMode === 'DynamicPerRound') {
            const others = GEOGRAPHIES.filter((g) => g !== state.geography);
            state.geography = others[Math.floor(Math.random() * others.length)];
            appendAiLog(T(`🗺 ${state.round}. Tur Coğrafyası: ${geoLabel(state.geography)}`, `🗺 Round ${state.round} terrain: ${geoLabel(state.geography)}`));
        }

        state.phase = 'playing';
        state.turnNumber = (state.turnNumber || 0) + 1;
        state.turnRemainingSeconds = 30;
        actionLock = false;

        if (state.player.passed && state.ai.passed) {
            renderAiGame();
            resolveAiModeRound();
            return;
        }

        if (nextStarter === 'ai') {
            state.turn = state.ai.passed ? 'player' : 'ai';
        } else {
            state.turn = state.player.passed ? 'ai' : 'player';
        }

        renderAiGame();
        if (state.turn === 'player') {
            startTurnTimer();
        } else {
            scheduleTimeout(runAiTurn, 700);
        }
    };

    const finalizeAiMatch = () => {
        if (!state || state.isMatchOver) return;
        state.isMatchOver = true;
        state.phase = 'gameover';
        state.pendingHornCard = null;
        selectedMobileCard = null;
        stopTurnTimer();
        clearPendingTimeouts();

        if (state.ai.gems < state.player.gems) state.winner = 'player';
        else if (state.player.gems < state.ai.gems) state.winner = 'ai';
        else state.winner = 'draw';

        renderAiGame();

        const duration = Math.max(15, state.elapsedSeconds);
        const powerSum = Math.min(600, Math.max(0, state.totalPlayerMatchPower));
        const restartMatch = () => activeScenario ? startScenarioMatch(activeScenario) : startNewAiMatch(currentDiffKey);

        if (state.winner === 'player') {
            const diffCfg = DIFF_CONFIG[currentDiffKey] || DIFF_CONFIG.apprentice;
            const flawless = state.roundsLost === 0 ? 350 : 0;
            const scenarioMult = activeScenario ? activeScenario.bonusMultiplier : 1.0;
            const previewScore = Math.max(200, Math.round(
                (1200 + flawless + Math.min(400, powerSum * 3) + Math.max(0, (600 - duration) * 0.8)) * diffCfg.multiplier * scenarioMult
            ));

            scheduleTimeout(() => {
                if (window.DivanGameSDK && typeof window.DivanGameSDK.openVictoryModal === 'function') {
                    window.DivanGameSDK.openVictoryModal({
                        difficulty: currentDiffKey,
                        difficultyLabel: activeScenario
                            ? `${t(activeScenario.titleKey, activeScenario.titleFallback)} (${diffCfg.label})`
                            : diffCfg.label,
                        durationSeconds: duration,
                        mistakes: Math.min(1, state.roundsLost),
                        completedCells: powerSum,
                        previewScore,
                        onPlayAgain: restartMatch
                    });
                }
            }, 900);
        } else {
            const isDraw = state.winner === 'draw';
            scheduleTimeout(() => {
                if (window.DivanGameSDK && typeof window.DivanGameSDK.openResultModal === 'function') {
                    window.DivanGameSDK.openResultModal({
                        icon: isDraw ? '⚖' : '✕',
                        title: isDraw ? T('Maç Berabere Bitti', 'The Battle Ended in a Draw') : t('Mubareze_MatchLost', 'Mağlubiyet'),
                        summary: isDraw
                            ? T('3 turun sonunda iki taraf da eşit kaldı. Yeni bir mübareze başlatabilir veya Oyunhane\'ye dönebilirsiniz.', 'Both sides are level after three rounds. Start a new battle or go back to the Arcade.')
                            : T('Rakip ordu üstünlük sağladı. Yeni bir taktikle tekrar deneyebilir veya Oyunhane\'ye dönebilirsiniz.', 'The enemy army prevailed. Try again with a new tactic or go back to the Arcade.'),
                        score: powerSum,
                        durationSeconds: duration,
                        mistakes: state.roundsLost,
                        onPlayAgain: restartMatch
                    });
                }
            }, 900);
        }
    };

    const resolveAiModeRound = () => {
        if (!state || state.isMatchOver || state.phase !== 'playing') return;
        state.phase = 'resolving';
        stopTurnTimer();
        clearPendingTimeouts();

        const geo = state.geography;
        const plPower = getTotalPower(state.player.rows, state.player.horns, state.weather, geo);
        const aiPower = getTotalPower(state.ai.rows, state.ai.horns, state.weather, geo);
        state.totalPlayerMatchPower += plPower;

        let nextStarter = 'player';
        if (plPower > aiPower) {
            state.ai.gems--;
            nextStarter = 'player';
            showRoundBanner(`✦ ${state.round}. ${t('Mubareze_Round', 'Tur')}: ${t('Mubareze_RoundWon', 'Turu Kazandınız!')} (${plPower} - ${aiPower})`);
        } else if (aiPower > plPower) {
            state.player.gems--;
            state.roundsLost++;
            nextStarter = 'ai';
            showRoundBanner(`✕ ${state.round}. ${t('Mubareze_Round', 'Tur')}: ${t('Mubareze_RoundLost', 'Turu Rakip Kazandı')} (${plPower} - ${aiPower})`);
        } else {
            state.player.gems--;
            state.ai.gems--;
            state.roundsLost++;
            showRoundBanner(`⚖ ${state.round}. ${t('Mubareze_Round', 'Tur')}: ${t('Mubareze_RoundDraw', 'Tur Berabere Bitti')} (${plPower} - ${aiPower})`);
        }

        renderAiGame();

        if (state.player.gems <= 0 || state.ai.gems <= 0 || state.round >= 3) {
            finalizeAiMatch();
            return;
        }

        scheduleTimeout(() => startNextAiRound(nextStarter), 1650);
    };

    const openMulliganOverlay = () => {
        overlayBox.textContent = '';
        const h2 = document.createElement('h2');
        h2.style.cssText = 'font-size: 1.5rem; color: var(--gold-bright); margin-bottom: 0.35rem;';
        h2.textContent = t('Mubareze_MulliganTitle', 'Başlangıç Kart Değişimi (Mulligan)');
        const desc = document.createElement('p');
        desc.style.cssText = 'font-size: 0.88rem; color: var(--text-muted); margin-bottom: 0.5rem;';
        desc.textContent = `${t('Mubareze_MulliganDesc', 'En fazla 2 kart değiştirebilirsiniz.')} (${geoLabel(state.geography)})`;
        const leftBadge = document.createElement('span');
        leftBadge.className = 'badge-ottoman';
        leftBadge.textContent = `${t('Mubareze_MulliganLeft', 'Kalan Değişim')}: ${state.mulligansLeft}`;
        const cardsWrap = document.createElement('div');
        cardsWrap.className = 'mub-modal-cards';

        state.player.hand.forEach((c, idx) => {
            cardsWrap.appendChild(createCardElement(c, {
                isHand: true,
                geo: state.geography,
                disabled: state.mulligansLeft <= 0,
                onClick: () => {
                    if (state.mulligansLeft <= 0 || state.player.deck.length === 0) return;
                    const rem = state.player.hand.splice(idx, 1)[0];
                    state.player.deck.unshift(rem);
                    shuffle(state.player.deck);
                    state.player.hand.splice(idx, 0, state.player.deck.pop());
                    state.mulligansLeft--;
                    if (state.mulligansLeft <= 0) finishMulligan();
                    else openMulliganOverlay();
                }
            }));
        });

        const startBtn = document.createElement('button');
        startBtn.type = 'button';
        startBtn.className = 'btn-divan-primary';
        startBtn.textContent = `✦ ${t('Mubareze_MulliganStart', 'Savaşa Başla')}`;
        startBtn.addEventListener('click', finishMulligan);

        overlayBox.appendChild(h2);
        overlayBox.appendChild(desc);
        overlayBox.appendChild(leftBadge);
        overlayBox.appendChild(cardsWrap);
        overlayBox.appendChild(startBtn);
        overlayEl.classList.add('show');
    };

    const finishMulligan = () => {
        overlayEl.classList.remove('show');
        if (!state || state.isMatchOver) return;
        state.phase = 'playing';
        state.turn = 'player';
        state.turnRemainingSeconds = 30;
        renderAiGame();
        startTurnTimer();
    };

    const openMedicOverlay = (revivableCards, onPick) => {
        overlayBox.textContent = '';
        const h2 = document.createElement('h2');
        h2.style.cssText = 'font-size: 1.4rem; color: var(--gold-bright); margin-bottom: 0.75rem;';
        h2.textContent = `✚ ${t('Mubareze_ChooseMedicTitle', 'Ordu Cerrahı: Diriltilecek Birlik Seçin')}`;
        const cardsWrap = document.createElement('div');
        cardsWrap.className = 'mub-modal-cards';
        revivableCards.forEach((c) => {
            cardsWrap.appendChild(createCardElement(c, {
                isHand: true,
                geo: activeGeography(),
                onClick: () => {
                    overlayEl.classList.remove('show');
                    onPick(c);
                }
            }));
        });
        overlayBox.appendChild(h2);
        overlayBox.appendChild(cardsWrap);
        overlayEl.classList.add('show');
    };

    const startNewAiMatch = (diffKey, scenario = null) => {
        matchToken++;
        actionLock = false;
        stopTurnTimer();
        clearPendingTimeouts();
        stopPvpPolling();
        stopLobbyPolling();

        activeScenario = scenario;
        playMode = 'ai';
        viewMode = 'game';
        selectedMobileCard = null;
        setupScreenEl.style.display = 'none';
        gameStageWrap.style.display = 'flex';
        newMatchBtn.style.display = 'inline-flex';
        overlayEl.classList.remove('show');

        currentDiffKey = DIFF_CONFIG[diffKey] ? diffKey : 'apprentice';
        const pl = createFreshSide();
        const ai = createFreshSide();

        if (scenario && Array.isArray(scenario.guaranteedCards)) {
            scenario.guaranteedCards.forEach((cid) => {
                const idx = pl.deck.findIndex((c) => c.id === cid);
                if (idx >= 0) pl.hand.push(pl.deck.splice(idx, 1)[0]);
            });
            drawCards(pl, Math.max(0, (scenario.playerHandSize || 9) - pl.hand.length));
            drawCards(ai, scenario.aiHandSize || 10);
        } else {
            drawCards(pl, 10);
            drawCards(ai, 10);
        }

        const initGeo = scenario
            ? scenario.geography
            : (GEOGRAPHIES.includes(selectedPreferredGeo)
                ? selectedPreferredGeo
                : GEOGRAPHIES[Math.floor(Math.random() * GEOGRAPHIES.length)]);

        const introLog = scenario
            ? `${scenario.icon} ${t(scenario.titleKey, scenario.titleFallback)} — 🗺 ${geoLabel(initGeo)}`
            : `🗺 ${geoLabel(initGeo)} — ${selectedGeoMode === 'DynamicPerRound' ? t('Mubareze_Geo_Mode_DynamicPerRound', 'Her Raunt Değişen') : t('Mubareze_Geo_Mode_FixedPerMatch', 'Sabit')}`;

        state = {
            phase: 'mulligan',
            isMatchOver: false,
            round: 1,
            turn: 'player',
            turnNumber: 1,
            mulligansLeft: scenario ? 1 : 2,
            pendingHornCard: null,
            geoMode: scenario ? scenario.geoMode : selectedGeoMode,
            geography: initGeo,
            weather: { melee: false, ranged: false, siege: false },
            player: pl,
            ai,
            battleLog: [introLog],
            elapsedSeconds: 0,
            turnRemainingSeconds: 30,
            totalPlayerMatchPower: 0,
            roundsLost: 0,
            winner: null
        };

        renderAiGame();
        openMulliganOverlay();

        if (window.DivanGameSDK && typeof window.DivanGameSDK.loadLeaderboard === 'function') {
            window.DivanGameSDK.loadLeaderboard(currentDiffKey);
        }
    };

    // =========================================================================
    // 3. SIRA TABANLI PvP SAVAŞ EKRANI
    // =========================================================================
    const sendPvpMove = async (payload) => {
        if (actionLock || !activePvpMatchId || !pvpState || pvpState.status !== 'Active') return;
        actionLock = true;
        try {
            const bodyPayload = {
                expectedStateVersion: pvpState.stateVersion,
                ...payload
            };
            const resp = await fetch(`/api/games/mubareze/pvp/matches/${activePvpMatchId}/move`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': getCsrfToken() },
                body: JSON.stringify(bodyPayload)
            });
            const data = await resp.json().catch(() => ({}));
            if (data.state) {
                pvpState = data.state;
                selectedMobileCard = null;
                lastTimeoutPollVersion = -1;
                renderPvpGame();
            }
            if (!resp.ok) {
                turnBannerEl.textContent = `⚠ ${data.message || T('Hamle kabul edilmedi, lütfen tekrar deneyin.', 'The move was not accepted, please try again.')}`;
            }
        } catch {
            lastTimeoutPollVersion = -1;
            turnBannerEl.textContent = T('⚠ Hamle gönderilemedi. Bağlantınızı kontrol edip tekrar deneyin.', '⚠ The move could not be sent. Check your connection and try again.');
        } finally {
            actionLock = false;
        }
    };

    const renderPvpGame = () => {
        if (!pvpState) return;
        const geo = pvpState.currentGeography;
        const isOver = pvpState.status !== 'Active';
        const myTotal = getTotalPower(pvpState.myRows, pvpState.myHorns, pvpState.weather, geo);
        const oppTotal = getTotalPower(pvpState.opponentRows, pvpState.opponentHorns, pvpState.weather, geo);

        if (isOver) {
            stopTurnTimer();
            stopPvpPolling();
            pvpPendingHornCard = null;
            selectedMobileCard = null;
        }
        // Süre dolup sıra geçtiyse yarım kalan Mehter seçimi ekranı kilitlemesin
        if (!pvpState.isMyTurn) pvpPendingHornCard = null;

        renderGeoBanner(geo, pvpState.geographyMode);
        roundBadgeEl.textContent = `⚔ PvP (${pvpState.matchCode}) • ${t('Mubareze_Round', 'Tur')} ${pvpState.currentRound} / 3`;
        updateTimerDisplay(pvpState.turnRemainingSeconds, isOver);

        if (pvpState.status === 'Completed') {
            if (pvpState.isDraw) turnBannerEl.textContent = `⚖ ${t('Mubareze_RoundDraw', 'Mübareze Berabere Bitti')}`;
            else if (pvpState.didIWin) turnBannerEl.textContent = `♛ ${t('Mubareze_MatchWon', 'Zafer Sizin! Mübarezeyi Kazandınız!')}`;
            else turnBannerEl.textContent = `✕ ${t('Mubareze_MatchLost', 'Mağlubiyet')} (${pvpState.winnerUserName || ''})`;
        } else if (pvpPendingHornCard) {
            turnBannerEl.textContent = `🎺 ${t('Mubareze_ChooseRowForHorn', 'Mehter Takımı için kendi savaş hatlarınızdan birini seçin!')}`;
        } else if (pvpState.isMyTurn) {
            turnBannerEl.textContent = `⚔ ${t('Mubareze_YourTurn', 'Sıra Sizde')}`;
        } else {
            turnBannerEl.textContent = `⏳ ${pvpState.opponentUserName} ...`;
        }

        const canAct = !isOver && pvpState.isMyTurn && !pvpState.myPassed && !pvpPendingHornCard;
        syncNizamAndPassButtons(canAct, pvpState.myNizamActive, pvpState.myNizamUsedThisRound);

        renderCommanderBox(oppCmdBox, pvpState.opponentUserName, oppTotal,
            pvpState.opponentGems, pvpState.opponentHandCount, pvpState.opponentDeckCount, pvpState.opponentGraveyardCount, pvpState.opponentPassed, false, !isOver && !pvpState.isMyTurn, pvpState.opponentAvatarImagePath || '');
        renderWeatherBox(pvpState.weather);
        renderBattleLog((pvpState.battleLog || []).map(namedLog));
        renderCommanderBox(playerCmdBox, pvpState.myUserName, myTotal,
            pvpState.myGems, pvpState.myHand.length, pvpState.myDeckCount, pvpState.myGraveyard.length, pvpState.myPassed, true, !isOver && pvpState.isMyTurn, pvpState.myAvatarImagePath || currentPlayerAvatarPath);
        renderMobileHud(pvpState.opponentUserName, oppTotal, pvpState.opponentGems, pvpState.opponentPassed,
            pvpState.myUserName, myTotal, pvpState.myGems, pvpState.myPassed, pvpState.currentRound);

        boardEl.textContent = '';
        const buildPvpRow = (rowsObj, hornsObj, rowName, isMyRow) => {
            const rowEl = document.createElement('div');
            rowEl.className = 'mub-row';
            if (pvpState.weather[rowName]) rowEl.classList.add(`has-weather-${rowName}`);

            const isChoosingHorn = isMyRow && !isOver && pvpPendingHornCard != null && !hornsObj[rowName];
            if (isChoosingHorn) {
                rowEl.classList.add('is-horn-target');
                rowEl.addEventListener('click', () => {
                    const c = pvpPendingHornCard;
                    pvpPendingHornCard = null;
                    sendPvpMove({ moveType: 'PlayCard', cardUid: c.uid, targetRow: rowName });
                });
            }

            const scoreEl = document.createElement('div');
            scoreEl.className = 'mub-row-score';
            scoreEl.textContent = String(getRowPower(rowsObj[rowName] || [], hornsObj, pvpState.weather, geo, rowName));

            const hornEl = document.createElement('div');
            hornEl.className = 'mub-horn-slot';
            if (hornsObj[rowName]) { hornEl.classList.add('is-active'); hornEl.textContent = '🎺 2x'; }
            else { hornEl.textContent = rowIcon(rowName); }

            const tray = document.createElement('div');
            tray.className = 'mub-row-cards';
            (rowsObj[rowName] || []).forEach((c) => {
                const canFire = isMyRow && canAct && rowName === 'siege' && c.maxCooldown > 0 && c.cooldownLeft === 0;
                tray.appendChild(createCardElement(c, {
                    isHand: false,
                    sideHorns: hornsObj,
                    weatherObj: pvpState.weather,
                    geo,
                    rowName,
                    canFireArtillery: canFire,
                    onClick: canFire ? () => sendPvpMove({ moveType: 'ArtilleryFire', cardUid: c.uid }) : null
                }));
            });

            const lbl = document.createElement('span');
            lbl.className = 'mub-row-label-bg';
            lbl.textContent = rowLabel(rowName);

            rowEl.appendChild(scoreEl);
            rowEl.appendChild(hornEl);
            rowEl.appendChild(tray);
            rowEl.appendChild(lbl);
            return rowEl;
        };

        ['siege', 'ranged', 'melee'].forEach((r) => boardEl.appendChild(buildPvpRow(pvpState.opponentRows, pvpState.opponentHorns, r, false)));
        const div = document.createElement('div');
        div.className = 'mub-divider';
        boardEl.appendChild(div);
        ['melee', 'ranged', 'siege'].forEach((r) => boardEl.appendChild(buildPvpRow(pvpState.myRows, pvpState.myHorns, r, true)));

        const handlePlayPvpCard = (c) => {
            if (c.ability === 'horn') {
                pvpPendingHornCard = c;
                renderPvpGame();
                return;
            }
            sendPvpMove({ moveType: 'PlayCard', cardUid: c.uid });
        };

        renderMobilePreview(handlePlayPvpCard);

        handHeaderEl.textContent = '';
        const hL = document.createElement('span');
        hL.textContent = `${t('Mubareze_Hand', 'Elinizdeki Kartlar')} (${pvpState.myHand.length})`;
        handHeaderEl.appendChild(hL);

        const handScroll = handCardsEl.scrollLeft;
        handCardsEl.textContent = '';
        pvpState.myHand.forEach((c) => {
            handCardsEl.appendChild(createCardElement(c, {
                isHand: true,
                geo,
                disabled: !canAct,
                isSelected: selectedMobileCard && selectedMobileCard.uid === c.uid,
                onClick: () => {
                    if (isMobileViewport()) {
                        selectedMobileCard = c;
                        inspectCard(c);
                        renderPvpGame();
                        return;
                    }
                    handlePlayPvpCard(c);
                }
            }));
        });
        handCardsEl.scrollLeft = handScroll;
    };

    const pollPvpMatch = async () => {
        if (playMode !== 'pvp' || viewMode !== 'game' || !activePvpMatchId) return;
        try {
            const resp = await fetch(`/api/games/mubareze/pvp/matches/${activePvpMatchId}`, { headers: { 'Accept': 'application/json' } });
            if (!resp.ok) return;
            const data = await resp.json();
            if (data.success && data.state) {
                const sameMatch = pvpState && pvpState.matchId === data.state.matchId;
                // Hamle yanıtından önce yola çıkmış eski sorgu, yeni durumu geri almasın
                if (sameMatch && data.state.stateVersion < pvpState.stateVersion) return;
                const unchanged = sameMatch && data.state.stateVersion === pvpState.stateVersion && data.state.status === pvpState.status;
                if (unchanged && boardEl.childElementCount > 0) {
                    pvpState.turnRemainingSeconds = data.state.turnRemainingSeconds;
                    return;
                }
                pvpState = data.state;
                renderPvpGame();
                if (pvpState.status !== 'Active') {
                    stopPvpPolling();
                    stopTurnTimer();
                }
            }
        } catch {
            // sessiz
        }
    };

    const openPvpMatch = async (matchId) => {
        matchToken++;
        actionLock = false;
        stopTurnTimer();
        clearPendingTimeouts();
        stopLobbyPolling();
        stopPvpPolling();

        playMode = 'pvp';
        viewMode = 'game';
        activePvpMatchId = matchId;
        pvpState = null;
        pvpPendingHornCard = null;
        selectedMobileCard = null;
        lastTimeoutPollVersion = -1;

        setupScreenEl.style.display = 'none';
        gameStageWrap.style.display = 'flex';
        newMatchBtn.style.display = 'none';

        await pollPvpMatch();
        if (pvpState && pvpState.status === 'Active') {
            startTurnTimer();
            pvpPollTimer = setInterval(pollPvpMatch, 2500);
        }
    };

    // =========================================================================
    // OLAY DİNLEYİCİLERİ
    // =========================================================================
    const triggerNizam = () => {
        if (playMode === 'ai' && state && !state.isMatchOver && state.phase === 'playing' && state.turn === 'player' && !state.player.nizamUsedThisRound) {
            state.player.nizamUsedThisRound = true;
            state.player.nizamActive = true;
            appendAiLog(`✦ ${t('Mubareze_NizamActive', 'Nizam Aktif: Garantili Kritik!')}`);
            renderAiGame();
        } else if (playMode === 'pvp' && pvpState && pvpState.status === 'Active' && pvpState.isMyTurn && !pvpState.myNizamUsedThisRound) {
            sendPvpMove({ moveType: 'NizamFocus' });
        }
    };

    const triggerPass = () => {
        if (actionLock) return;
        if (playMode === 'ai' && state && !state.isMatchOver && state.phase === 'playing' && state.turn === 'player' && !state.player.passed) {
            actionLock = true;
            stopTurnTimer();
            state.player.passed = true;
            state.pendingHornCard = null;
            selectedMobileCard = null;
            afterAiModeAction('player');
        } else if (playMode === 'pvp' && pvpState && pvpState.status === 'Active' && pvpState.isMyTurn && !pvpState.myPassed) {
            sendPvpMove({ moveType: 'Pass' });
        }
    };

    nizamBtn.addEventListener('click', triggerNizam);
    mobileNizamBtn.addEventListener('click', triggerNizam);
    passBtn.addEventListener('click', triggerPass);
    mobilePassBtn.addEventListener('click', triggerPass);

    newMatchBtn.addEventListener('click', () => {
        if (playMode === 'ai') startNewAiMatch(currentDiffKey);
    });

    backSetupBtn.addEventListener('click', () => {
        showSetupScreen(playMode === 'pvp' ? 'pvp' : 'ai');
    });

    // Kurulum ekranı açıkken tüm kart ve savaş alanı görsellerini arka planda önceden yükle (sıfır gecikme)
    const preloadCardAssets = () => {
        const urls = [
            `${IMG_BASE}battlefield-bg.webp`,
            `${IMG_BASE}card-back.webp`,
            ...CARD_TEMPLATES.map((c) => `${IMG_BASE}${c.img}`)
        ];
        const uniqueUrls = [...new Set(urls)];
        const startPreload = () => {
            uniqueUrls.forEach((src) => {
                const img = new Image();
                img.decoding = 'async';
                img.src = src;
            });
        };
        if (typeof window.requestIdleCallback === 'function') {
            window.requestIdleCallback(startPreload, { timeout: 1200 });
        } else {
            setTimeout(startPreload, 250);
        }
    };

    // Başlangıç: Otomatik yardım veya rastgele maç yerine şık Kurulum & Lobi Ekranını aç
    showSetupScreen('ai');
    preloadCardAssets();
    if (window.DivanGameSDK && typeof window.DivanGameSDK.loadLeaderboard === 'function') {
        window.DivanGameSDK.loadLeaderboard(currentDiffKey);
    }
});
