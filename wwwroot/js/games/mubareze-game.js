/**
 * DİVAN MÜBAREZE - İleri Seviye Osmanlı-Türk Taktik Kart Savaş Motoru
 * Coğrafya Modları (Sabit/Dinamik) | Rol & Kritik Vuruş | Nizam | Topçu Cooldown | 30 sn Sıra Süresi | AI & Sıra Tabanlı PvP
 */

document.addEventListener('DOMContentLoaded', () => {
    const mount = document.getElementById('gameBoardMount');
    const diffBar = document.getElementById('gameDifficultySelector');
    const i18nEl = document.getElementById('divanGameI18n');
    const hostEl = document.getElementById('divanGameHost');
    if (!mount || !hostEl) return;

    const isAuthenticated = hostEl.dataset.isAuthenticated === 'true';
    const currentPlayerDisplayName = hostEl.dataset.playerName || '';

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

    const DIFF_CONFIG = {
        apprentice: { label: t('Mubareze_Diff_Apprentice', 'Acemi'), multiplier: 0.85 },
        tactician: { label: t('Mubareze_Diff_Tactician', 'Serdar'), multiplier: 1.15 },
        grandmaster: { label: t('Mubareze_Diff_Grandmaster', 'Veziriazam'), multiplier: 1.50 }
    };

    const GEOGRAPHIES = ['MountainPass', 'SwampMarsh', 'MistyValley', 'OpenSteppe'];
    const ROWS = ['melee', 'ranged', 'siege'];
    const IMG_BASE = '/images/games/mubareze/';

    // 24 Kartlık Karakter Kimlikli, Kritik Şanslı ve Topçu Cooldown'lı Deste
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

        // Topçu & Kuşatma (Siege) - 4 kart (Cooldown mekanikli)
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

    const rowIcon = (row) => (row === 'melee' ? '⚔' : row === 'ranged' ? '🏹' : row === 'siege' ? '💣' : row === 'weather' ? '☁' : '🎺');
    const abilityIcon = (ab) => (ab === 'hero' ? '★' : ab === 'spy' ? '👁' : ab === 'medic' ? '✚' : ab === 'horn' ? '🎺' : ab === 'clear_weather' ? '☀' : ab.startsWith('weather_') ? '❄' : '');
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

    // --- Çalışma Modu & Durum ---
    let playMode = 'ai'; // 'ai' | 'pvp'
    let currentDiffKey = 'apprentice';
    let selectedGeoMode = 'FixedPerMatch';
    let state = null; // AI modu yerel durumu
    let pvpState = null; // PvP modu sunucu durumu
    let activePvpMatchId = null;
    let pvpPollTimer = null;
    let clockTimerId = null;
    let matchToken = 0;
    let pendingTimeouts = [];

    const activeGeography = () => (playMode === 'pvp' && pvpState ? pvpState.currentGeography : (state ? state.geography : 'OpenSteppe'));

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

    const stopPvpPolling = () => {
        if (pvpPollTimer) {
            clearInterval(pvpPollTimer);
            pvpPollTimer = null;
        }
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

    // --- DOM İskeleti ---
    mount.textContent = '';
    const rootEl = document.createElement('div');
    rootEl.className = 'mub-root';

    // 1. Mod & Coğrafya Seçim Çubuğu (AI vs PvP + Coğrafya Modu)
    const modeBarEl = document.createElement('div');
    modeBarEl.className = 'mub-mode-bar';

    const modeTabsEl = document.createElement('div');
    modeTabsEl.className = 'mub-mode-tabs';

    const btnModeAi = document.createElement('button');
    btnModeAi.type = 'button';
    btnModeAi.className = 'sudoku-diff-btn active';
    btnModeAi.textContent = `🤖 ${t('Mubareze_Mode_AI', 'Yapay Zekaya Karşı (AI)')}`;

    const btnModePvp = document.createElement('button');
    btnModePvp.type = 'button';
    btnModePvp.className = 'sudoku-diff-btn';
    btnModePvp.textContent = `⚔ ${t('Mubareze_Mode_PvP', 'Sıra Tabanlı PvP (30 sn)')}`;

    modeTabsEl.appendChild(btnModeAi);
    modeTabsEl.appendChild(btnModePvp);

    const geoControlsEl = document.createElement('div');
    geoControlsEl.className = 'mub-geo-controls';
    const geoSelect = document.createElement('select');
    geoSelect.className = 'mub-geo-select';
    geoSelect.setAttribute('aria-label', 'Coğrafya Modu');

    const optFixed = document.createElement('option');
    optFixed.value = 'FixedPerMatch';
    optFixed.textContent = `🗺 ${t('Mubareze_Geo_Mode_FixedPerMatch', 'Maç Boyu Sabit Coğrafya')}`;
    const optDyn = document.createElement('option');
    optDyn.value = 'DynamicPerRound';
    optDyn.textContent = `🌪 ${t('Mubareze_Geo_Mode_DynamicPerRound', 'Her Raunt Değişen Coğrafya')}`;
    geoSelect.appendChild(optFixed);
    geoSelect.appendChild(optDyn);
    geoControlsEl.appendChild(geoSelect);

    modeBarEl.appendChild(modeTabsEl);
    modeBarEl.appendChild(geoControlsEl);

    // 2. PvP Lobi Paneli (Yalnızca PvP sekmesinde aktif)
    const pvpLobbyEl = document.createElement('div');
    pvpLobbyEl.className = 'mub-pvp-panel';
    pvpLobbyEl.style.display = 'none';

    // 3. Aktif Coğrafya Banner'ı
    const geoBannerEl = document.createElement('div');
    geoBannerEl.className = 'mub-geo-banner';

    // 4. Üst Bilgi Çubuğu (Sıra + 30 sn Sayaç + Nizam + Pas + Yeni Maç)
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
    nizamBtn.textContent = t('Mubareze_NizamBtn', '✦ Nizam (Odaklan)');

    const passBtn = document.createElement('button');
    passBtn.type = 'button';
    passBtn.className = 'btn-ottoman-outline';
    passBtn.style.cssText = 'padding: 0.38rem 0.9rem; font-size: 0.82rem; border-color: var(--danger-rose); color: var(--danger-rose) !important;';
    passBtn.textContent = t('Mubareze_PassBtn', 'Pas Geç');

    const newMatchBtn = document.createElement('button');
    newMatchBtn.type = 'button';
    newMatchBtn.className = 'btn-ottoman-outline';
    newMatchBtn.style.cssText = 'padding: 0.38rem 0.9rem; font-size: 0.82rem;';
    newMatchBtn.textContent = `↻ ${t('Mubareze_NewMatch', 'Yeni Maç')}`;

    topActionsEl.appendChild(roundBadgeEl);
    topActionsEl.appendChild(turnTimerPillEl);
    topActionsEl.appendChild(nizamBtn);
    topActionsEl.appendChild(passBtn);
    topActionsEl.appendChild(newMatchBtn);
    topbarEl.appendChild(turnBannerEl);
    topbarEl.appendChild(topActionsEl);

    // 5. Ana Savaş Alanı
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

    // 6. Oyuncu Eli
    const handPanelEl = document.createElement('div');
    handPanelEl.className = 'mub-hand-panel';
    const handHeaderEl = document.createElement('div');
    handHeaderEl.className = 'mub-hand-header';
    const handCardsEl = document.createElement('div');
    handCardsEl.className = 'mub-hand-cards';
    handPanelEl.appendChild(handHeaderEl);
    handPanelEl.appendChild(handCardsEl);

    const gameStageWrap = document.createElement('div');
    gameStageWrap.style.cssText = 'display: flex; flex-direction: column; gap: 0.85rem;';
    gameStageWrap.appendChild(geoBannerEl);
    gameStageWrap.appendChild(topbarEl);
    gameStageWrap.appendChild(arenaEl);
    gameStageWrap.appendChild(handPanelEl);

    rootEl.appendChild(modeBarEl);
    rootEl.appendChild(pvpLobbyEl);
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

    const inspectCard = (card) => {
        if (!card) return;
        const pwrText = card.power > 0 ? ` (${card.power})` : '';
        inspNameEl.textContent = `${cardName(card)}${pwrText}`;
        inspDescEl.textContent = cardAbilityDesc(card);
    };

    // --- Kart DOM Oluşturucu (Üst/Orta İllüstrasyon + Alt Gradient Şerit: İsim, Güç, Kritik%, Cooldown) ---
    const createCardElement = (card, options = {}) => {
        const {
            isHand = false,
            sideHorns = null,
            weatherObj = null,
            geo = 'OpenSteppe',
            rowName = null,
            disabled = false,
            canFireArtillery = false,
            onClick = null
        } = options;

        const el = document.createElement('div');
        el.className = 'mub-card';
        if (card.isHero) el.classList.add('is-hero');
        if (isHand) el.classList.add('is-hand-card');
        if (disabled) el.classList.add('is-disabled');
        if (canFireArtillery) el.classList.add('is-cannon-ready');

        // 1. Üst/Orta Görsel Alanı
        const artWrap = document.createElement('div');
        artWrap.className = 'mub-card-art';
        const img = document.createElement('img');
        img.src = `${IMG_BASE}${card.img}`;
        img.alt = cardName(card);
        img.loading = 'lazy';
        img.addEventListener('error', () => {
            img.remove();
            const fb = document.createElement('span');
            fb.className = 'mub-card-fallback';
            fb.textContent = '۞';
            artWrap.appendChild(fb);
        });
        artWrap.appendChild(img);

        // 2. Alt Stat ve İsim Şeridi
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

        // 3. Alt Satır: Kritik % ve Topçu Cooldown / Ateş Et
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
        const left = document.createElement('div');
        const nameSpan = document.createElement('span');
        nameSpan.className = 'mub-geo-name';
        nameSpan.textContent = `🗺 ${geoLabel(geo)}`;
        const modeSpan = document.createElement('span');
        modeSpan.className = 'badge-ottoman';
        modeSpan.style.cssText = 'margin-left: 0.55rem; font-size: 0.68rem; padding: 0.12rem 0.45rem;';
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

    const renderBattleLog = (lines) => {
        battleLogEl.textContent = '';
        const hdr = document.createElement('div');
        hdr.style.cssText = 'font-size: 0.7rem; text-transform: uppercase; letter-spacing: 0.8px; color: var(--gold-bright); font-weight: 700; margin-bottom: 0.2rem;';
        hdr.textContent = `📜 ${t('Mubareze_BattleLog', 'Savaş Günlüğü')}`;
        battleLogEl.appendChild(hdr);

        (lines || []).slice(0, 6).forEach((ln) => {
            const row = document.createElement('div');
            row.className = 'mub-log-line';
            row.textContent = ln;
            battleLogEl.appendChild(row);
        });
    };

    const renderCommanderBox = (box, title, totalPower, gems, handCount, deckCount, graveCount, passed, isPlayer, isActiveTurn) => {
        box.textContent = '';
        box.classList.toggle('is-active-turn', isActiveTurn);

        const head = document.createElement('div');
        head.className = 'mub-cmd-head';
        const nameSpan = document.createElement('span');
        nameSpan.className = 'mub-cmd-name';
        nameSpan.textContent = title;
        const pwrSpan = document.createElement('span');
        pwrSpan.className = 'mub-total-power';
        pwrSpan.textContent = String(totalPower);
        head.appendChild(nameSpan);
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
            clear.style.cssText = 'font-size:0.78rem; color:var(--text-dim);';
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

    // =========================================================================
    // AI MODU (COĞRAFYA + KRİTİK + NİZAM + TOPÇU COOLDOWN + 30 SN SIRA SAYACI)
    // =========================================================================
    const appendAiLog = (msg) => {
        if (!state) return;
        state.battleLog.unshift(msg);
        if (state.battleLog.length > 10) state.battleLog.pop();
    };

    const applyDamageToStrongestTarget = (enemySide, dmg, geo) => {
        let target = null;
        let bestPow = 0;
        ROWS.forEach((r) => {
            enemySide.rows[r].forEach((c) => {
                if (c.isHero || c.power <= 0) return;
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

        renderGeoBanner(geo, state.geoMode);
        roundBadgeEl.textContent = `✦ ${t('Mubareze_Round', 'Tur')} ${state.round} / 3`;

        const remSec = Math.max(0, state.turnRemainingSeconds);
        turnTimerPillEl.textContent = `⏱ ${t('Mubareze_TurnTimer', 'Sıra')}: ${remSec}s`;
        turnTimerPillEl.classList.toggle('is-urgent', state.phase === 'playing' && remSec <= 8);

        if (state.phase === 'gameover') {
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

        const isPlayerActive = state.phase === 'playing' && state.turn === 'player' && !state.player.passed && !state.pendingHornCard;
        passBtn.disabled = !isPlayerActive;
        nizamBtn.disabled = !isPlayerActive || state.player.nizamUsedThisRound;
        nizamBtn.classList.toggle('is-active', state.player.nizamActive);
        nizamBtn.textContent = state.player.nizamActive
            ? t('Mubareze_NizamActive', 'Nizam Aktif!')
            : (state.player.nizamUsedThisRound ? t('Mubareze_NizamUsed', 'Nizam Kullanıldı') : t('Mubareze_NizamBtn', '✦ Nizam (Odaklan)'));

        renderCommanderBox(oppCmdBox, `AI (${diffCfg.label})`, getTotalPower(state.ai.rows, state.ai.horns, state.weather, geo),
            state.ai.gems, state.ai.hand.length, state.ai.deck.length, state.ai.graveyard.length, state.ai.passed, false, state.phase === 'playing' && state.turn === 'ai');
        renderWeatherBox(state.weather);
        renderBattleLog(state.battleLog);
        renderCommanderBox(playerCmdBox, currentPlayerDisplayName || t('Mubareze_Title', 'Mübareze'), getTotalPower(state.player.rows, state.player.horns, state.weather, geo),
            state.player.gems, state.player.hand.length, state.player.deck.length, state.player.graveyard.length, state.player.passed, true, state.phase === 'playing' && state.turn === 'player');

        // 6 Savaş Şeridi
        boardEl.textContent = '';
        const buildRow = (side, rowName, isPlayerRow) => {
            const rowEl = document.createElement('div');
            rowEl.className = 'mub-row';
            if (state.weather[rowName]) rowEl.classList.add(`has-weather-${rowName}`);

            const isChoosingHorn = isPlayerRow && state.pendingHornCard != null && !side.horns[rowName];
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
        handHeaderEl.textContent = '';
        const hL = document.createElement('span');
        hL.textContent = `${t('Mubareze_Hand', 'Elinizdeki Kartlar')} (${state.player.hand.length})`;
        const hR = document.createElement('span');
        hR.style.color = 'var(--text-muted)';
        hR.textContent = state.pendingHornCard ? t('Mubareze_ChooseRowForHorn', 'Mehter Takımı için kendi savaş hatlarınızdan birini seçin!') : '';
        handHeaderEl.appendChild(hL);
        handHeaderEl.appendChild(hR);

        handCardsEl.textContent = '';
        state.player.hand.forEach((c) => {
            handCardsEl.appendChild(createCardElement(c, {
                isHand: true,
                geo,
                disabled: !isPlayerActive,
                onClick: () => {
                    if (c.ability === 'horn') {
                        const avail = ROWS.filter((r) => !state.player.horns[r]);
                        if (avail.length === 0) return executeAiModeCardPlay('player', c, 'melee');
                        state.pendingHornCard = c;
                        renderAiGame();
                        return;
                    }
                    executeAiModeCardPlay('player', c);
                }
            }));
        });
    };

    const firePlayerArtillery = (cannon) => {
        if (!state || state.phase !== 'playing' || state.turn !== 'player' || cannon.cooldownLeft > 0) return;
        const dmg = cannon.critDamage + (state.player.nizamActive ? 2 : 0);
        state.player.nizamActive = false;
        const hit = applyDamageToStrongestTarget(state.ai, dmg, state.geography);
        cannon.cooldownLeft = cannon.maxCooldown + (state.geography === 'SwampMarsh' ? 1 : 0);
        appendAiLog(`🔥 ${cardName(cannon)} yaylım ateşi: ${hit || 'Hedef yok'} (CD: ${cannon.cooldownLeft})`);
        afterAiModeAction('player');
    };

    const executeAiModeCardPlay = (actorKey, card, chosenHornRow = null) => {
        const actor = actorKey === 'player' ? state.player : state.ai;
        const enemy = actorKey === 'player' ? state.ai : state.player;
        const idx = actor.hand.findIndex((c) => c.uid === card.uid);
        if (idx >= 0) actor.hand.splice(idx, 1);
        inspectCard(card);

        if (card.ability === 'weather_melee') { state.weather.melee = true; actor.graveyard.push(card); appendAiLog(`❄ ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'weather_ranged') { state.weather.ranged = true; actor.graveyard.push(card); appendAiLog(`🌫 ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'weather_siege') { state.weather.siege = true; actor.graveyard.push(card); appendAiLog(`🌧 ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'clear_weather') { state.weather = { melee: false, ranged: false, siege: false }; actor.graveyard.push(card); appendAiLog(`☀ ${cardName(card)}`); return afterAiModeAction(actorKey); }
        if (card.ability === 'horn') { actor.horns[chosenHornRow || 'melee'] = true; actor.graveyard.push(card); appendAiLog(`🎺 ${cardName(card)} (${rowLabel(chosenHornRow || 'melee')})`); return afterAiModeAction(actorKey); }
        if (card.ability === 'spy') {
            enemy.rows[card.row].push(card);
            drawCards(actor, 2);
            appendAiLog(`👁 ${cardName(card)} (+2 kart)`);
            return afterAiModeAction(actorKey);
        }

        // Birlik sahaya iner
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
            appendAiLog(`💣 ${cardName(card)} salvo: ${hit || 'Hazır'} (CD: ${card.cooldownLeft})`);
        } else if (card.power > 0) {
            const effCrit = getEffectiveCritChance(card, state.geography);
            if (guaranteedCrit || Math.random() * 100 < effCrit) {
                const hit = applyDamageToStrongestTarget(enemy, card.critDamage, state.geography);
                if (hit) {
                    appendAiLog(`⚡ KRİTİK! ${cardName(card)} -> ${hit}`);
                } else {
                    card.moraleBonus = (card.moraleBonus || 0) + card.critDamage;
                    appendAiLog(`⚡ KRİTİK MORAL! ${cardName(card)} (+${card.critDamage})`);
                }
            }
        }

        afterAiModeAction(actorKey);
    };

    const afterAiModeAction = (actorKey) => {
        if (!state || state.phase !== 'playing') return;

        if (state.player.hand.length === 0) state.player.passed = true;
        if (state.ai.hand.length === 0) state.ai.passed = true;

        if (state.player.passed && state.ai.passed) {
            resolveAiModeRound();
            return;
        }

        state.turn = actorKey === 'player'
            ? (state.ai.passed ? 'player' : 'ai')
            : (state.player.passed ? 'ai' : 'player');

        state.turnRemainingSeconds = 30;

        // Sırası gelen tarafın topçu Cooldown'larını 1 tur azalt
        const nextSide = state.turn === 'player' ? state.player : state.ai;
        nextSide.rows.siege.forEach((c) => {
            if (c.cooldownLeft > 0) c.cooldownLeft--;
        });

        renderAiGame();
        if (state.phase === 'playing' && state.turn === 'ai') {
            scheduleTimeout(runAiTurn, 650);
        }
    };

    const runAiTurn = () => {
        if (!state || state.phase !== 'playing' || state.turn !== 'ai' || state.ai.passed) return;
        const ai = state.ai;
        const pl = state.player;
        const geo = state.geography;
        const aiTotal = getTotalPower(ai.rows, ai.horns, state.weather, geo);
        const plTotal = getTotalPower(pl.rows, pl.horns, state.weather, geo);

        // Hazır topçu varsa ateş et!
        const readyCannon = ai.rows.siege.find((c) => c.maxCooldown > 0 && c.cooldownLeft === 0);
        if (readyCannon && !(pl.passed && aiTotal > plTotal)) {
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
            return executeAiModeCardPlay('ai', c, 'melee');
        }

        const spy = ai.hand.find((c) => c.ability === 'spy' && ai.deck.length >= 2);
        if (spy && (!pl.passed || ai.gems === 2)) return executeAiModeCardPlay('ai', spy);

        // En güçlü hamleyi seç
        const ranked = ai.hand.map((c) => ({
            card: c,
            val: c.power > 0 ? Math.max(1, c.power + getGeographyPowerMod(c, geo)) : (c.ability === 'horn' ? 9 : 4)
        })).sort((a, b) => b.val - a.val);

        executeAiModeCardPlay('ai', ranked[0].card, 'melee');
    };

    const resolveAiModeRound = () => {
        if (!state || state.phase !== 'playing') return;
        state.phase = 'resolving';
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

        if (state.player.gems <= 0 || state.ai.gems <= 0) {
            state.phase = 'gameover';
            if (state.ai.gems <= 0 && state.player.gems > 0) state.winner = 'player';
            else if (state.player.gems <= 0 && state.ai.gems > 0) state.winner = 'ai';
            else state.winner = 'draw';
            renderAiGame();

            if (state.winner === 'player') {
                const diffCfg = DIFF_CONFIG[currentDiffKey] || DIFF_CONFIG.apprentice;
                const duration = Math.max(15, state.elapsedSeconds);
                const powerSum = Math.min(600, Math.max(10, state.totalPlayerMatchPower));
                const flawless = state.roundsLost === 0 ? 350 : 0;
                const previewScore = Math.max(200, Math.round(
                    (1200 + flawless + Math.min(400, powerSum * 3) + Math.max(0, (600 - duration) * 0.8)) * diffCfg.multiplier
                ));

                scheduleTimeout(() => {
                    if (window.DivanGameSDK && typeof window.DivanGameSDK.openVictoryModal === 'function') {
                        window.DivanGameSDK.openVictoryModal({
                            difficulty: currentDiffKey,
                            difficultyLabel: diffCfg.label,
                            durationSeconds: duration,
                            mistakes: Math.min(1, state.roundsLost),
                            completedCells: powerSum,
                            previewScore,
                            onPlayAgain: () => startNewAiMatch(currentDiffKey, false)
                        });
                    }
                }, 1100);
            }
            return;
        }

        scheduleTimeout(() => {
            ROWS.forEach((r) => {
                state.player.graveyard.push(...state.player.rows[r]);
                state.ai.graveyard.push(...state.ai.rows[r]);
                state.player.rows[r] = [];
                state.ai.rows[r] = [];
                state.player.horns[r] = false;
                state.ai.horns[r] = false;
            });
            state.weather = { melee: false, ranged: false, siege: false };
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
                appendAiLog(`🗺 ${state.round}. Tur Coğrafyası: ${geoLabel(state.geography)}`);
            }

            state.phase = 'playing';
            state.turn = nextStarter === 'ai' && !state.ai.passed ? 'ai' : 'player';
            state.turnRemainingSeconds = 30;
            renderAiGame();

            if (state.player.passed && state.ai.passed) resolveAiModeRound();
            else if (state.turn === 'ai') scheduleTimeout(runAiTurn, 700);
        }, 1700);
    };

    const openMulliganOverlay = () => {
        overlayBox.textContent = '';
        const h2 = document.createElement('h2');
        h2.style.cssText = 'font-size: 1.55rem; color: var(--gold-bright); margin-bottom: 0.35rem;';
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
        state.phase = 'playing';
        state.turn = 'player';
        state.turnRemainingSeconds = 30;
        renderAiGame();
    };

    const openMedicOverlay = (revivableCards, onPick) => {
        overlayBox.textContent = '';
        const h2 = document.createElement('h2');
        h2.style.cssText = 'font-size: 1.45rem; color: var(--gold-bright); margin-bottom: 0.75rem;';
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

    const startNewAiMatch = (diffKey, showTutorialFirst = false) => {
        matchToken++;
        clearPendingTimeouts();
        stopPvpPolling();
        playMode = 'ai';
        pvpLobbyEl.style.display = 'none';
        gameStageWrap.style.display = 'flex';
        btnModeAi.classList.add('active');
        btnModePvp.classList.remove('active');
        if (diffBar) diffBar.style.display = 'flex';

        currentDiffKey = DIFF_CONFIG[diffKey] ? diffKey : 'apprentice';
        if (diffBar) {
            diffBar.querySelectorAll('[data-difficulty-key]').forEach((b) => {
                b.classList.toggle('active', b.dataset.difficultyKey === currentDiffKey);
            });
        }
        overlayEl.classList.remove('show');

        const pl = createFreshSide();
        const ai = createFreshSide();
        drawCards(pl, 10);
        drawCards(ai, 10);
        const initGeo = GEOGRAPHIES[Math.floor(Math.random() * GEOGRAPHIES.length)];

        state = {
            phase: 'mulligan',
            round: 1,
            turn: 'player',
            mulligansLeft: 2,
            pendingHornCard: null,
            geoMode: selectedGeoMode,
            geography: initGeo,
            weather: { melee: false, ranged: false, siege: false },
            player: pl,
            ai,
            battleLog: [`🗺 ${geoLabel(initGeo)} — ${selectedGeoMode === 'DynamicPerRound' ? t('Mubareze_Geo_Mode_DynamicPerRound', 'Her Raunt Değişen') : t('Mubareze_Geo_Mode_FixedPerMatch', 'Sabit')}`],
            elapsedSeconds: 0,
            turnRemainingSeconds: 30,
            totalPlayerMatchPower: 0,
            roundsLost: 0,
            winner: null
        };

        renderAiGame();
        if (showTutorialFirst && window.DivanGameTutorial && typeof window.DivanGameTutorial.showBeforeStart === 'function') {
            window.DivanGameTutorial.showBeforeStart('mubareze', () => openMulliganOverlay());
        } else {
            openMulliganOverlay();
        }

        if (window.DivanGameSDK && typeof window.DivanGameSDK.loadLeaderboard === 'function') {
            window.DivanGameSDK.loadLeaderboard(currentDiffKey);
        }
    };

    // =========================================================================
    // SIRA TABANLI PvP MODU (KULLANICI ADIYLA MEYDAN OKUMA + 30 SN SÜRE + POLLING)
    // =========================================================================
    const loadPvpLobby = async () => {
        pvpLobbyEl.textContent = '';

        if (!isAuthenticated) {
            const notice = document.createElement('div');
            notice.className = 'divan-guest-notice';
            notice.style.marginTop = '0';
            notice.textContent = `🔒 ${t('Mubareze_PvP_LoginRequired', 'Kullanıcı adıyla PvP meydan okuması göndermek için giriş yapmalısınız.')}`;
            pvpLobbyEl.appendChild(notice);
            return;
        }

        const title = document.createElement('h3');
        title.style.cssText = 'font-size: 1.35rem; color: var(--gold-bright); margin: 0;';
        title.textContent = `⚔ ${t('Mubareze_PvP_LobbyTitle', 'Meydan Okumalar & Aktif PvP Maçları')}`;
        pvpLobbyEl.appendChild(title);

        const form = document.createElement('div');
        form.className = 'mub-pvp-challenge-form';

        const input = document.createElement('input');
        input.type = 'text';
        input.className = 'form-control';
        input.style.maxWidth = '280px';
        input.placeholder = t('Mubareze_PvP_UsernamePlaceholder', 'Rakip kullanıcı adı');

        const btnSend = document.createElement('button');
        btnSend.type = 'button';
        btnSend.className = 'btn-divan-primary';
        btnSend.style.padding = '0.6rem 1.2rem';
        btnSend.textContent = t('Mubareze_PvP_ChallengeBtn', '⚔ Meydan Oku');

        const msgBox = document.createElement('div');
        msgBox.style.cssText = 'font-size: 0.84rem; color: var(--gold-bright); width: 100%;';

        btnSend.addEventListener('click', async () => {
            const opp = input.value.trim();
            if (!opp) return;
            btnSend.disabled = true;
            try {
                const resp = await fetch('/api/games/mubareze/pvp/challenge', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': getCsrfToken() },
                    body: JSON.stringify({ opponentUsername: opp, geographyMode: selectedGeoMode })
                });
                const data = await resp.json().catch(() => ({}));
                msgBox.textContent = data.message || '';
                if (resp.ok && data.success) {
                    input.value = '';
                    loadPvpLobby();
                }
            } finally {
                btnSend.disabled = false;
            }
        });

        form.appendChild(input);
        form.appendChild(btnSend);
        form.appendChild(msgBox);
        pvpLobbyEl.appendChild(form);

        const listWrap = document.createElement('div');
        listWrap.className = 'mub-pvp-list';
        pvpLobbyEl.appendChild(listWrap);

        try {
            const resp = await fetch('/api/games/mubareze/pvp/lobby', { headers: { 'Accept': 'application/json' } });
            if (!resp.ok) return;
            const data = await resp.json();
            const matches = data.matches || [];

            if (matches.length === 0) {
                const empty = document.createElement('div');
                empty.style.cssText = 'font-size: 0.88rem; color: var(--text-muted); padding: 0.5rem 0;';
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
                sub.style.cssText = 'font-size: 0.78rem; color: var(--text-muted);';
                sub.textContent = `${m.status} • ${geoLabel(m.currentGeography)} • ${t('Mubareze_Round', 'Tur')} ${m.currentRound}${m.winnerUserName ? ' • ♛ ' + m.winnerUserName : ''}`;
                info.appendChild(h);
                info.appendChild(sub);

                const acts = document.createElement('div');
                acts.style.cssText = 'display:flex; gap:0.45rem;';

                if (m.isIncomingInvite) {
                    const acc = document.createElement('button');
                    acc.type = 'button';
                    acc.className = 'btn-divan-primary';
                    acc.style.cssText = 'padding:0.35rem 0.85rem; font-size:0.8rem;';
                    acc.textContent = t('Mubareze_PvP_Accept', 'Kabul Et');
                    acc.addEventListener('click', async () => {
                        const r = await fetch(`/api/games/mubareze/pvp/matches/${m.matchId}/accept`, {
                            method: 'POST', headers: { 'RequestVerificationToken': getCsrfToken() }
                        });
                        if (r.ok) openPvpMatch(m.matchId);
                    });

                    const dec = document.createElement('button');
                    dec.type = 'button';
                    dec.className = 'btn-danger-soft';
                    dec.style.cssText = 'padding:0.35rem 0.75rem; font-size:0.8rem;';
                    dec.textContent = t('Mubareze_PvP_Decline', 'Reddet');
                    dec.addEventListener('click', async () => {
                        await fetch(`/api/games/mubareze/pvp/matches/${m.matchId}/decline`, {
                            method: 'POST', headers: { 'RequestVerificationToken': getCsrfToken() }
                        });
                        loadPvpLobby();
                    });
                    acts.appendChild(acc);
                    acts.appendChild(dec);
                } else if (m.status === 'Active' || m.status === 'Completed') {
                    const openBtn = document.createElement('button');
                    openBtn.type = 'button';
                    openBtn.className = 'btn-ottoman-outline';
                    openBtn.style.cssText = 'padding:0.35rem 0.85rem; font-size:0.8rem;';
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

    let pvpPendingHornCard = null;

    const sendPvpMove = async (payload) => {
        if (!activePvpMatchId) return;
        const resp = await fetch(`/api/games/mubareze/pvp/matches/${activePvpMatchId}/move`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': getCsrfToken() },
            body: JSON.stringify(payload)
        });
        const data = await resp.json().catch(() => ({}));
        if (data.state) {
            pvpState = data.state;
            renderPvpGame();
        }
    };

    const renderPvpGame = () => {
        if (!pvpState) return;
        const geo = pvpState.currentGeography;
        renderGeoBanner(geo, pvpState.geographyMode);
        roundBadgeEl.textContent = `⚔ PvP • ${t('Mubareze_Round', 'Tur')} ${pvpState.currentRound} / 3`;

        const remSec = Math.max(0, pvpState.turnRemainingSeconds);
        turnTimerPillEl.textContent = `⏱ ${t('Mubareze_TurnTimer', 'Sıra')}: ${remSec}s`;
        turnTimerPillEl.classList.toggle('is-urgent', pvpState.status === 'Active' && remSec <= 8);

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

        const canAct = pvpState.status === 'Active' && pvpState.isMyTurn && !pvpState.myPassed && !pvpPendingHornCard;
        passBtn.disabled = !canAct;
        nizamBtn.disabled = !canAct || pvpState.myNizamUsedThisRound;
        nizamBtn.classList.toggle('is-active', pvpState.myNizamActive);
        nizamBtn.textContent = pvpState.myNizamActive
            ? t('Mubareze_NizamActive', 'Nizam Aktif!')
            : (pvpState.myNizamUsedThisRound ? t('Mubareze_NizamUsed', 'Nizam Kullanıldı') : t('Mubareze_NizamBtn', '✦ Nizam (Odaklan)'));

        renderCommanderBox(oppCmdBox, pvpState.opponentUserName, getTotalPower(pvpState.opponentRows, pvpState.opponentHorns, pvpState.weather, geo),
            pvpState.opponentGems, pvpState.opponentHandCount, pvpState.opponentDeckCount, pvpState.opponentGraveyardCount, pvpState.opponentPassed, false, pvpState.status === 'Active' && !pvpState.isMyTurn);
        renderWeatherBox(pvpState.weather);
        renderBattleLog(pvpState.battleLog);
        renderCommanderBox(playerCmdBox, pvpState.myUserName, getTotalPower(pvpState.myRows, pvpState.myHorns, pvpState.weather, geo),
            pvpState.myGems, pvpState.myHand.length, pvpState.myDeckCount, pvpState.myGraveyard.length, pvpState.myPassed, true, pvpState.status === 'Active' && pvpState.isMyTurn);

        boardEl.textContent = '';
        const buildPvpRow = (rowsObj, hornsObj, rowName, isMyRow) => {
            const rowEl = document.createElement('div');
            rowEl.className = 'mub-row';
            if (pvpState.weather[rowName]) rowEl.classList.add(`has-weather-${rowName}`);

            const isChoosingHorn = isMyRow && pvpPendingHornCard != null && !hornsObj[rowName];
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

        handHeaderEl.textContent = '';
        const hL = document.createElement('span');
        hL.textContent = `${t('Mubareze_Hand', 'Elinizdeki Kartlar')} (${pvpState.myHand.length})`;
        handHeaderEl.appendChild(hL);

        handCardsEl.textContent = '';
        pvpState.myHand.forEach((c) => {
            handCardsEl.appendChild(createCardElement(c, {
                isHand: true,
                geo,
                disabled: !canAct,
                onClick: () => {
                    if (c.ability === 'horn') {
                        pvpPendingHornCard = c;
                        renderPvpGame();
                        return;
                    }
                    sendPvpMove({ moveType: 'PlayCard', cardUid: c.uid });
                }
            }));
        });
    };

    const pollPvpMatch = async () => {
        if (playMode !== 'pvp' || !activePvpMatchId) return;
        try {
            const resp = await fetch(`/api/games/mubareze/pvp/matches/${activePvpMatchId}`, { headers: { 'Accept': 'application/json' } });
            if (!resp.ok) return;
            const data = await resp.json();
            if (data.success && data.state) {
                pvpState = data.state;
                renderPvpGame();
                if (pvpState.status !== 'Active') stopPvpPolling();
            }
        } catch {
            // sessiz
        }
    };

    const openPvpMatch = async (matchId) => {
        activePvpMatchId = matchId;
        pvpPendingHornCard = null;
        gameStageWrap.style.display = 'flex';
        await pollPvpMatch();
        stopPvpPolling();
        pvpPollTimer = setInterval(pollPvpMatch, 2500);
    };

    // --- 1 Saniyelik Global Kronometre & 30 sn Sıra Süresi Geri Sayımı ---
    clockTimerId = setInterval(() => {
        if (document.hidden) return;
        if (playMode === 'ai' && state && state.phase === 'playing') {
            state.elapsedSeconds++;
            if (state.turn === 'player' && !state.player.passed) {
                state.turnRemainingSeconds = Math.max(0, state.turnRemainingSeconds - 1);
                turnTimerPillEl.textContent = `⏱ ${t('Mubareze_TurnTimer', 'Sıra')}: ${state.turnRemainingSeconds}s`;
                turnTimerPillEl.classList.toggle('is-urgent', state.turnRemainingSeconds <= 8);
                if (state.turnRemainingSeconds <= 0) {
                    state.player.passed = true;
                    state.pendingHornCard = null;
                    appendAiLog(`⏱ ${t('Mubareze_TimeoutNotice', '30 sn süre doldu! Otomatik pas geçildi.')}`);
                    showRoundBanner(`⏱ ${t('Mubareze_TimeoutNotice', '30 sn süre doldu!')}`);
                    afterAiModeAction('player');
                }
            }
        } else if (playMode === 'pvp' && pvpState && pvpState.status === 'Active') {
            pvpState.turnRemainingSeconds = Math.max(0, pvpState.turnRemainingSeconds - 1);
            turnTimerPillEl.textContent = `⏱ ${t('Mubareze_TurnTimer', 'Sıra')}: ${pvpState.turnRemainingSeconds}s`;
            turnTimerPillEl.classList.toggle('is-urgent', pvpState.turnRemainingSeconds <= 8);
            if (pvpState.turnRemainingSeconds === 0) {
                pollPvpMatch();
            }
        }
    }, 1000);

    // --- Olay Dinleyicileri ---
    btnModeAi.addEventListener('click', () => startNewAiMatch(currentDiffKey, false));
    btnModePvp.addEventListener('click', () => {
        matchToken++;
        clearPendingTimeouts();
        stopPvpPolling();
        playMode = 'pvp';
        btnModePvp.classList.add('active');
        btnModeAi.classList.remove('active');
        if (diffBar) diffBar.style.display = 'none';
        pvpLobbyEl.style.display = 'flex';
        if (!activePvpMatchId) gameStageWrap.style.display = 'none';
        loadPvpLobby();
    });

    geoSelect.addEventListener('change', () => {
        selectedGeoMode = geoSelect.value;
        if (playMode === 'ai') startNewAiMatch(currentDiffKey, false);
    });

    nizamBtn.addEventListener('click', () => {
        if (playMode === 'ai' && state && state.phase === 'playing' && state.turn === 'player' && !state.player.nizamUsedThisRound) {
            state.player.nizamUsedThisRound = true;
            state.player.nizamActive = true;
            appendAiLog(`✦ ${t('Mubareze_NizamActive', 'Nizam Aktif: Garantili Kritik!')}`);
            renderAiGame();
        } else if (playMode === 'pvp' && pvpState && pvpState.isMyTurn && !pvpState.myNizamUsedThisRound) {
            sendPvpMove({ moveType: 'NizamFocus' });
        }
    });

    passBtn.addEventListener('click', () => {
        if (playMode === 'ai' && state && state.phase === 'playing' && state.turn === 'player' && !state.player.passed) {
            state.player.passed = true;
            afterAiModeAction('player');
        } else if (playMode === 'pvp' && pvpState && pvpState.isMyTurn && !pvpState.myPassed) {
            sendPvpMove({ moveType: 'Pass' });
        }
    });

    newMatchBtn.addEventListener('click', () => {
        if (playMode === 'ai') startNewAiMatch(currentDiffKey, false);
        else loadPvpLobby();
    });

    if (diffBar) {
        diffBar.addEventListener('click', (e) => {
            const btn = e.target.closest('[data-difficulty-key]');
            if (!btn) return;
            startNewAiMatch(btn.dataset.difficultyKey, false);
        });
    }

    const initialDiff = (hostEl && hostEl.dataset.defaultDifficulty) ? hostEl.dataset.defaultDifficulty : 'apprentice';
    startNewAiMatch(initialDiff, true);
});
