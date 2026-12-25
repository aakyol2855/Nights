/**
 * KULE-İ MİMAR — Geniş 16:9 (1120x630) "İstanbul'da Denge Kulesi"
 * - Düşen taş ızgaraya bağlı (kinematik) iner; temas edince Matter.js'e gerçek kütle ve eylemsizlikle devredilir
 * - Ağırlık merkezi desteklenen taş oturup kilitlenir, desteklenmeyen taş doğal olarak devrilir
 * - 4 Girintili Çıkıntılı Asimetrik Osmanlı Başlangıç Zemini:
 *   1) Üç Burçlu Kale Surları  2) Asimetrik Konak & Baca Çatısı  3) Çukur Avlu (U-Tipi)  4) Merdivenli Kemer Teras
 */
(() => {
    'use strict';

    const mount = document.getElementById('gameBoardMount');
    if (!mount || typeof Matter === 'undefined') return;

    const { Engine, World, Bodies, Body, Composite, Events, Query, Vertices } = Matter;

    const W = 1120;
    const H = 630;
    const MOBILE_W = 420;
    const MOBILE_H = 640;
    const FIXED_STEP_MS = 1000 / 60;
    const MAX_FRAME_DELTA_MS = 50;
    const MAX_SUBSTEPS = 4;
    const COLS = 10;
    const BLOCK_SIZE = 34; // 10 sütun * 34px = 340px tam şaft genişliği
    const SHAFT_WIDTH = COLS * BLOCK_SIZE;
    const SHAFT_LEFT = Math.round((W - SHAFT_WIDTH) / 2); // 390
    const SHAFT_RIGHT = SHAFT_LEFT + SHAFT_WIDTH; // 730
    const SHAFT_CENTER = SHAFT_LEFT + SHAFT_WIDTH / 2; // 560
    const COL_W = 28;
    const MOBILE_VIEW_X = Math.round(SHAFT_CENTER - MOBILE_W / 2); // 350 -> şaft + 2 sütun tam ekran!

    let isMobileViewport = window.innerWidth < 768;
    let physicsAccumMs = 0;

    const CELL = BLOCK_SIZE;
    const SIDE_GAP = 1; // Taşın yalnızca yan kenarlarındaki pay; dikeyde boşluk yok ki katlar ızgarayla hizalı kalsın
    const LAND_TOL = 5; // Kenara bu kadar (px) değen taş takılmaz, yanından kayıp iner
    const HOLD_REPEAT_MS = 140;

    const PEDESTAL_Y = H - 52;
    const WATER_Y = H - 12;
    const PX_PER_METER = BLOCK_SIZE;
    const HOLD_REQUIRED_SEC = 3.0;
    const CALM_FOUNDATION_M = 4.0;
    const MAX_SPEED = 14;
    const MAX_SPIN = 0.16;
    const SETTLE_LOCK_MS = 500;
    const LEANING_LOCK_MS = 1800;
    const DROP_SPEED = 15;
    const SPAWN_DELAY_SEC = 0.28;
    const LANDING_GRACE_SEC = 0.22; // Değdikten sonra son bir kaydırma / döndürme payı
    const WIND_PUSH_LIMIT = 60;
    const STONE_PHYSICS = { friction: 0.9, frictionStatic: 2.5, restitution: 0, slop: 0.05 };
    const BEST_SCORE_STORAGE_KEY = 'divan_kule_mimar_best';

    // 4 Mimari Zemin Tipi — 0..9 sütun indeksleriyle en az 2*BLOCK_SIZE belirgin girinti/çıkıntı!
    const FOUNDATION_META = {
        burc: { key: 'burc', label: 'Üç Burçlu Kale Surları', colHeights: [3, 3, 0, 0, 2, 2, 0, 0, 3, 3], capStyle: 'moss' },
        konak: { key: 'konak', label: 'Asimetrik Konak & Baca', colHeights: [4, 2, 2, 2, 0, 0, 0, 0, 0, 0], capStyle: 'moss' },
        avlu: { key: 'avlu', label: 'Çukur Avlu (U-Tipi)', colHeights: [3, 3, 0, 0, 0, 0, 0, 0, 3, 3], capStyle: 'iznik' },
        merdiven: { key: 'merdiven', label: 'Merdivenli Kemer Teras', colHeights: [0, 0, 0, 2, 2, 2, 2, 4, 4, 4], capStyle: 'iznik' }
    };
    const FOUNDATION_KEYS = ['burc', 'konak', 'avlu', 'merdiven'];
    let foundationCycleIdx = 0;

    const RACE_PROFILES = {
        cirak: { key: 'cirak', label: 'Çırak', targetM: 10.0, pedestal: 'merdiven', maxWind: 14 },
        kalfa: { key: 'kalfa', label: 'Kalfa', targetM: 16.0, pedestal: 'konak', maxWind: 22 },
        basmimar: { key: 'basmimar', label: 'Başmimar', targetM: 24.0, pedestal: 'burc', maxWind: 32 }
    };

    const STONE_STYLES = [
        { key: 'firuze', base: '#0e7490', light: '#38bdf8', dark: '#083344', arch: '#e0f2fe', gold: '#fbbf24' },
        { key: 'zumrut', base: '#15803d', light: '#4ade80', dark: '#052e16', arch: '#dcfce7', gold: '#fbbf24' },
        { key: 'safran', base: '#c27803', light: '#fbbf24', dark: '#5c3404', arch: '#fef3c7', gold: '#fde68a' },
        { key: 'yakut', base: '#9f1239', light: '#fb7185', dark: '#4c0519', arch: '#ffe4e6', gold: '#fbbf24' },
        { key: 'kufeki', base: '#cbb68e', light: '#f5ebd6', dark: '#78623d', arch: '#574426', gold: '#f59e0b' }
    ];

    const SHAPES = [
        [[1, 1, 1, 1]],
        [[1, 1], [1, 1]],
        [[0, 1, 0], [1, 1, 1]],
        [[1, 0, 0], [1, 1, 1]],
        [[0, 0, 1], [1, 1, 1]],
        [[1, 1, 0], [0, 1, 1]],
        [[0, 1, 1], [1, 1, 0]]
    ];

    const GIANT_SHAPE = [
        [1, 1, 1, 1, 1, 1],
        [1, 1, 1, 1, 1, 1]
    ];

    let customBgImg = null;
    (() => {
        const tryLoad = (url, fallbackUrl) => {
            const img = new Image();
            img.onload = () => { customBgImg = img; render(); };
            img.onerror = () => { if (fallbackUrl) tryLoad(fallbackUrl, null); };
            img.src = url;
        };
        tryLoad('/images/games/covers/kule-mimar.webp', null);
    })();

    let engine = null;
    let pedestalBodies = [];
    let pedestalType = 'merdiven';
    let activeBody = null;
    let activeFall = 0;
    let activeDropping = false;
    let landingTimer = 0;
    let spawnDelay = 0;
    let windPush = 0;
    let nextQueue = null;
    let settledBodies = [];

    let mode = 'race';
    let raceDiff = 'cirak';
    let running = false;
    let paused = false;
    let gameOver = false;
    let elapsedSec = 0;
    let lives = 3;
    let fallenCount = 0;
    let placedCount = 0;
    let bonusScore = 0;
    let bestRecord = (() => {
        const raw = Number(localStorage.getItem(BEST_SCORE_STORAGE_KEY) || 0);
        if (!Number.isFinite(raw) || raw < 0 || raw > 10000) {
            localStorage.removeItem(BEST_SCORE_STORAGE_KEY);
            return 0;
        }
        return raw;
    })();
    let activeCol = 3;
    let currentHeightM = 0;
    let maxHeightM = 0;
    let holdTimer = 0;
    let cameraY = 0;

    let energy = 50;
    const stock = { horasan: 0, giant: 0, calm: 0 };
    let nextHorasan = false;
    let windCalmTimer = 0;
    let windForce = 0;
    let windTarget = 0;
    let windChangeTimer = 3.5;

    let nextMilestoneM = 5.0;
    let nextFogTriggerM = 12.0;
    let fogTimer = 0;
    let toastTimer = null;

    let clouds = [];
    let windStreaks = [];
    let splashes = [];
    let dust = [];
    let lastTs = 0;
    let rafId = null;

    const stepHold = { down: false, timer: null, dir: 0 };
    const pointer = { active: false, id: null, startX: 0, startY: 0, accumX: 0, startTime: 0, moved: false };

    function currentRaceProfile() {
        return RACE_PROFILES[raceDiff] || RACE_PROFILES.cirak;
    }

    function resolvePedestalType(advanceCycle = false) {
        if (mode === 'race') return currentRaceProfile().pedestal;
        if (advanceCycle) {
            foundationCycleIdx = (foundationCycleIdx + 1) % FOUNDATION_KEYS.length;
        }
        return FOUNDATION_KEYS[foundationCycleIdx];
    }

    function showCanvasToast(msg) {
        const el = document.getElementById('kmToastBanner');
        if (!el) return;
        el.textContent = msg;
        el.classList.add('show');
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => el.classList.remove('show'), 3200);
    }

    function pickRandomNextPiece() {
        const mat = SHAPES[Math.floor(Math.random() * SHAPES.length)];
        const style = STONE_STYLES[Math.floor(Math.random() * STONE_STYLES.length)];
        return { mat, style, isGiant: false };
    }

    function buildUI() {
        mount.innerHTML = `
            <div class="km-shell">
                <div class="km-top-controls">
                    <div class="km-race-subbar" id="kmRaceSubbar">
                        <button type="button" class="km-subdiff-btn active" data-race-diff="cirak">🌱 Çırak (10m • Merdivenli)</button>
                        <button type="button" class="km-subdiff-btn" data-race-diff="kalfa">⚒ Kalfa (16m • Konak Çatısı)</button>
                        <button type="button" class="km-subdiff-btn" data-race-diff="basmimar">👑 Başmimar (24m • Üç Burç)</button>
                    </div>
                    <div class="km-action-btns">
                        <button type="button" id="kmPauseBtn" class="km-action-btn" title="Duraklat (P / Esc)">⏸ Duraklat</button>
                        <button type="button" id="kmRestartBtn" class="km-action-btn" title="Yeniden Başla">🔄 Yeniden Başla</button>
                    </div>
                </div>

                <div class="km-hud-bar">
                    <div class="km-hud-box">
                        <span class="km-hud-lbl">Yükseklik</span>
                        <span class="km-hud-val" id="kmHeightVal">0.0 m</span>
                    </div>
                    <div class="km-hud-box">
                        <span class="km-hud-lbl" id="kmModeMetricLbl">Hedef (Alem)</span>
                        <span class="km-hud-val" id="kmModeMetricVal">10.0 m</span>
                    </div>
                    <div class="km-hud-box">
                        <span class="km-hud-lbl">Rüzgâr</span>
                        <span class="km-hud-val" id="kmWindVal">Sakin</span>
                    </div>
                    <div class="km-hud-box">
                        <span class="km-hud-lbl">Süre</span>
                        <span class="km-hud-val" id="kmTimeVal">00:00</span>
                    </div>
                </div>

                <!-- Mobil Kompakt Tek Satır Üst Bar (< 768px) -->
                <div class="km-mobile-bar" id="kmMobileBar">
                    <div class="km-mobile-stat">
                        <span>Skor</span>
                        <strong id="kmMobScore">0</strong>
                    </div>
                    <div class="km-mobile-stat">
                        <span>Yükseklik</span>
                        <strong id="kmMobHeight">0.0 m</strong>
                    </div>
                    <div class="km-mobile-next-wrap">
                        <span style="font-size:0.62rem; color:var(--text-muted); text-transform:uppercase;">Sıradaki</span>
                        <canvas id="kmMobileNextCanvas" width="46" height="28"></canvas>
                    </div>
                    <button type="button" id="kmMobPauseBtn" class="km-mobile-pause-btn">⏸</button>
                </div>

                <div class="km-canvas-wrap">
                    <div id="kmToastBanner" class="km-toast-banner"></div>
                    <canvas id="kmCanvas" class="km-canvas" width="${W}" height="${H}"></canvas>

                    <div id="kmOverlay" class="km-overlay">
                        <div style="font-size:2.6rem;">🕌</div>
                        <h3 style="margin:0; font-family:var(--font-serif); font-size:1.75rem; color:var(--gold-bright);">Kule-i Mimar</h3>
                        <p id="kmOverlayDesc" style="margin:0; max-width:440px; font-size:0.92rem; color:var(--text-muted); line-height:1.55;">
                            Girintili çıkıntılı Osmanlı kaideleri üzerinde doğal dengeyle kule inşa et!
                        </p>
                        <button type="button" id="kmStartBtn" class="btn-divan-primary" style="padding:0.78rem 1.9rem; font-size:0.96rem;">
                            <span>🔨 İnşaya Başla</span>
                        </button>
                    </div>

                    <div id="kmPauseOverlay" class="km-overlay is-hidden">
                        <div style="font-size:2.4rem;">⏸</div>
                        <h3 style="margin:0; font-family:var(--font-serif); font-size:1.65rem; color:var(--gold-bright);">Oyun Duraklatıldı</h3>
                        <p style="margin:0; font-size:0.88rem; color:var(--text-muted);">Fizik motoru ve süre sayacı durduruldu.</p>
                        <div style="display:flex; gap:0.75rem; flex-wrap:wrap; justify-content:center; margin-top:0.35rem;">
                            <button type="button" id="kmResumeBtn" class="btn-divan-primary" style="padding:0.65rem 1.5rem;">▶ Devam Et</button>
                            <button type="button" id="kmPauseRestartBtn" class="btn-ottoman-outline" style="padding:0.65rem 1.35rem;">🔄 Yeniden Başla</button>
                        </div>
                    </div>
                </div>

                <div class="km-bottom-panel">
                    <div class="km-talismans-bar">
                        <div class="km-energy-head">
                            <span>✨ Mimar Tılsım Enerjisi</span>
                            <strong id="kmEnergyText" style="color:var(--gold-bright);">%50</strong>
                        </div>
                        <div class="km-energy-track">
                            <div id="kmEnergyFill" class="km-energy-fill" style="width:50%;"></div>
                        </div>
                        <div class="km-talisman-btns">
                            <button type="button" class="km-talisman-btn" id="kmBtnHorasan" disabled>
                                <span>🧱 Horasan [1] <span id="kmStockHorasan"></span></span>
                                <span class="km-talisman-sub">Olduğu yere sabitler</span>
                            </button>
                            <button type="button" class="km-talisman-btn" id="kmBtnGiant" disabled>
                                <span>🏛 Dev Taş [2] <span id="kmStockGiant"></span></span>
                                <span class="km-talisman-sub">2x Geniş &amp; Ağır Taş</span>
                            </button>
                            <button type="button" class="km-talisman-btn" id="kmBtnCalm" disabled>
                                <span>🍃 Sükûnet [3] <span id="kmStockCalm"></span></span>
                                <span class="km-talisman-sub">8 sn Rüzgârı Durdur</span>
                            </button>
                        </div>
                    </div>

                    <div class="km-touch-controls">
                        <button type="button" class="km-touch-btn" id="kmTouchLeft" aria-label="1 Blok Sola">◀</button>
                        <button type="button" class="km-touch-btn" id="kmTouchRot" aria-label="90 Derece Döndür">↻</button>
                        <button type="button" class="km-touch-btn" id="kmTouchDown" aria-label="Hızlı İndir">▼</button>
                        <button type="button" class="km-touch-btn" id="kmTouchRight" aria-label="1 Blok Sağa">▶</button>
                    </div>
                </div>
            </div>
        `;

        document.getElementById('kmStartBtn')?.addEventListener('click', startNewGame);
        document.getElementById('kmPauseBtn')?.addEventListener('click', togglePause);
        document.getElementById('kmMobPauseBtn')?.addEventListener('click', togglePause);
        document.getElementById('kmResumeBtn')?.addEventListener('click', togglePause);
        document.getElementById('kmRestartBtn')?.addEventListener('click', startNewGame);
        document.getElementById('kmPauseRestartBtn')?.addEventListener('click', startNewGame);

        document.getElementById('kmBtnHorasan')?.addEventListener('click', () => activateTalisman('horasan'));
        document.getElementById('kmBtnGiant')?.addEventListener('click', () => activateTalisman('giant'));
        document.getElementById('kmBtnCalm')?.addEventListener('click', () => activateTalisman('calm'));

        document.getElementById('kmTouchLeft')?.addEventListener('click', () => stepActiveHorizontal(-1));
        document.getElementById('kmTouchRight')?.addEventListener('click', () => stepActiveHorizontal(1));
        document.getElementById('kmTouchRot')?.addEventListener('click', rotateActive);
        document.getElementById('kmTouchDown')?.addEventListener('click', fastDropActive);

        document.querySelectorAll('#kmRaceSubbar .km-subdiff-btn').forEach((btn) => {
            btn.addEventListener('click', () => {
                const d = btn.dataset.raceDiff;
                if (!d || !RACE_PROFILES[d]) return;
                raceDiff = d;
                document.querySelectorAll('#kmRaceSubbar .km-subdiff-btn').forEach((b) => b.classList.toggle('active', b === btn));
                updateModeDescription();
                if (running || gameOver) startNewGame();
                else {
                    cleanupWorld();
                    initWorld(false);
                    updateHud();
                    render();
                }
            });
        });

        bindCanvasGestures();
    }

    function updateModeDescription() {
        const subbar = document.getElementById('kmRaceSubbar');
        const desc = document.getElementById('kmOverlayDesc');
        if (subbar) subbar.classList.toggle('is-hidden', mode !== 'race');
        if (!desc) return;

        if (mode === 'race') {
            const p = currentRaceProfile();
            const fName = FOUNDATION_META[p.pedestal]?.label || 'Osmanlı Kaidesi';
            desc.textContent = `${p.label}: "${fName}" zemini üzerinde ${p.targetM.toFixed(1)} m Alem seviyesine ulaş ve kuleyi 3 saniye dengede tut!`;
        } else if (mode === 'endless') {
            desc.textContent = 'Sonsuz Miras: Her oyunda farklı girintili Osmanlı zemini! Her +5m geçişinde +1 Tılsım kazan, 12m/22m/32m eşiklerinde Boğaz Sisi’ne karşı yüksel.';
        } else {
            desc.textContent = '3 Can Denge Sınavı: Her oyunda farklı asimetrik temel! Boğaz suyuna düşen her taş 1 can götürür; doğal yerçekimiyle dengeyi koru.';
        }
    }

    function togglePause() {
        if (!running || gameOver) return;
        paused = !paused;
        stopStepRepeat();
        stepHold.down = false;
        pointer.active = false;
        document.getElementById('kmPauseOverlay')?.classList.toggle('is-hidden', !paused);
        const btn = document.getElementById('kmPauseBtn');
        if (btn) btn.textContent = paused ? '▶ Devam Et' : '⏸ Duraklat';
        if (!paused) {
            lastTs = performance.now();
            rafId = requestAnimationFrame(loop);
        } else if (rafId) {
            cancelAnimationFrame(rafId);
            rafId = null;
        }
    }

    function syncViewportMode() {
        const nextMobile = window.innerWidth < 768;
        isMobileViewport = nextMobile;
        const canvas = document.getElementById('kmCanvas');
        if (canvas) {
            const targetW = isMobileViewport ? MOBILE_W : W;
            const targetH = isMobileViewport ? MOBILE_H : H;
            if (canvas.width !== targetW || canvas.height !== targetH) {
                canvas.width = targetW;
                canvas.height = targetH;
            }
        }
        render();
        drawMobileNextPreview();
    }

    function bindCanvasGestures() {
        const canvas = document.getElementById('kmCanvas');
        if (!canvas) return;

        const beginDrag = (clientX, clientY, id) => {
            if (!running || paused || !activeBody) return;
            pointer.active = true;
            pointer.id = id;
            pointer.startX = clientX;
            pointer.startY = clientY;
            pointer.accumX = 0;
            pointer.startTime = performance.now();
            pointer.moved = false;
        };

        const moveDrag = (clientX, clientY) => {
            if (!pointer.active || !running || paused || !activeBody) return;
            const rect = canvas.getBoundingClientRect();
            const logicalW = isMobileViewport ? MOBILE_W : W;
            const scaleX = logicalW / Math.max(1, rect.width);
            const totalDx = (clientX - pointer.startX) * scaleX;
            const totalDy = clientY - pointer.startY;

            if (Math.abs(totalDx) > 8 || Math.abs(totalDy) > 8) pointer.moved = true;

            const stepsNeeded = Math.trunc((totalDx - pointer.accumX) / BLOCK_SIZE);
            if (stepsNeeded !== 0) {
                const dir = stepsNeeded > 0 ? 1 : -1;
                stepActiveHorizontal(dir);
                pointer.accumX += dir * BLOCK_SIZE;
            }
            if (totalDy > 48) {
                fastDropActive();
                pointer.active = false;
            }
        };

        const finishDrag = () => {
            if (!pointer.active) return;
            const dt = performance.now() - pointer.startTime;
            if (!pointer.moved && dt < 240) rotateActive();
            pointer.active = false;
            pointer.id = null;
        };

        // Mobil dokunmatik olaylarda sayfa kaydırmasını kesin engelle (passive: false + preventDefault)
        canvas.addEventListener('touchstart', (e) => {
            if (!running || paused) return;
            e.preventDefault();
            const t = e.touches[0];
            if (t) beginDrag(t.clientX, t.clientY, t.identifier);
        }, { passive: false });

        canvas.addEventListener('touchmove', (e) => {
            if (!running || paused) return;
            e.preventDefault();
            const t = e.touches[0];
            if (t) moveDrag(t.clientX, t.clientY);
        }, { passive: false });

        canvas.addEventListener('touchend', (e) => {
            if (!running || paused) return;
            e.preventDefault();
            finishDrag();
        }, { passive: false });

        // Masaüstü fare sürükleme desteği
        canvas.addEventListener('pointerdown', (e) => {
            if (e.pointerType === 'touch') return;
            beginDrag(e.clientX, e.clientY, e.pointerId);
            canvas.setPointerCapture(e.pointerId);
        });
        canvas.addEventListener('pointermove', (e) => {
            if (e.pointerType === 'touch' || e.pointerId !== pointer.id) return;
            moveDrag(e.clientX, e.clientY);
        });
        canvas.addEventListener('pointerup', (e) => {
            if (e.pointerType === 'touch' || e.pointerId !== pointer.id) return;
            finishDrag();
        });
        canvas.addEventListener('pointercancel', () => {
            pointer.active = false;
            pointer.id = null;
        });

        window.addEventListener('resize', syncViewportMode);
    }

    function stopStepRepeat() {
        if (stepHold.timer) {
            clearInterval(stepHold.timer);
            stepHold.timer = null;
        }
        stepHold.dir = 0;
    }

    function startStepRepeat(dir) {
        if (stepHold.dir === dir && stepHold.timer) return;
        stopStepRepeat();
        stepHold.dir = dir;
        stepActiveHorizontal(dir);
        stepHold.timer = setInterval(() => {
            if (running && !paused && activeBody) stepActiveHorizontal(dir);
        }, HOLD_REPEAT_MS);
    }

    function cleanupWorld() {
        stopStepRepeat();
        if (rafId) {
            cancelAnimationFrame(rafId);
            rafId = null;
        }
        if (engine) {
            Events.off(engine);
            Composite.clear(engine.world, false);
            Engine.clear(engine);
            engine = null;
        }
        pedestalBodies = [];
        settledBodies = [];
        activeBody = null;
    }

    // ==================== 4 GİRİNTİLİ ÇIKINTILI ASİMETRİK OSMANLI ZEMİNİ ====================
    function createPedestalBlock(x, y, w, h, capStyle = 'iznik', arches = 0) {
        const b = Bodies.rectangle(x + w / 2, y + h / 2, w, h, {
            isStatic: true,
            ...STONE_PHYSICS,
            label: 'pedestal'
        });
        b.kmPedRect = { x, y, w, h, capStyle, arches };
        return b;
    }

    function buildPedestalBodies(type) {
        const meta = FOUNDATION_META[type] || FOUNDATION_META.merdiven;
        const heights = meta.colHeights;
        const bodies = [];

        // 1. Ana alt taş köprü temeli (tam 10 sütun = SHAFT_WIDTH)
        bodies.push(createPedestalBlock(SHAFT_LEFT, PEDESTAL_Y, SHAFT_WIDTH, 42, 'iznik', 3));

        // 2. 0..9 sütun dizisindeki her sütunun BLOCK_SIZE katı yüksekliğindeki çıkıntıları (birebir ızgara!)
        let c = 0;
        while (c < COLS) {
            const hUnits = heights[c];
            if (hUnits <= 0) {
                c += 1;
                continue;
            }
            let runEnd = c + 1;
            while (runEnd < COLS && heights[runEnd] === hUnits) {
                runEnd += 1;
            }
            const x = SHAFT_LEFT + c * BLOCK_SIZE;
            const w = (runEnd - c) * BLOCK_SIZE;
            const h = hUnits * BLOCK_SIZE;
            const y = PEDESTAL_Y - h;
            bodies.push(createPedestalBlock(x, y, w, h, meta.capStyle, 0));
            c = runEnd;
        }

        return bodies;
    }

    function initWorld(advanceCycle = false) {
        engine = Engine.create({
            gravity: { x: 0, y: 0.85 },
            positionIterations: 10,
            velocityIterations: 8
        });

        pedestalType = resolvePedestalType(advanceCycle);
        pedestalBodies = buildPedestalBodies(pedestalType);
        World.add(engine.world, pedestalBodies);

        // Emniyet sınırı: normal oyunda devreye girmez, yalnızca uç durumlarda taşın fırlamasını önler
        Events.on(engine, 'beforeUpdate', () => {
            for (const b of settledBodies) {
                if (b.isStatic) continue;
                if (b.speed > MAX_SPEED) {
                    const k = MAX_SPEED / b.speed;
                    Body.setVelocity(b, { x: b.velocity.x * k, y: b.velocity.y * k });
                }
                if (Math.abs(b.angularVelocity) > MAX_SPIN) {
                    Body.setAngularVelocity(b, Math.sign(b.angularVelocity) * MAX_SPIN);
                }
            }
        });
    }

    // Hücreleri olabildiğince az dikdörtgende birleştirir: hücre aralarındaki çentiklere köşe takılmaz
    function mergeCells(mat) {
        const rects = [];
        mat.forEach((row, r) => {
            for (let c = 0; c < row.length; c++) {
                if (!row[c]) continue;
                const c0 = c;
                while (c + 1 < row.length && row[c + 1]) c += 1;
                const above = rects.find((q) => q.c0 === c0 && q.c1 === c && q.r1 === r - 1);
                if (above) above.r1 = r;
                else rects.push({ c0, c1: c, r0: r, r1: r });
            }
        });
        return rects;
    }

    // (centerX, centerY): şeklin sınır kutusunun merkezi (ağırlık merkezi değil)
    function createTetrominoBody(mat, style, centerX, centerY, isGiant, isHorasan) {
        const rows = mat.length;
        const cols = mat[0].length;
        const left = centerX - (cols * CELL) / 2;
        const top = centerY - (rows * CELL) / 2;

        const parts = mergeCells(mat).map((q) => {
            const x0 = left + q.c0 * CELL + SIDE_GAP;
            const x1 = left + (q.c1 + 1) * CELL - SIDE_GAP;
            const y0 = top + q.r0 * CELL;
            const y1 = top + (q.r1 + 1) * CELL;
            return Bodies.rectangle((x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, {
                ...STONE_PHYSICS,
                density: isGiant ? 0.0034 : 0.0024
            });
        });

        const compound = Body.create({ parts, ...STONE_PHYSICS, frictionAir: 0.02, label: 'stone' });

        // Matter.js bileşik cisimde parçaların merkeze uzaklığını (paralel eksen terimi, m·d²) hesaba katmaz.
        // Düzeltilmezse taşlar gerçekte olduğundan 5-25 kat kolay döner ve kuleden fırlar.
        const com = compound.position;
        Body.setInertia(compound, parts.reduce((sum, p) => sum + p.inertia
            + 4 * p.mass * ((p.position.x - com.x) ** 2 + (p.position.y - com.y) ** 2), 0));

        compound.kmMeta = {
            style, mat, isGiant, horasan: isHorasan, welded: false, calmMs: 0,
            offX: centerX - com.x, // ağırlık merkezinden şekil merkezine
            offY: centerY - com.y
        };
        return compound;
    }

    const solidParts = (b) => (b.parts.length > 1 ? b.parts.slice(1) : [b]);
    const towerBodies = () => [...pedestalBodies, ...settledBodies];

    // Dışbükey çokgenin [x0, x1] aralığındaki en üst noktası (eğik taşlarda da doğru)
    function topWithin(verts, x0, x1) {
        let top = Infinity;
        for (let i = 0; i < verts.length; i++) {
            const a = verts[i];
            const b = verts[(i + 1) % verts.length];
            const lo = Math.max(Math.min(a.x, b.x), x0);
            const hi = Math.min(Math.max(a.x, b.x), x1);
            if (lo > hi) continue;
            const dx = b.x - a.x;
            if (Math.abs(dx) < 1e-6) {
                top = Math.min(top, a.y, b.y);
            } else {
                const yAt = (x) => a.y + ((x - a.x) / dx) * (b.y - a.y);
                top = Math.min(top, yAt(lo), yAt(hi));
            }
        }
        return top;
    }

    // Aktif taşın dümdüz aşağı inerse kat edeceği mesafe. Hem iniş hem hayalet önizleme bunu kullanır.
    function freeDropDistance(body) {
        let best = Infinity;
        const obstacles = towerBodies().flatMap(solidParts);
        for (const p of solidParts(body)) {
            const x0 = p.bounds.min.x + LAND_TOL;
            const x1 = p.bounds.max.x - LAND_TOL;
            for (const o of obstacles) {
                if (o.bounds.max.x < x0 || o.bounds.min.x > x1) continue;
                const d = topWithin(o.vertices, x0, x1) - p.bounds.max.y;
                if (d > -CELL * 0.6 && d < best) best = d;
            }
        }
        return best;
    }

    function overlapsTower(body, maxDepth) {
        return Query.collides(body, towerBodies()).some((hit) => hit.depth > maxDepth);
    }

    function getHighestStableSettledY() {
        let topY = PEDESTAL_Y;
        for (const b of settledBodies) {
            if (!b.isStatic && b.speed > 0.5) continue;
            if (b.bounds.min.y < topY) topY = b.bounds.min.y;
        }
        return topY;
    }

    const colToCenterX = (col, cols) => SHAFT_LEFT + (col + cols / 2) * BLOCK_SIZE;
    const activeCenterY = () => activeBody.position.y + activeBody.kmMeta.offY;

    // Aktif taşı (gerekirse yeni matrisle) verilen sütuna koyar; yer doluysa hiçbir şey değiştirmez
    function tryPlaceActive(mat, col, centerY) {
        const cols = mat[0].length;
        const clamped = Math.max(0, Math.min(COLS - cols, col));
        const { style, isGiant, horasan } = activeBody.kmMeta;
        const candidate = createTetrominoBody(mat, style, colToCenterX(clamped, cols), centerY, isGiant, horasan);
        if (overlapsTower(candidate, LAND_TOL)) return false;
        activeBody = candidate;
        activeCol = clamped;
        return true;
    }

    function spawnPiece() {
        if (!running || paused || !engine) return;
        if (!nextQueue) nextQueue = pickRandomNextPiece();
        const chosen = nextQueue;
        nextQueue = pickRandomNextPiece();

        const isHorasan = nextHorasan;
        nextHorasan = false;
        const cols = chosen.mat[0].length;
        activeCol = Math.floor((COLS - cols) / 2);
        activeFall = 0;
        activeDropping = false;
        landingTimer = 0;
        windPush = 0;
        const spawnY = Math.min(68, getHighestStableSettledY() - 210);
        // Aktif taş fizik dünyasına ancak kuleye değince eklenir
        activeBody = createTetrominoBody(chosen.mat, chosen.style, colToCenterX(activeCol, cols), spawnY, chosen.isGiant, isHorasan);
    }

    function releaseActiveToTower() {
        if (!activeBody) return;
        const landed = activeBody;
        const impact = activeFall;
        activeBody = null;
        spawnDelay = SPAWN_DELAY_SEC;

        // Yandaki taşa birkaç piksel biniyorsa fizik itmesin diye en yakın boşluğa hizala
        const base = { x: landed.position.x, y: landed.position.y };
        for (const dx of [0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5, 6, -6]) {
            Body.setPosition(landed, { x: base.x + dx, y: base.y - 0.5 });
            if (!overlapsTower(landed, 0.4)) break;
            Body.setPosition(landed, base);
        }

        World.add(engine.world, landed);
        if (landed.kmMeta.horasan) {
            Body.setStatic(landed, true);
            landed.kmMeta.welded = true;
        } else {
            Body.setVelocity(landed, { x: 0, y: Math.min(1.6, impact * 0.3) });
        }
        spawnDust(landed, impact);

        settledBodies.push(landed);
        placedCount += 1;
        if (fogTimer > 0) bonusScore += 60;
        energy = Math.min(100, energy + 26);
        updateTalismanUI();
    }

    function stepActiveHorizontal(dir) {
        if (!running || paused || !activeBody) return false;
        const target = activeCol + dir;
        if (target < 0 || target > COLS - activeBody.kmMeta.mat[0].length) return false;
        return tryPlaceActive(activeBody.kmMeta.mat, target, activeCenterY());
    }

    function rotateActive() {
        if (!running || paused || !activeBody || activeBody.kmMeta.isGiant) return;
        const mat = activeBody.kmMeta.mat;
        const rotated = mat[0].map((_, c) => mat.map((row) => row[c]).reverse());
        const col = activeCol + Math.trunc((mat[0].length - rotated[0].length) / 2);
        const cy = activeCenterY();
        // Duvar ya da taş dibinde dönüş kilitlenmesin: önce yana, sonra yarım/bir kat yukarı dene
        for (const up of [0, CELL / 2, CELL]) {
            for (const kick of [0, -1, 1, -2, 2]) {
                if (tryPlaceActive(rotated, col + kick, cy - up)) return;
            }
        }
    }

    function fastDropActive() {
        if (!running || paused || !activeBody) return;
        activeDropping = true;
    }

    // Aktif taşın bir fizik adımı: ızgarada düz iniş, temas, kısa düzeltme payı, kuleye devir
    function stepActive(dt) {
        const baseFall = mode === 'endless'
            ? 1.85 + Math.min(2.2, maxHeightM * 0.06)
            : 1.85 + Math.min(1.5, placedCount * 0.045);
        const target = activeDropping ? DROP_SPEED : stepHold.down ? 8.2 : baseFall;
        activeFall = Math.min(target, activeFall + (activeDropping ? 1.6 : 0.3));

        let free = freeDropDistance(activeBody);

        // Rüzgâr havadaki taşı biriken itkiyle sütun sütun sürükler; inişe yakınken dokunmaz
        if (Math.abs(windForce) > 4 && !activeDropping && free > CELL * 2.5) {
            windPush += windForce * dt;
            if (Math.abs(windPush) >= WIND_PUSH_LIMIT) {
                stepActiveHorizontal(Math.sign(windPush));
                windPush = 0;
                free = freeDropDistance(activeBody);
            }
        }

        const move = Math.max(0, Math.min(activeFall, free));
        if (move > 0) {
            Body.setPosition(activeBody, { x: activeBody.position.x, y: activeBody.position.y + move });
        }
        if (free > activeFall) {
            landingTimer = 0;
            return;
        }
        landingTimer += dt;
        if (activeDropping || stepHold.down || landingTimer >= LANDING_GRACE_SEC) releaseActiveToTower();
    }

    // Oturan taşları kilitle: ağırlık merkezi desteğin üstünde, altındaki her şey sabit ve taş durgun olmalı
    function lockRestingStones(dt) {
        const contacts = new Map();
        for (const pair of engine.pairs.list) {
            if (!pair.isActive) continue;
            const a = pair.bodyA.parent;
            const b = pair.bodyB.parent;
            for (let i = 0; i < pair.contactCount; i++) {
                const v = pair.contacts[i].vertex;
                for (const [me, other] of [[a, b], [b, a]]) {
                    if (me.isStatic || !me.kmMeta) continue;
                    // Temas noktasının hemen üstü bu taşın içindeyse alttan destekleniyordur
                    const above = { x: v.x + Math.sign(me.position.x - v.x) * 2, y: v.y - 3 };
                    if (!solidParts(me).some((p) => Vertices.contains(p.vertices, above))) continue;
                    const rec = contacts.get(me) || { min: Infinity, max: -Infinity, firm: true };
                    rec.min = Math.min(rec.min, v.x);
                    rec.max = Math.max(rec.max, v.x);
                    rec.firm = rec.firm && other.isStatic;
                    contacts.set(me, rec);
                }
            }
        }

        for (const b of settledBodies) {
            if (b.isStatic) continue;
            const rec = contacts.get(b);
            if (!rec || !rec.firm || b.speed > 0.3 || Math.abs(b.angularVelocity) > 0.01) {
                b.kmMeta.calmMs = 0;
                continue;
            }
            b.kmMeta.calmMs += dt * 1000;
            const quarter = Math.round(b.angle / (Math.PI / 2)) * (Math.PI / 2);
            const tilt = Math.abs(b.angle - quarter);
            // Dengesiz ya da eğik taş ancak uzun süre kıpırdamazsa (bir yere yaslanmışsa) kilitlenir
            const balanced = b.position.x >= rec.min - 0.5 && b.position.x <= rec.max + 0.5;
            const quick = balanced && tilt < 0.05;
            if (b.kmMeta.calmMs < (quick ? SETTLE_LOCK_MS : LEANING_LOCK_MS)) continue;
            if (tilt < 0.02) Body.setAngle(b, quarter); // küçük sapmalar katlar boyunca birikmesin
            Body.setStatic(b, true);
        }
    }

    function spawnDust(body, impact) {
        const n = Math.min(12, 4 + Math.round(impact));
        for (let i = 0; i < n; i++) {
            const t = Math.random();
            dust.push({
                x: body.bounds.min.x + t * (body.bounds.max.x - body.bounds.min.x),
                y: body.bounds.max.y,
                vx: (t - 0.5) * 90,
                vy: -(10 + Math.random() * 34),
                r: 1.6 + Math.random() * 2.4,
                life: 0.45
            });
        }
    }

    function activateTalisman(kind) {
        if (!running || paused) return;
        const hasStock = stock[kind] > 0;
        if (!hasStock && energy < 100) return;

        if (hasStock) stock[kind] -= 1;
        else energy = 0;

        if (kind === 'horasan') {
            if (activeBody) activeBody.kmMeta.horasan = true;
            else nextHorasan = true;
            showCanvasToast('🧱 Horasan Harcı aktif! Sıradaki taş olduğu yere sabitlenecek.');
        } else if (kind === 'giant') {
            let swapped = false;
            if (activeBody && activeBody.position.y < getHighestStableSettledY() - 95) {
                const cols = GIANT_SHAPE[0].length;
                const col = Math.max(0, Math.min(COLS - cols, activeCol - Math.floor((cols - activeBody.kmMeta.mat[0].length) / 2)));
                const giant = createTetrominoBody(GIANT_SHAPE, STONE_STYLES[4], colToCenterX(col, cols), activeCenterY(), true, activeBody.kmMeta.horasan);
                if (!overlapsTower(giant, LAND_TOL)) {
                    activeBody = giant;
                    activeCol = col;
                    swapped = true;
                }
            }
            if (!swapped) {
                nextQueue = { mat: GIANT_SHAPE, style: STONE_STYLES[4], isGiant: true };
            }
            showCanvasToast('🏛 Dev Kesme Taş hazır!');
        } else if (kind === 'calm') {
            windCalmTimer = 8.0;
            windForce = 0;
            windTarget = 0;
            showCanvasToast('🍃 Rüzgâr Sükûneti — 8 saniye tam dinginlik!');
        }

        updateTalismanUI();
    }

    function updateTalismanUI() {
        const pct = Math.min(100, Math.round(energy));
        const fill = document.getElementById('kmEnergyFill');
        const txt = document.getElementById('kmEnergyText');
        if (fill) fill.style.width = `${pct}%`;
        if (txt) txt.textContent = pct >= 100 ? '✨ HAZIR! (%100)' : `%${pct}`;

        const map = [
            { id: 'kmBtnHorasan', stockEl: 'kmStockHorasan', key: 'horasan' },
            { id: 'kmBtnGiant', stockEl: 'kmStockGiant', key: 'giant' },
            { id: 'kmBtnCalm', stockEl: 'kmStockCalm', key: 'calm' }
        ];

        for (const item of map) {
            const btn = document.getElementById(item.id);
            const sEl = document.getElementById(item.stockEl);
            const cnt = stock[item.key];
            if (sEl) sEl.textContent = cnt > 0 ? `(+${cnt})` : '';
            const ready = running && !paused && (energy >= 100 || cnt > 0);
            if (btn) {
                btn.disabled = !ready;
                btn.classList.toggle('is-ready', ready);
            }
        }
    }

    function spawnWaterSplash(x) {
        for (let i = 0; i < 14; i++) {
            splashes.push({
                x: x + (Math.random() - 0.5) * 28,
                y: WATER_Y,
                vx: (Math.random() - 0.5) * 140,
                vy: -(80 + Math.random() * 140),
                life: 0.75 + Math.random() * 0.35
            });
        }
    }

    function handleStoneFellIntoWater(x) {
        spawnWaterSplash(x);
        fallenCount += 1;
        if (mode === 'survival' || mode === 'endless') {
            lives -= 1;
            if (lives <= 0) finishMatch(false);
        }
    }

    function stepSimulation(dt) {
        if (!running || paused || !engine) return;
        elapsedSec += dt;

        // 1. İlk 4.0m boyunca sıfır rüzgâr; 4.0m üstünde rüzgâr yalnızca havadaki aktif parçayı sürükler
        if (currentHeightM < CALM_FOUNDATION_M || windCalmTimer > 0) {
            if (windCalmTimer > 0) windCalmTimer = Math.max(0, windCalmTimer - dt);
            windForce = 0;
            windTarget = 0;
        } else {
            windChangeTimer -= dt;
            if (windChangeTimer <= 0) {
                windChangeTimer = 3.8 + Math.random() * 3.5;
                const heightScale = Math.min(1.0, (currentHeightM - CALM_FOUNDATION_M) / 10.0);
                let peak = 18;
                if (mode === 'race') peak = currentRaceProfile().maxWind;
                else if (mode === 'endless') peak = Math.min(36, 12 + maxHeightM * 0.7);
                else peak = Math.min(32, 12 + placedCount * 0.85);
                windTarget = (Math.random() * 2 - 1) * peak * (0.35 + 0.65 * heightScale);
            }
            windForce += (windTarget - windForce) * Math.min(1, dt * 1.4);
        }

        // 2. Aktif taşın inişi
        if (activeBody) {
            stepActive(dt);
        } else {
            spawnDelay -= dt;
            if (spawnDelay <= 0) spawnPiece();
        }

        // 3. Sabit fizik zaman adımı ve oturan taşların kilitlenmesi
        Engine.update(engine, FIXED_STEP_MS);
        lockRestingStones(dt);

        // 4. Suya Düşen Blokları Temizle
        const survivors = [];
        for (const b of settledBodies) {
            if (!b.isStatic && (b.position.y > WATER_Y + 30 || b.position.x < SHAFT_LEFT - 120 || b.position.x > SHAFT_RIGHT + 120)) {
                World.remove(engine.world, b);
                handleStoneFellIntoWater(Math.max(SHAFT_LEFT + 10, Math.min(SHAFT_RIGHT - 10, b.position.x)));
            } else {
                survivors.push(b);
            }
        }
        settledBodies = survivors;

        // 5. Durgun Yükseklik & Dinamik Kamera
        const topY = getHighestStableSettledY();
        currentHeightM = Math.max(0, (PEDESTAL_Y - topY) / PX_PER_METER);
        if (currentHeightM > maxHeightM) maxHeightM = currentHeightM;

        const targetCamY = Math.min(0, topY - H * 0.48);
        cameraY += (targetCamY - cameraY) * Math.min(1, dt * 3.8);

        // 6. Sonsuz Miras (+5m Tılsım & Boğaz Sisi)
        if (mode === 'endless') {
            while (maxHeightM >= nextMilestoneM) {
                const pool = ['horasan', 'giant', 'calm'];
                const gift = pool[Math.floor(Math.random() * pool.length)];
                stock[gift] += 1;
                const giftLabel = gift === 'horasan' ? '🧱 Horasan Harcı' : gift === 'giant' ? '🏛 Dev Kesme Taş' : '🍃 Rüzgâr Sükûneti';
                showCanvasToast(`✨ ${nextMilestoneM.toFixed(0)}m Eşiği! +1 ${giftLabel} kazandın!`);
                nextMilestoneM += 5.0;
                updateTalismanUI();
            }

            if (maxHeightM >= nextFogTriggerM) {
                fogTimer = 15.0;
                showCanvasToast('🌫 Boğaz Sisi Bastırdı! (15 sn • 1.5x Puan)');
                nextFogTriggerM += 10.0;
            }
            if (fogTimer > 0) fogTimer = Math.max(0, fogTimer - dt);
        }

        // 7. Kubbe Yüksekliği 3.0s Denge Sayacı
        if (mode === 'race') {
            const targetM = currentRaceProfile().targetM;
            if (currentHeightM >= targetM) {
                holdTimer += dt;
                if (holdTimer >= HOLD_REQUIRED_SEC) finishMatch(true);
            } else {
                holdTimer = 0;
            }
        }

        // 8. Atmosfer Parçacıkları
        for (const cl of clouds) {
            cl.x += (cl.baseSpd + windForce * 0.35) * dt;
            if (cl.x > SHAFT_RIGHT + 60) cl.x = SHAFT_LEFT - 60;
            if (cl.x < SHAFT_LEFT - 60) cl.x = SHAFT_RIGHT + 60;
        }
        if (Math.abs(windForce) > 6 && Math.random() < 0.28) {
            windStreaks.push({
                x: windForce > 0 ? SHAFT_LEFT : SHAFT_RIGHT,
                y: cameraY + Math.random() * H,
                len: 20 + Math.random() * 28,
                spd: windForce * 6
            });
        }
        for (const ws of windStreaks) ws.x += ws.spd * dt;
        windStreaks = windStreaks.filter((ws) => ws.x > SHAFT_LEFT - 40 && ws.x < SHAFT_RIGHT + 40);

        for (const sp of splashes) {
            sp.vy += 380 * dt;
            sp.x += sp.vx * dt;
            sp.y += sp.vy * dt;
            sp.life -= dt;
        }
        splashes = splashes.filter((sp) => sp.life > 0);

        for (const d of dust) {
            d.x += d.vx * dt;
            d.y += d.vy * dt;
            d.life -= dt;
        }
        dust = dust.filter((d) => d.life > 0);

        updateHud();
    }

    function computeScore(wonRace) {
        const diffMult = mode === 'race'
            ? (raceDiff === 'basmimar' ? 1.5 : raceDiff === 'kalfa' ? 1.25 : 1.0)
            : (mode === 'endless' ? 1.35 : 1.2);
        const heightPts = Math.round(maxHeightM * 150 * diffMult);
        const stonePts = placedCount * 40;
        const speedBonus = wonRace ? Math.max(0, Math.round((240 - elapsedSec) * 12)) : 0;
        const flawlessBonus = fallenCount === 0 ? 400 : 0;
        return Math.max(0, heightPts + stonePts + speedBonus + flawlessBonus + bonusScore);
    }

    function finishMatch(wonRace) {
        running = false;
        paused = false;
        gameOver = true;
        stopStepRepeat();
        updateTalismanUI();

        const finalScore = Math.max(50, computeScore(wonRace));
        if (finalScore > bestRecord) {
            bestRecord = finalScore;
            localStorage.setItem(BEST_SCORE_STORAGE_KEY, String(bestRecord));
        }

        const diffLabel = mode === 'race'
            ? `Kubbe Yüksekliği (${currentRaceProfile().label})`
            : mode === 'endless' ? 'Sonsuz Miras' : '3 Can Denge Sınavı';
        const summary = wonRace
            ? `Alem seviyesine (${currentRaceProfile().targetM.toFixed(1)} m) ${Math.floor(elapsedSec)} saniyede ulaşıp 3 saniye dengede tuttunuz!`
            : `Maksimum kule yüksekliğiniz: ${maxHeightM.toFixed(1)} m (${placedCount} taş yerleştirildi).`;

        if (window.DivanGameSDK) {
            window.DivanGameSDK.openVictoryModal({
                difficulty: mode,
                difficultyLabel: diffLabel,
                previewScore: finalScore,
                durationSeconds: Math.max(3, Math.floor(elapsedSec)),
                mistakes: fallenCount,
                icon: wonRace ? '🕌' : mode === 'endless' ? '🌫' : '🧱',
                title: wonRace ? 'Kubbe Tamamlandı!' : mode === 'endless' ? 'Sonsuz Miras Rekoru' : 'İnşa Sona Erdi',
                customSummary: summary,
                onPlayAgain: startNewGame
            });
        }
    }

    function updateHud() {
        const hEl = document.getElementById('kmHeightVal');
        const mLbl = document.getElementById('kmModeMetricLbl');
        const mVal = document.getElementById('kmModeMetricVal');
        const wEl = document.getElementById('kmWindVal');
        const tEl = document.getElementById('kmTimeVal');

        if (hEl) hEl.textContent = `${currentHeightM.toFixed(1)} m`;
        if (mode === 'race') {
            const targetM = currentRaceProfile().targetM;
            if (mLbl) mLbl.textContent = holdTimer > 0 ? 'Denge Sayacı' : 'Hedef (Alem)';
            if (mVal) mVal.textContent = holdTimer > 0
                ? `${Math.max(0, HOLD_REQUIRED_SEC - holdTimer).toFixed(1)} sn`
                : `${targetM.toFixed(1)} m`;
        } else {
            if (mLbl) mLbl.textContent = fogTimer > 0 ? 'Boğaz Sisi' : 'Kalan Can';
            if (mVal) mVal.textContent = fogTimer > 0
                ? `🌫 ${Math.ceil(fogTimer)}s`
                : ('❤️'.repeat(Math.max(0, lives)) || '💔');
        }

        if (wEl) {
            if (windCalmTimer > 0) wEl.textContent = `🍃 ${Math.ceil(windCalmTimer)}s`;
            else if (currentHeightM < CALM_FOUNDATION_M || Math.abs(windForce) < 4) wEl.textContent = 'Sakin';
            else wEl.textContent = `${windForce > 0 ? '→' : '←'} ${Math.round(Math.abs(windForce))}`;
        }

        if (tEl) {
            const m = String(Math.floor(elapsedSec / 60)).padStart(2, '0');
            const s = String(Math.floor(elapsedSec % 60)).padStart(2, '0');
            tEl.textContent = `${m}:${s}`;
        }

        // Mobil Kompakt Tek Satır Bar Güncelleme
        const mobScore = document.getElementById('kmMobScore');
        const mobHeight = document.getElementById('kmMobHeight');
        if (mobScore) mobScore.textContent = String(computeScore(false));
        if (mobHeight) mobHeight.textContent = `${currentHeightM.toFixed(1)} m`;
        drawMobileNextPreview();
    }

    function drawMobileNextPreview() {
        const mc = document.getElementById('kmMobileNextCanvas');
        if (!mc || !nextQueue) return;
        const mctx = mc.getContext('2d');
        if (!mctx) return;
        mctx.clearRect(0, 0, mc.width, mc.height);
        const m = nextQueue.mat;
        const sz = nextQueue.isGiant ? 6 : 8;
        const mw = m[0].length * sz;
        const mh = m.length * sz;
        const ox = (mc.width - mw) / 2;
        const oy = (mc.height - mh) / 2;
        for (let r = 0; r < m.length; r++) {
            for (let c = 0; c < m[0].length; c++) {
                if (!m[r][c]) continue;
                mctx.fillStyle = nextQueue.style.base;
                mctx.fillRect(ox + c * sz, oy + r * sz, sz - 1, sz - 1);
                mctx.strokeStyle = nextQueue.style.gold;
                mctx.lineWidth = 0.7;
                mctx.strokeRect(ox + c * sz, oy + r * sz, sz - 1, sz - 1);
            }
        }
    }

    // ==================== 16:9 "İSTANBUL'DA DENGE KULESİ" ÇİZİMİ ====================

    function drawBackground(ctx) {
        if (customBgImg) {
            ctx.drawImage(customBgImg, 0, 0, W, H);
        } else {
            const sky = ctx.createLinearGradient(0, 0, 0, H);
            sky.addColorStop(0, '#1e2749');
            sky.addColorStop(0.45, '#68456c');
            sky.addColorStop(0.78, '#e39062');
            sky.addColorStop(1, '#263f5c');
            ctx.fillStyle = sky;
            ctx.fillRect(0, 0, W, H);
        }

        const shaftGrad = ctx.createLinearGradient(0, 0, 0, H);
        shaftGrad.addColorStop(0, 'rgba(30, 39, 76, 0.94)');
        shaftGrad.addColorStop(0.35, 'rgba(92, 62, 102, 0.93)');
        shaftGrad.addColorStop(0.72, 'rgba(214, 134, 96, 0.92)');
        shaftGrad.addColorStop(1, 'rgba(130, 96, 118, 0.92)');
        ctx.fillStyle = shaftGrad;
        ctx.fillRect(SHAFT_LEFT, 0, SHAFT_RIGHT - SHAFT_LEFT, H);

        ctx.save();
        ctx.beginPath();
        ctx.rect(SHAFT_LEFT, 0, SHAFT_RIGHT - SHAFT_LEFT, H);
        ctx.clip();
        for (const cl of clouds) {
            ctx.save();
            ctx.translate(cl.x, cl.y);
            ctx.scale(cl.rx * 1.35, cl.ry * 1.6);
            const puff = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
            puff.addColorStop(0, 'rgba(255, 226, 188, 0.26)');
            puff.addColorStop(1, 'rgba(255, 226, 188, 0)');
            ctx.fillStyle = puff;
            ctx.beginPath();
            ctx.arc(0, 0, 1, 0, Math.PI * 2);
            ctx.fill();
            ctx.restore();
        }
        ctx.restore();
    }

    function drawIznikSideColumns(ctx) {
        const targetY = mode === 'race'
            ? PEDESTAL_Y - currentRaceProfile().targetM * PX_PER_METER
            : Math.min(90, getHighestStableSettledY() - 120);

        const colTop = Math.min(cameraY - 40, targetY);
        const colBottom = WATER_Y + 40;
        const colH = colBottom - colTop;

        [SHAFT_LEFT - COL_W, SHAFT_RIGHT].forEach((cx) => {
            const g = ctx.createLinearGradient(cx, 0, cx + COL_W, 0);
            g.addColorStop(0, '#0a2540');
            g.addColorStop(0.5, '#155e75');
            g.addColorStop(1, '#082036');
            ctx.fillStyle = g;
            ctx.fillRect(cx, colTop, COL_W, colH);

            ctx.strokeStyle = '#fbbf24';
            ctx.lineWidth = 1.6;
            ctx.strokeRect(cx + 1, colTop, COL_W - 2, colH);

            ctx.strokeStyle = 'rgba(186, 230, 253, 0.45)';
            ctx.lineWidth = 1;
            const step = 28;
            const startStep = Math.floor(colTop / step) * step;
            for (let y = startStep; y < colBottom; y += step) {
                const mx = cx + COL_W / 2;
                ctx.beginPath();
                ctx.moveTo(mx, y + 5);
                ctx.lineTo(mx + 8, y + step / 2);
                ctx.lineTo(mx, y + step - 5);
                ctx.lineTo(mx - 8, y + step / 2);
                ctx.closePath();
                ctx.stroke();
            }

            const capX = cx + COL_W / 2;
            ctx.fillStyle = '#0e5470';
            ctx.beginPath();
            ctx.arc(capX, targetY, COL_W * 0.58, Math.PI, 0, false);
            ctx.fill();
            ctx.strokeStyle = '#fde68a';
            ctx.lineWidth = 1.6;
            ctx.stroke();
            ctx.beginPath();
            ctx.moveTo(capX, targetY - COL_W * 0.58);
            ctx.lineTo(capX, targetY - COL_W * 0.98);
            ctx.stroke();
            ctx.fillStyle = '#fde68a';
            ctx.beginPath();
            ctx.arc(capX, targetY - COL_W * 1.05, 3, 0, Math.PI * 2);
            ctx.fill();
        });

        if (mode === 'race') {
            const isHolding = holdTimer > 0;
            const lineColor = isHolding ? '#34d399' : '#ffffff';
            ctx.save();
            ctx.setLineDash([10, 7]);
            ctx.strokeStyle = lineColor;
            ctx.lineWidth = 2.5;
            ctx.shadowColor = isHolding ? '#34d399' : '#fde68a';
            ctx.shadowBlur = 10;
            ctx.beginPath();
            ctx.moveTo(SHAFT_LEFT, targetY);
            ctx.lineTo(SHAFT_RIGHT, targetY);
            ctx.stroke();
            ctx.restore();

            ctx.fillStyle = isHolding ? '#34d399' : '#fef08a';
            ctx.font = 'bold 12px serif';
            ctx.textAlign = 'center';
            ctx.fillText(
                isHolding
                    ? `✨ DENGE KORUNUYOR: ${Math.max(0, HOLD_REQUIRED_SEC - holdTimer).toFixed(1)} sn`
                    : `☽ ALEM HEDEFİ (${currentRaceProfile().targetM.toFixed(1)} m)`,
                SHAFT_CENTER,
                targetY - 9
            );
            ctx.textAlign = 'left';
        }
    }

    function drawPedestals(ctx) {
        for (const pb of pedestalBodies) {
            const r = pb.kmPedRect;
            if (!r) continue;

            // Kesme taş kaide gövdesi
            const grad = ctx.createLinearGradient(r.x, r.y, r.x, r.y + r.h);
            grad.addColorStop(0, '#eee4cf');
            grad.addColorStop(0.5, '#c2aa7d');
            grad.addColorStop(1, '#6f5833');
            ctx.fillStyle = grad;
            ctx.fillRect(r.x, r.y, r.w, r.h);

            // Taş derz çizgileri (küfeki duvar dokusu)
            ctx.strokeStyle = 'rgba(72, 54, 28, 0.35)';
            ctx.lineWidth = 1;
            for (let sy = r.y + 14; sy < r.y + r.h - 4; sy += 14) {
                ctx.beginPath();
                ctx.moveTo(r.x, sy);
                ctx.lineTo(r.x + r.w, sy);
                ctx.stroke();
            }

            // Üst yüzey: Yosunlu veya İznik çinili net temas bordürü
            ctx.fillStyle = r.capStyle === 'moss' ? '#2f855a' : '#0e7490';
            ctx.fillRect(r.x, r.y, r.w, 6);
            ctx.fillStyle = r.capStyle === 'moss' ? '#68d391' : '#38bdf8';
            ctx.fillRect(r.x, r.y, r.w, 2);

            ctx.strokeStyle = '#fbbf24';
            ctx.lineWidth = 1.8;
            ctx.strokeRect(r.x, r.y, r.w, r.h);

            // Alt kaidede 3 kemerli taş köprü detayı
            if (r.arches > 0) {
                const archW = r.w / r.arches;
                for (let i = 0; i < r.arches; i++) {
                    const ax = r.x + i * archW + archW / 2;
                    ctx.fillStyle = 'rgba(10, 22, 38, 0.65)';
                    ctx.beginPath();
                    ctx.arc(ax, r.y + r.h, archW * 0.34, Math.PI, 0, false);
                    ctx.closePath();
                    ctx.fill();
                    ctx.strokeStyle = '#fbbf24';
                    ctx.lineWidth = 1.3;
                    ctx.stroke();
                }
            }
        }
    }

    const SPRITE_SCALE = 2;
    const SPRITE_PAD = 4;
    const stoneSprites = new Map();

    // Her taş şekli bir kez ayrı tuvale çizilip saklanır; her karede yalnızca resim olarak basılır
    function getStoneSprite(meta) {
        const key = `${meta.style.key}|${meta.horasan ? 1 : 0}|${meta.mat.map((r) => r.join('')).join('/')}`;
        let sprite = stoneSprites.get(key);
        if (sprite) return sprite;

        const { mat, style: st, horasan } = meta;
        const rows = mat.length;
        const cols = mat[0].length;
        const has = (r, c) => r >= 0 && c >= 0 && r < rows && c < cols && !!mat[r][c];
        sprite = document.createElement('canvas');
        sprite.width = (cols * CELL + SPRITE_PAD * 2) * SPRITE_SCALE;
        sprite.height = (rows * CELL + SPRITE_PAD * 2) * SPRITE_SCALE;
        const g = sprite.getContext('2d');
        g.scale(SPRITE_SCALE, SPRITE_SCALE);
        g.translate(SPRITE_PAD, SPRITE_PAD);

        for (let r = 0; r < rows; r++) {
            for (let c = 0; c < cols; c++) {
                if (!has(r, c)) continue;
                const x = c * CELL;
                const y = r * CELL;
                const l = has(r, c - 1) ? 0 : SIDE_GAP;
                const rt = has(r, c + 1) ? 0 : SIDE_GAP;

                // Gövde: üstten ışık alan kesme taş
                const body = g.createLinearGradient(0, y, 0, y + CELL);
                body.addColorStop(0, st.light);
                body.addColorStop(0.22, st.base);
                body.addColorStop(1, has(r + 1, c) ? st.base : st.dark);
                g.fillStyle = has(r - 1, c) ? st.base : body;
                g.fillRect(x + l, y, CELL - l - rt, CELL);
                if (has(r - 1, c) && !has(r + 1, c)) {
                    const low = g.createLinearGradient(0, y + CELL * 0.45, 0, y + CELL);
                    low.addColorStop(0, 'rgba(0, 0, 0, 0)');
                    low.addColorStop(1, 'rgba(0, 0, 0, 0.38)');
                    g.fillStyle = low;
                    g.fillRect(x + l, y, CELL - l - rt, CELL);
                }

                // Hücreler arası ince derz
                g.strokeStyle = 'rgba(0, 0, 0, 0.2)';
                g.lineWidth = 1;
                g.beginPath();
                if (has(r, c + 1)) { g.moveTo(x + CELL, y + 3); g.lineTo(x + CELL, y + CELL - 3); }
                if (has(r + 1, c)) { g.moveTo(x + 3, y + CELL); g.lineTo(x + CELL - 3, y + CELL); }
                g.stroke();

                // Motif: firuzede İznik yıldızı, diğerlerinde sivri kemerli pencere
                const mx = x + CELL / 2;
                const my = y + CELL / 2;
                g.strokeStyle = st.arch;
                g.lineWidth = 1.2;
                g.globalAlpha = 0.85;
                if (st.key === 'firuze') {
                    g.beginPath();
                    for (let k = 0; k < 16; k++) {
                        const rad = k % 2 ? 5.6 : 10;
                        const an = (k * Math.PI) / 8;
                        g.lineTo(mx + Math.cos(an) * rad, my + Math.sin(an) * rad);
                    }
                    g.closePath();
                    g.stroke();
                    g.fillStyle = st.gold;
                    g.beginPath();
                    g.arc(mx, my, 2.2, 0, Math.PI * 2);
                    g.fill();
                } else {
                    g.fillStyle = 'rgba(0, 0, 0, 0.3)';
                    g.beginPath();
                    g.moveTo(mx - 6, my + 10);
                    g.lineTo(mx - 6, my - 2);
                    g.quadraticCurveTo(mx - 5, my - 7, mx, my - 11);
                    g.quadraticCurveTo(mx + 5, my - 7, mx + 6, my - 2);
                    g.lineTo(mx + 6, my + 10);
                    g.closePath();
                    g.fill();
                    g.stroke();
                }
                g.globalAlpha = 1;
            }
        }

        // Yalnızca dış kenarda altın çerçeve (Horasan harçlı taşta kalın ve parlak)
        g.strokeStyle = horasan ? '#fef08a' : st.gold;
        g.lineWidth = horasan ? 3 : 1.8;
        g.lineCap = 'square';
        const e = g.lineWidth / 2;
        g.beginPath();
        for (let r = 0; r < rows; r++) {
            for (let c = 0; c < cols; c++) {
                if (!has(r, c)) continue;
                const x0 = c * CELL + (has(r, c - 1) ? 0 : SIDE_GAP + e);
                const x1 = (c + 1) * CELL - (has(r, c + 1) ? 0 : SIDE_GAP + e);
                const y0 = r * CELL + (has(r - 1, c) ? 0 : e);
                const y1 = (r + 1) * CELL - (has(r + 1, c) ? 0 : e);
                if (!has(r - 1, c)) { g.moveTo(x0, y0); g.lineTo(x1, y0); }
                if (!has(r + 1, c)) { g.moveTo(x0, y1); g.lineTo(x1, y1); }
                if (!has(r, c - 1)) { g.moveTo(x0, y0); g.lineTo(x0, y1); }
                if (!has(r, c + 1)) { g.moveTo(x1, y0); g.lineTo(x1, y1); }
            }
        }
        g.stroke();

        stoneSprites.set(key, sprite);
        return sprite;
    }

    function drawStone(ctx, body) {
        const meta = body.kmMeta;
        if (!meta) return;
        const sprite = getStoneSprite(meta);
        const w = sprite.width / SPRITE_SCALE;
        const h = sprite.height / SPRITE_SCALE;
        ctx.save();
        ctx.translate(body.position.x, body.position.y);
        ctx.rotate(body.angle);
        ctx.drawImage(sprite, meta.offX - w / 2, meta.offY - h / 2, w, h);
        ctx.restore();
    }

    function drawGhostPreview(ctx) {
        if (!activeBody) return;
        const drop = freeDropDistance(activeBody);
        if (!Number.isFinite(drop) || drop < 6) return;

        const { mat, offX, offY, style } = activeBody.kmMeta;
        const left = activeBody.position.x + offX - (mat[0].length * CELL) / 2;
        const top = activeBody.position.y + offY - (mat.length * CELL) / 2;

        ctx.save();
        // Taşın ineceği sütunları gösteren yumuşak ışık huzmesi
        const beam = ctx.createLinearGradient(0, top, 0, top + drop + mat.length * CELL);
        beam.addColorStop(0, 'rgba(255, 255, 255, 0.02)');
        beam.addColorStop(1, 'rgba(255, 255, 255, 0.13)');
        ctx.fillStyle = beam;
        ctx.fillRect(left, top + mat.length * CELL, mat[0].length * CELL, drop);

        ctx.globalAlpha = 0.55;
        ctx.fillStyle = style.base;
        ctx.strokeStyle = '#ffffff';
        ctx.lineWidth = 1.4;
        mat.forEach((row, r) => row.forEach((v, c) => {
            if (!v) return;
            ctx.fillRect(left + c * CELL + 1, top + drop + r * CELL + 1, CELL - 2, CELL - 2);
            ctx.strokeRect(left + c * CELL + 1.5, top + drop + r * CELL + 1.5, CELL - 3, CELL - 3);
        }));
        ctx.restore();
    }

    function drawConceptSideCards(ctx) {
        const liveScore = computeScore(false);
        const modeTitle = mode === 'race' ? currentRaceProfile().label : mode === 'endless' ? 'Sonsuz' : '3 Can';
        const pedLabel = FOUNDATION_META[pedestalType]?.label || 'Klasik Kaide';

        const drawBadge = (x, y, w, h, title, val, fontSize = 24) => {
            ctx.save();
            ctx.fillStyle = 'rgba(14, 27, 48, 0.9)';
            ctx.strokeStyle = '#d4af37';
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.roundRect(x, y, w, h, 8);
            ctx.fill();
            ctx.stroke();
            ctx.strokeStyle = 'rgba(254, 240, 138, 0.35)';
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.roundRect(x + 4, y + 4, w - 8, h - 8, 5);
            ctx.stroke();

            ctx.fillStyle = '#e5d4a6';
            ctx.font = 'bold 11px serif';
            ctx.textAlign = 'center';
            ctx.fillText(title, x + w / 2, y + 20);
            ctx.fillStyle = '#fef3c7';
            ctx.font = `bold ${fontSize}px serif`;
            ctx.fillText(String(val), x + w / 2, y + h - 14);
            ctx.restore();
        };

        drawBadge(24, 20, 190, 74, 'SKOR', liveScore, 30);
        drawBadge(24, 106, 165, 56, 'SEVİYE / MOD', modeTitle, 17);
        drawBadge(24, 174, 165, 56, '👑 REKOR', Math.max(bestRecord, liveScore), 17);
        drawBadge(24, 242, 165, 48, 'ZEMİN', pedLabel.split(' ')[0] + ' ' + (pedLabel.split(' ')[1] || ''), 12);

        const nx = W - 156;
        const ny = 20;
        const nw = 132;
        const nh = 112;
        ctx.save();
        ctx.fillStyle = 'rgba(14, 27, 48, 0.9)';
        ctx.strokeStyle = '#d4af37';
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.roundRect(nx, ny, nw, nh, 10);
        ctx.fill();
        ctx.stroke();
        ctx.fillStyle = '#fde68a';
        ctx.font = 'bold 12px serif';
        ctx.textAlign = 'center';
        ctx.fillText('SIRADAKİ', nx + nw / 2, ny + 22);

        if (nextQueue) {
            const m = nextQueue.mat;
            const mini = nextQueue.isGiant ? 14 : 18;
            const mw = m[0].length * mini;
            const mh = m.length * mini;
            const ox = nx + (nw - mw) / 2;
            const oy = ny + 32 + (nh - 40 - mh) / 2;
            for (let r = 0; r < m.length; r++) {
                for (let c = 0; c < m[0].length; c++) {
                    if (!m[r][c]) continue;
                    ctx.fillStyle = nextQueue.style.base;
                    ctx.fillRect(ox + c * mini, oy + r * mini, mini - 1, mini - 1);
                    ctx.strokeStyle = nextQueue.style.gold;
                    ctx.lineWidth = 1.2;
                    ctx.strokeRect(ox + c * mini, oy + r * mini, mini - 1, mini - 1);
                }
            }
        }
        ctx.restore();

        const cx = W - 178;
        const cy = H - 226;
        const cw = 154;
        const ch = 206;
        ctx.save();
        ctx.fillStyle = 'rgba(14, 27, 48, 0.9)';
        ctx.strokeStyle = '#d4af37';
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.roundRect(cx, cy, cw, ch, 12);
        ctx.fill();
        ctx.stroke();

        ctx.fillStyle = '#fde68a';
        ctx.font = 'bold 12px serif';
        ctx.textAlign = 'center';
        ctx.fillText('🕌 Dengeyi Koru,', cx + cw / 2, cy + 32);
        ctx.fillText('Yükselmeye Devam Et!', cx + cw / 2, cy + 50);

        ctx.strokeStyle = 'rgba(212, 175, 55, 0.4)';
        ctx.beginPath();
        ctx.moveTo(cx + 16, cy + 64);
        ctx.lineTo(cx + cw - 16, cy + 64);
        ctx.stroke();

        ctx.textAlign = 'left';
        ctx.font = 'bold 11px sans-serif';
        ctx.fillStyle = '#f8fafc';
        ctx.fillText('⬅ ➡   1 Blok Hareket', cx + 14, cy + 92);
        ctx.fillText('⬇ / Boşluk  Hızlı İniş', cx + 14, cy + 120);
        ctx.fillText('R / ⬆  90° Döndür', cx + 14, cy + 148);
        ctx.fillText('1-2-3  Tılsım Kullan', cx + 14, cy + 176);
        ctx.fillStyle = '#93c5fd';
        ctx.fillText('P      Duraklat', cx + 14, cy + 196);
        ctx.restore();
    }

    function drawBosphorusFog(ctx) {
        if (fogTimer <= 0 || settledBodies.length === 0) return;
        const topY = getHighestStableSettledY();
        const fogH = CELL * 3.4;
        const fogGrad = ctx.createLinearGradient(0, topY - 16, 0, topY + fogH);
        fogGrad.addColorStop(0, 'rgba(203, 213, 225, 0.82)');
        fogGrad.addColorStop(0.55, 'rgba(148, 163, 184, 0.72)');
        fogGrad.addColorStop(1, 'rgba(148, 163, 184, 0.0)');

        ctx.save();
        ctx.fillStyle = fogGrad;
        ctx.fillRect(SHAFT_LEFT, topY - 16, SHAFT_RIGHT - SHAFT_LEFT, fogH + 16);
        ctx.fillStyle = 'rgba(241, 245, 249, 0.94)';
        ctx.font = 'bold 11px sans-serif';
        ctx.fillText(`🌫 BOĞAZ SİSİ • ${Math.ceil(fogTimer)} sn (1.5x Puan)`, SHAFT_LEFT + 10, topY + 6);
        ctx.restore();
    }

    function drawDust(ctx) {
        ctx.save();
        ctx.fillStyle = '#e8d9b8';
        for (const d of dust) {
            ctx.globalAlpha = Math.max(0, d.life / 0.45) * 0.7;
            ctx.beginPath();
            ctx.arc(d.x, d.y, d.r, 0, Math.PI * 2);
            ctx.fill();
        }
        ctx.restore();
    }

    // Boğaz suyu: düşen taşların kaybolduğu yer görünür olsun
    function drawWaterAndSplashes(ctx) {
        const level = WATER_Y - 14;
        const wave = (x, phase, amp) => Math.sin(x * 0.045 + elapsedSec * 1.7 + phase) * amp;
        ctx.save();
        [['rgba(14, 74, 110, 0.72)', 0, 0], ['rgba(8, 47, 73, 0.82)', 1.9, 6]].forEach(([fill, phase, dy]) => {
            ctx.fillStyle = fill;
            ctx.beginPath();
            ctx.moveTo(0, H + 60);
            for (let x = 0; x <= W; x += 14) ctx.lineTo(x, level + dy + wave(x, phase, 2.6));
            ctx.lineTo(W, H + 60);
            ctx.closePath();
            ctx.fill();
        });
        ctx.strokeStyle = 'rgba(224, 242, 254, 0.55)';
        ctx.lineWidth = 1.2;
        ctx.beginPath();
        for (let x = 0; x <= W; x += 14) ctx.lineTo(x, level + wave(x, 0, 2.6));
        ctx.stroke();

        ctx.fillStyle = '#bae6fd';
        for (const sp of splashes) {
            ctx.globalAlpha = Math.max(0, Math.min(1, sp.life));
            ctx.beginPath();
            ctx.arc(sp.x, sp.y, 3.2, 0, Math.PI * 2);
            ctx.fill();
        }
        ctx.restore();
    }

    function render() {
        const canvas = document.getElementById('kmCanvas');
        if (!canvas) return;
        const ctx = canvas.getContext('2d');
        if (!ctx) return;

        ctx.clearRect(0, 0, canvas.width, canvas.height);

        ctx.save();
        // Mobilde (<768px) kamerayı doğrudan iki İznik sütunu arasındaki kule şaftına odakla!
        if (isMobileViewport) {
            ctx.translate(-MOBILE_VIEW_X, 0);
        }

        drawBackground(ctx);

        ctx.save();
        ctx.translate(0, -cameraY);

        ctx.strokeStyle = 'rgba(255, 240, 200, 0.34)';
        ctx.lineWidth = 1.5;
        for (const ws of windStreaks) {
            ctx.beginPath();
            ctx.moveTo(ws.x, ws.y);
            ctx.lineTo(ws.x + ws.len, ws.y);
            ctx.stroke();
        }

        drawIznikSideColumns(ctx);
        drawPedestals(ctx);

        for (const b of settledBodies) drawStone(ctx, b);
        drawDust(ctx);

        drawBosphorusFog(ctx);
        drawGhostPreview(ctx);

        if (activeBody) {
            drawStone(ctx, activeBody);
        }

        drawWaterAndSplashes(ctx);
        ctx.restore();

        // Masaüstünde sahne içi altın HUD kartlarını çiz; mobilde üst HTML bar kullanılır
        if (!isMobileViewport) {
            drawConceptSideCards(ctx);
        }
        ctx.restore();
    }

    function loop(ts) {
        if (!running || paused) return;
        if (!lastTs) lastTs = ts;
        const clampedMs = Math.min(MAX_FRAME_DELTA_MS, Math.max(0, ts - lastTs));
        lastTs = ts;
        physicsAccumMs += clampedMs;

        let substeps = 0;
        while (physicsAccumMs >= FIXED_STEP_MS && substeps < MAX_SUBSTEPS) {
            stepSimulation(FIXED_STEP_MS / 1000);
            physicsAccumMs -= FIXED_STEP_MS;
            substeps += 1;
        }
        if (substeps === MAX_SUBSTEPS) physicsAccumMs = 0; // yavaş cihazda gecikme birikmesin
        render();

        if (running && !paused) rafId = requestAnimationFrame(loop);
    }

    function startNewGame() {
        cleanupWorld();
        running = true;
        paused = false;
        gameOver = false;
        elapsedSec = 0;
        lives = 3;
        fallenCount = 0;
        placedCount = 0;
        bonusScore = 0;
        currentHeightM = 0;
        maxHeightM = 0;
        holdTimer = 0;
        cameraY = 0;
        energy = 50;
        stock.horasan = 0;
        stock.giant = 0;
        stock.calm = 0;
        nextHorasan = false;
        windCalmTimer = 0;
        windForce = 0;
        windTarget = 0;
        windChangeTimer = 3.5;
        nextMilestoneM = 5.0;
        nextFogTriggerM = 12.0;
        fogTimer = 0;

        nextQueue = pickRandomNextPiece();
        windStreaks = [];
        splashes = [];
        dust = [];
        spawnDelay = 0;
        stepHold.down = false;
        clouds = Array.from({ length: 5 }, (_, i) => ({
            x: SHAFT_LEFT + (i * 85) % (SHAFT_RIGHT - SHAFT_LEFT),
            y: 70 + (i * 68) % 240,
            rx: 46 + (i % 3) * 16,
            ry: 15 + (i % 2) * 6,
            baseSpd: 5 + (i % 3) * 3
        }));
        lastTs = 0;
        physicsAccumMs = 0;

        initWorld(mode !== 'race');
        document.getElementById('kmOverlay')?.classList.add('is-hidden');
        document.getElementById('kmPauseOverlay')?.classList.add('is-hidden');
        const pBtn = document.getElementById('kmPauseBtn');
        if (pBtn) pBtn.textContent = '⏸ Duraklat';

        showCanvasToast(`🏛 Zemin: ${FOUNDATION_META[pedestalType]?.label || 'Osmanlı Kaidesi'}`);
        spawnPiece();
        updateHud();
        updateTalismanUI();
        rafId = requestAnimationFrame(loop);
    }

    document.querySelectorAll('#gameDifficultySelector .sudoku-diff-btn').forEach((btn) => {
        btn.addEventListener('click', () => {
            const key = btn.dataset.difficultyKey;
            if (key === 'race' || key === 'survival' || key === 'endless') {
                mode = key;
                document.querySelectorAll('#gameDifficultySelector .sudoku-diff-btn').forEach((b) => b.classList.toggle('active', b === btn));
                updateModeDescription();
                if (running || gameOver) startNewGame();
                else {
                    cleanupWorld();
                    initWorld(false);
                    updateHud();
                    render();
                }
            }
        });
    });

    document.addEventListener('keydown', (e) => {
        if (!running) return;
        if (e.key === 'p' || e.key === 'P' || e.key === 'Escape') {
            togglePause();
            e.preventDefault();
            return;
        }
        if (paused) return;

        if (e.key === 'ArrowLeft' || e.key === 'a' || e.key === 'A') {
            if (!e.repeat) startStepRepeat(-1);
            e.preventDefault();
        } else if (e.key === 'ArrowRight' || e.key === 'd' || e.key === 'D') {
            if (!e.repeat) startStepRepeat(1);
            e.preventDefault();
        } else if (e.key === 'ArrowDown' || e.key === 's' || e.key === 'S') {
            stepHold.down = true;
            e.preventDefault();
        } else if (e.key === 'ArrowUp' || e.key === 'w' || e.key === 'W' || e.key === 'r' || e.key === 'R') {
            if (!e.repeat) rotateActive();
            e.preventDefault();
        } else if (e.key === ' ') {
            if (!e.repeat) fastDropActive();
            e.preventDefault();
        } else if (e.key === '1') {
            activateTalisman('horasan');
            e.preventDefault();
        } else if (e.key === '2') {
            activateTalisman('giant');
            e.preventDefault();
        } else if (e.key === '3') {
            activateTalisman('calm');
            e.preventDefault();
        }
    });

    document.addEventListener('keyup', (e) => {
        if (e.key === 'ArrowLeft' || e.key === 'a' || e.key === 'A') {
            if (stepHold.dir === -1) stopStepRepeat();
        } else if (e.key === 'ArrowRight' || e.key === 'd' || e.key === 'D') {
            if (stepHold.dir === 1) stopStepRepeat();
        } else if (e.key === 'ArrowDown' || e.key === 's' || e.key === 'S') {
            stepHold.down = false;
        }
    });

    buildUI();
    updateModeDescription();
    nextQueue = pickRandomNextPiece();
    initWorld(false);
    syncViewportMode();
})();
