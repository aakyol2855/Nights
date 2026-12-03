/**
 * KULE-İ MİMAR — Geniş 16:9 (1120x630) "İstanbul'da Denge Kulesi"
 * - Saf doğal Matter.js fiziği (gravity.y = 0.85, friction: 0.98, frictionStatic: 15.0, restitution: 0.0)
 * - Yapay tork / Denge Tehlikesi kuvveti YOK — sıfır hoplama, yalnızca doğal ağırlıkla devrilme
 * - 4 Girintili Çıkıntılı Asimetrik Osmanlı Başlangıç Zemini:
 *   1) Üç Burçlu Kale Surları  2) Asimetrik Konak & Baca Çatısı  3) Çukur Avlu (U-Tipi)  4) Merdivenli Kemer Teras
 */
(() => {
    'use strict';

    const mount = document.getElementById('gameBoardMount');
    if (!mount || typeof Matter === 'undefined') return;

    const { Engine, World, Bodies, Body, Composite, Events, Query } = Matter;

    const W = 1120;
    const H = 630;
    const MOBILE_W = 420;
    const MOBILE_H = 640;
    const FIXED_STEP_MS = 1000 / 60;
    const MAX_FRAME_DELTA_MS = 20;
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
    const HITBOX_INSET = 1.5; // Fiziksel çarpışma kutusu BLOCK_SIZE - 3 (sıfır kenar sıkışması)
    const GRID_STEP = BLOCK_SIZE;
    const HOLD_REPEAT_MS = 140;

    const PEDESTAL_Y = H - 52;
    const WATER_Y = H - 12;
    const PX_PER_METER = BLOCK_SIZE;
    const HOLD_REQUIRED_SEC = 3.0;
    const CALM_FOUNDATION_M = 4.0;
    const MAX_SPEED = 14;
    const SETTLE_LOCK_MS = 500;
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
        tryLoad('/images/games/kule-mimar-bg.webp', '/images/games/kule-mimar-bg.png');
    })();

    let engine = null;
    let pedestalBodies = [];
    let pedestalType = 'merdiven';
    let activeBody = null;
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
    let spawnTimerId = null;

    let clouds = [];
    let windStreaks = [];
    let splashes = [];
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
        if (spawnTimerId) {
            clearTimeout(spawnTimerId);
            spawnTimerId = null;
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
            friction: 0.98,
            frictionStatic: 15.0,
            restitution: 0.0,
            slop: 0.05,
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

        const clampSettledVelocities = () => {
            const list = activeBody ? [...settledBodies, activeBody] : settledBodies;
            for (const b of list) {
                if (b.isStatic) continue;
                let vx = b.velocity.x;
                let vy = b.velocity.y;
                let changed = false;

                if (vy < 0) {
                    vx *= 0.8;
                    vy = 0;
                    changed = true;
                }
                const spd = Math.hypot(vx, vy);
                if (spd > MAX_SPEED) {
                    const ratio = MAX_SPEED / spd;
                    vx *= ratio;
                    vy *= ratio;
                    changed = true;
                }
                if (changed) Body.setVelocity(b, { x: vx, y: vy });
            }
        };

        // Her fizik karesinde (beforeUpdate & afterUpdate) yukarı sıçrama ve aşırı hız kilidi
        Events.on(engine, 'beforeUpdate', clampSettledVelocities);
        Events.on(engine, 'afterUpdate', clampSettledVelocities);

        Events.on(engine, 'collisionStart', (evt) => {
            if (!running || paused || !activeBody) return;
            for (const pair of evt.pairs) {
                const bodyA = pair.bodyA.parent;
                const bodyB = pair.bodyB.parent;
                if (bodyA !== activeBody && bodyB !== activeBody) continue;

                const other = bodyA === activeBody ? bodyB : bodyA;
                if (pedestalBodies.includes(other) || settledBodies.includes(other)) {
                    releaseActiveToTower();
                    break;
                }
            }
        });
    }

    function createTetrominoBody(mat, style, spawnX, spawnY, isGiant, isHorasan) {
        const rows = mat.length;
        const cols = mat[0].length;
        const parts = [];
        const cellGrid = [];

        for (let r = 0; r < rows; r++) {
            for (let c = 0; c < cols; c++) {
                if (!mat[r][c]) continue;
                const px = spawnX + (c - (cols - 1) / 2) * CELL;
                const py = spawnY + (r - (rows - 1) / 2) * CELL;
                parts.push(Bodies.rectangle(px, py, CELL - HITBOX_INSET * 2, CELL - HITBOX_INSET * 2, {
                    friction: 0.98,
                    frictionStatic: 15.0,
                    restitution: 0.0,
                    slop: 0.05
                }));
                cellGrid.push({ r, c });
            }
        }

        const compound = Body.create({
            parts,
            friction: 0.98,
            frictionStatic: 15.0,
            restitution: 0.0,
            frictionAir: 0.03,
            slop: 0.05,
            density: isGiant ? 0.0055 : 0.0024,
            label: 'stone'
        });

        compound.kmMeta = { style, mat, cellGrid, isGiant, horasan: isHorasan, welded: false, calmMs: 0 };
        return compound;
    }

    function getHighestStableSettledY() {
        let topY = PEDESTAL_Y;
        for (const b of settledBodies) {
            if (!b.isStatic && b.speed > 0.5) continue;
            if (b.bounds.min.y < topY) topY = b.bounds.min.y;
        }
        return topY;
    }

    function snapActiveToCol(col) {
        if (!activeBody) return;
        const pieceCols = Math.max(1, Math.round((activeBody.bounds.max.x - activeBody.bounds.min.x + HITBOX_INSET * 2) / BLOCK_SIZE));
        const clampedCol = Math.max(0, Math.min(COLS - pieceCols, col));
        const targetMinX = SHAFT_LEFT + clampedCol * BLOCK_SIZE + HITBOX_INSET;
        const dx = targetMinX - activeBody.bounds.min.x;
        Body.setPosition(activeBody, { x: activeBody.position.x + dx, y: activeBody.position.y });
        activeCol = clampedCol;
    }

    function spawnPiece() {
        if (!running || paused || !engine) return;
        if (!nextQueue) nextQueue = pickRandomNextPiece();
        const chosen = nextQueue;
        nextQueue = pickRandomNextPiece();

        const isHorasan = nextHorasan;
        nextHorasan = false;
        const spawnY = Math.min(68, getHighestStableSettledY() - 210);
        const cols = chosen.mat[0].length;
        const startCol = Math.floor((COLS - cols) / 2);
        const body = createTetrominoBody(chosen.mat, chosen.style, SHAFT_CENTER, spawnY, chosen.isGiant, isHorasan);
        activeBody = body;
        snapActiveToCol(startCol);
        World.add(engine.world, body);
    }

    function releaseActiveToTower() {
        if (!activeBody) return;
        const landed = activeBody;
        activeBody = null;

        Body.setVelocity(landed, {
            x: Math.max(-1.2, Math.min(1.2, landed.velocity.x * 0.2)),
            y: Math.max(0, Math.min(2.0, landed.velocity.y * 0.2))
        });

        if (landed.kmMeta?.horasan) {
            Body.setStatic(landed, true);
            landed.kmMeta.welded = true;
        }

        settledBodies.push(landed);
        placedCount += 1;
        if (fogTimer > 0) bonusScore += 60;
        energy = Math.min(100, energy + 26);
        updateTalismanUI();

        clearTimeout(spawnTimerId);
        spawnTimerId = setTimeout(() => {
            if (running && !paused && !activeBody) spawnPiece();
        }, 280);
    }

    function stepActiveHorizontal(dir) {
        if (!running || paused || !activeBody) return;
        const prevPos = { x: activeBody.position.x, y: activeBody.position.y };
        const prevCol = activeCol;
        snapActiveToCol(activeCol + dir);

        if (activeCol === prevCol) return;
        const obstacles = [...pedestalBodies, ...settledBodies];
        const regionHits = Query.region(obstacles, activeBody.bounds);
        if (regionHits.length > 0 && Query.collides(activeBody, regionHits).length > 0) {
            Body.setPosition(activeBody, prevPos);
            activeCol = prevCol;
            return;
        }
        Body.setVelocity(activeBody, { x: 0, y: Math.max(0, activeBody.velocity.y) });
    }

    function rotateActive() {
        if (!running || paused || !activeBody || activeBody.kmMeta?.isGiant) return;
        const prevAngle = activeBody.angle;
        const prevPos = { x: activeBody.position.x, y: activeBody.position.y };
        const prevCol = activeCol;

        Body.rotate(activeBody, Math.PI / 2);
        snapActiveToCol(activeCol);

        const obstacles = [...pedestalBodies, ...settledBodies];
        if (Query.collides(activeBody, obstacles).length > 0) {
            Body.setAngle(activeBody, prevAngle);
            Body.setPosition(activeBody, prevPos);
            activeCol = prevCol;
            return;
        }
        Body.setAngularVelocity(activeBody, 0);
    }

    function fastDropActive() {
        if (!running || paused || !activeBody) return;
        Body.setVelocity(activeBody, { x: 0, y: 8.5 });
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
            if (activeBody && activeBody.position.y < getHighestStableSettledY() - 95) {
                const pos = { x: activeBody.position.x, y: activeBody.position.y };
                const wasHorasan = !!activeBody.kmMeta?.horasan;
                World.remove(engine.world, activeBody);
                activeBody = createTetrominoBody(GIANT_SHAPE, STONE_STYLES[4], pos.x, pos.y, true, wasHorasan);
                World.add(engine.world, activeBody);
            } else {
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

        // 1. İlk 4.0m boyunca sıfır rüzgâr; 4.0m üstünde rüzgâr yalnızca havadaki aktif parçaya etki eder!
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

        // 2. Aktif Düşen Parça İnişi (Yerleşik bloklara HİÇBİR yapay kuvvet uygulanmaz!)
        if (activeBody) {
            const baseFall = mode === 'endless'
                ? 1.85 + Math.min(2.2, maxHeightM * 0.06)
                : 1.85 + Math.min(1.5, placedCount * 0.045);
            const targetVy = stepHold.down ? 8.2 : baseFall;

            Body.setVelocity(activeBody, {
                x: 0,
                y: Math.min(targetVy, Math.max(0.5, activeBody.velocity.y + 0.3))
            });
            Body.setAngularVelocity(activeBody, 0);
            snapActiveToCol(activeCol);

            if (activeBody.position.y > WATER_Y + 30) {
                const dropX = activeBody.position.x;
                World.remove(engine.world, activeBody);
                activeBody = null;
                handleStoneFellIntoWater(dropX);
                if (running) spawnPiece();
            }
        }

        // 3. Sabit Fizik Zaman Adımı (Fixed Timestep: 1000/60 ms — mobil delta sıçraması sıfır!)
        Engine.update(engine, FIXED_STEP_MS);

        // 3b. Oturmuş Blok Kilidi (Anti-Explosion Lock):
        //     Altında destek bulunan ve 500ms boyunca durgun (speed < 0.3) kalan blokları yapıya sabitle!
        const supportPool = [...pedestalBodies, ...settledBodies];
        for (const b of settledBodies) {
            if (b.isStatic || !b.kmMeta) continue;
            if (b.speed < 0.3 && Math.abs(b.angularVelocity) < 0.04) {
                const probeY = b.bounds.max.y + 4;
                const probeMinX = b.bounds.min.x + 4;
                const probeMaxX = b.bounds.max.x - 4;
                let hasSupport = false;
                for (const s of supportPool) {
                    if (s === b) continue;
                    if (s.bounds.max.x > probeMinX && s.bounds.min.x < probeMaxX &&
                        Math.abs(s.bounds.min.y - b.bounds.max.y) <= 7) {
                        hasSupport = true;
                        break;
                    }
                }
                if (hasSupport && probeY <= PEDESTAL_Y + 24) {
                    b.kmMeta.calmMs = (b.kmMeta.calmMs || 0) + dt * 1000;
                    if (b.kmMeta.calmMs >= SETTLE_LOCK_MS) {
                        Body.setStatic(b, true);
                    }
                } else {
                    b.kmMeta.calmMs = 0;
                }
            } else {
                b.kmMeta.calmMs = 0;
            }
        }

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
        ctx.fillStyle = 'rgba(255, 226, 188, 0.16)';
        for (const cl of clouds) {
            ctx.beginPath();
            ctx.ellipse(cl.x, cl.y, cl.rx, cl.ry, 0, 0, Math.PI * 2);
            ctx.fill();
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

    function drawUnifiedBlock(ctx, body) {
        const meta = body.kmMeta;
        if (!meta) return;
        const st = meta.style;
        const mat = meta.mat;
        const grid = meta.cellGrid;
        const rows = mat.length;
        const cols = mat[0].length;
        const half = CELL / 2;

        for (let i = 1; i < body.parts.length; i++) {
            const part = body.parts[i];
            ctx.save();
            ctx.translate(part.position.x, part.position.y);
            ctx.rotate(body.angle);
            ctx.fillStyle = st.base;
            ctx.fillRect(-half - 0.5, -half - 0.5, CELL + 1, CELL + 1);
            ctx.restore();
        }

        for (let i = 1; i < body.parts.length; i++) {
            const part = body.parts[i];
            const cell = grid[i - 1];
            const r = cell.r;
            const c = cell.c;

            const hasTop = r > 0 && mat[r - 1][c] === 1;
            const hasBottom = r < rows - 1 && mat[r + 1][c] === 1;
            const hasLeft = c > 0 && mat[r][c - 1] === 1;
            const hasRight = c < cols - 1 && mat[r][c + 1] === 1;

            ctx.save();
            ctx.translate(part.position.x, part.position.y);
            ctx.rotate(body.angle);

            ctx.strokeStyle = st.arch;
            ctx.lineWidth = 1.1;
            if (st.key === 'firuze') {
                ctx.beginPath();
                ctx.moveTo(0, -half + 5);
                ctx.lineTo(half - 5, 0);
                ctx.lineTo(0, half - 5);
                ctx.lineTo(-half + 5, 0);
                ctx.closePath();
                ctx.stroke();
            } else {
                ctx.fillStyle = 'rgba(0, 0, 0, 0.22)';
                ctx.beginPath();
                ctx.moveTo(-6, half - 4);
                ctx.lineTo(-6, -1);
                ctx.quadraticCurveTo(0, -half + 4, 6, -1);
                ctx.lineTo(6, half - 4);
                ctx.closePath();
                ctx.fill();
                ctx.stroke();
            }

            ctx.strokeStyle = meta.horasan ? '#fef08a' : st.gold;
            ctx.lineWidth = meta.horasan ? 2.8 : 2.0;
            ctx.beginPath();
            if (!hasTop) { ctx.moveTo(-half, -half); ctx.lineTo(half, -half); }
            if (!hasBottom) { ctx.moveTo(-half, half); ctx.lineTo(half, half); }
            if (!hasLeft) { ctx.moveTo(-half, -half); ctx.lineTo(-half, half); }
            if (!hasRight) { ctx.moveTo(half, -half); ctx.lineTo(half, half); }
            ctx.stroke();

            ctx.restore();
        }
    }

    function drawGhostPreview(ctx) {
        if (!activeBody) return;
        const activeParts = activeBody.parts.slice(1);
        const obstacles = [...pedestalBodies, ...settledBodies];

        let minDropDy = PEDESTAL_Y - activeBody.bounds.max.y;
        for (const p of activeParts) {
            const pLeft = p.bounds.min.x + 2.5;
            const pRight = p.bounds.max.x - 2.5;
            const pBottom = p.bounds.max.y;

            for (const obs of obstacles) {
                const oParts = obs.parts.length > 1 ? obs.parts.slice(1) : [obs];
                for (const op of oParts) {
                    if (pRight > op.bounds.min.x && pLeft < op.bounds.max.x) {
                        const dy = op.bounds.min.y - pBottom;
                        if (dy >= -2 && dy < minDropDy) minDropDy = dy;
                    }
                }
            }
        }

        if (minDropDy < 6) return;

        ctx.save();
        ctx.strokeStyle = 'rgba(255, 255, 255, 0.28)';
        ctx.lineWidth = 1.2;
        ctx.beginPath();
        ctx.moveTo(activeBody.bounds.min.x + 4, activeBody.bounds.max.y);
        ctx.lineTo(activeBody.bounds.min.x + 4, activeBody.bounds.max.y + minDropDy);
        ctx.moveTo(activeBody.bounds.max.x - 4, activeBody.bounds.max.y);
        ctx.lineTo(activeBody.bounds.max.x - 4, activeBody.bounds.max.y + minDropDy);
        ctx.stroke();

        ctx.fillStyle = 'rgba(255, 255, 255, 0.14)';
        ctx.strokeStyle = 'rgba(255, 255, 255, 0.85)';
        ctx.lineWidth = 1.6;
        for (const p of activeParts) {
            ctx.save();
            ctx.translate(p.position.x, p.position.y + minDropDy);
            ctx.rotate(activeBody.angle);
            const half = CELL / 2;
            ctx.fillRect(-half, -half, CELL, CELL);
            ctx.strokeRect(-half, -half, CELL, CELL);
            ctx.restore();
        }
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
        ctx.fillText('⬇      Hızlı İniş', cx + 14, cy + 120);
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

    function drawWaterAndSplashes(ctx) {
        ctx.fillStyle = '#bae6fd';
        for (const sp of splashes) {
            ctx.globalAlpha = Math.max(0, sp.life);
            ctx.beginPath();
            ctx.arc(sp.x, sp.y, 3.2, 0, Math.PI * 2);
            ctx.fill();
        }
        ctx.globalAlpha = 1;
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

        for (const b of settledBodies) {
            drawUnifiedBlock(ctx, b);
        }

        drawBosphorusFog(ctx);
        drawGhostPreview(ctx);

        if (activeBody) {
            drawUnifiedBlock(ctx, activeBody);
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
        while (physicsAccumMs >= FIXED_STEP_MS && substeps < 2) {
            stepSimulation(FIXED_STEP_MS / 1000);
            physicsAccumMs -= FIXED_STEP_MS;
            substeps += 1;
        }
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
