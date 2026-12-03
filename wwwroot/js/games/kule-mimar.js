/**
 * KULE-İ MİMAR — Tricky Towers Tarzı Fizik Tabanlı Osmanlı Kule İnşa Oyunu
 * 2D Rijit Cisim Fiziği (Kütle Merkezi, Tork/Devrilme, Yan Rüzgâr, Mimar Tılsımları)
 */
(() => {
    'use strict';

    const mount = document.getElementById('gameBoardMount');
    if (!mount) return;

    const W = 480;
    const H = 600;
    const CELL = 28;
    const PLATFORM_W = 240;
    const PLATFORM_X = (W - PLATFORM_W) / 2;
    const PLATFORM_Y = H - 56;
    const TARGET_HEIGHT_M = 12.0; // Alem seviyesi (Kubbe Yüksekliği modu)
    const PX_PER_METER = 32;
    const HOLD_REQUIRED_SEC = 3.0;

    const STONE_STYLES = [
        { name: 'kesme', base: '#c9b38c', light: '#e5d4b3', dark: '#8c7451', accent: '#6e5838' },
        { name: 'iznik', base: '#146b82', light: '#38bdf8', dark: '#0c4a6e', accent: '#e0f2fe' },
        { name: 'mermer', base: '#e5e7eb', light: '#ffffff', dark: '#9ca3af', accent: '#d4af37' },
        { name: 'kubbe', base: '#14532d', light: '#22c55e', dark: '#052e16', accent: '#fbbf24' }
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

    const GIANT_SHAPE = [[1, 1, 1, 1, 1], [1, 1, 1, 1, 1]];

    let mode = 'race'; // 'race' | 'survival'
    let running = false;
    let gameOver = false;
    let elapsedSec = 0;
    let lives = 3;
    let fallenCount = 0;
    let placedCount = 0;
    let maxHeightM = 0;
    let currentHeightM = 0;
    let holdTimer = 0;
    let cameraY = 0;

    let energy = 40; // 0..100 (100 olunca tılsım hazır)
    let nextHorasan = false;
    let nextGiant = false;
    let windCalmTimer = 0;
    let windForce = 0;
    let windTarget = 0;
    let windChangeTimer = 3.5;

    let activePiece = null;
    let towerBlocks = [];
    let fallingDebris = [];
    let windParticles = [];
    let lastTs = 0;
    let rafId = null;

    const keys = { left: false, right: false, down: false };
    let moveCooldown = 0;

    function buildUI() {
        mount.innerHTML = `
            <div class="km-shell">
                <div class="km-hud-bar">
                    <div class="km-hud-box">
                        <span class="km-hud-lbl">Yükseklik</span>
                        <span class="km-hud-val" id="kmHeightVal">0.0 m</span>
                    </div>
                    <div class="km-hud-box">
                        <span class="km-hud-lbl" id="kmModeMetricLbl">Hedef (Alem)</span>
                        <span class="km-hud-val" id="kmModeMetricVal">${TARGET_HEIGHT_M.toFixed(1)} m</span>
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

                <div class="km-canvas-wrap">
                    <canvas id="kmCanvas" class="km-canvas" width="${W}" height="${H}"></canvas>
                    <div id="kmOverlay" class="km-overlay">
                        <div style="font-size:2.4rem;">🕌</div>
                        <h3 style="margin:0; font-family:var(--font-serif); font-size:1.55rem; color:var(--gold-bright);">Kule-i Mimar</h3>
                        <p id="kmOverlayDesc" style="margin:0; max-width:340px; font-size:0.88rem; color:var(--text-muted); line-height:1.5;">
                            Kesme taş ve İznik çinili blokları rüzgâra karşı dengede tutarak Alem seviyesine ulaş!
                        </p>
                        <button type="button" id="kmStartBtn" class="btn-divan-primary" style="padding:0.7rem 1.6rem;">
                            <span>🔨 İnşaya Başla</span>
                        </button>
                    </div>
                </div>

                <div class="km-talismans-bar">
                    <div style="display:flex; justify-content:space-between; font-size:0.76rem; color:var(--text-muted);">
                        <span>✨ Mimar Tılsım Enerjisi</span>
                        <span id="kmEnergyText">%40</span>
                    </div>
                    <div class="km-energy-track">
                        <div id="kmEnergyFill" class="km-energy-fill" style="width:40%;"></div>
                    </div>
                    <div class="km-talisman-btns">
                        <button type="button" class="km-talisman-btn" id="kmBtnHorasan" data-talisman="horasan" disabled>
                            <span>🧱 Horasan Harcı</span>
                            <span style="font-size:0.65rem; opacity:0.8;">Kaymaz Sabitle</span>
                        </button>
                        <button type="button" class="km-talisman-btn" id="kmBtnGiant" data-talisman="giant" disabled>
                            <span>🪨 Dev Kesme Taş</span>
                            <span style="font-size:0.65rem; opacity:0.8;">Geniş Taban</span>
                        </button>
                        <button type="button" class="km-talisman-btn" id="kmBtnCalm" data-talisman="calm" disabled>
                            <span>🌬 Rüzgâr Sükûneti</span>
                            <span style="font-size:0.65rem; opacity:0.8;">8 sn Rüzgâr Durur</span>
                        </button>
                    </div>
                </div>

                <div class="km-touch-controls">
                    <button type="button" class="km-touch-btn" id="kmTouchLeft" aria-label="Sol">◀</button>
                    <button type="button" class="km-touch-btn" id="kmTouchRot" aria-label="Döndür">↻</button>
                    <button type="button" class="km-touch-btn" id="kmTouchDown" aria-label="Hızlı İndir">▼</button>
                    <button type="button" class="km-touch-btn" id="kmTouchRight" aria-label="Sağ">▶</button>
                    <button type="button" class="km-touch-btn" id="kmTouchTalisman" aria-label="Tılsım">✨</button>
                </div>

                <div class="km-help-line">
                    Klavye: <strong>←/→</strong> veya <strong>A/D</strong> hareket • <strong>↑/W</strong> döndür • <strong>↓/S</strong> hızlı indir • <strong>Space</strong> Horasan Harcı
                </div>
            </div>
        `;

        document.getElementById('kmStartBtn')?.addEventListener('click', startNewGame);
        document.getElementById('kmBtnHorasan')?.addEventListener('click', () => activateTalisman('horasan'));
        document.getElementById('kmBtnGiant')?.addEventListener('click', () => activateTalisman('giant'));
        document.getElementById('kmBtnCalm')?.addEventListener('click', () => activateTalisman('calm'));

        document.getElementById('kmTouchLeft')?.addEventListener('click', () => nudgePiece(-CELL * 0.5));
        document.getElementById('kmTouchRight')?.addEventListener('click', () => nudgePiece(CELL * 0.5));
        document.getElementById('kmTouchRot')?.addEventListener('click', rotateActivePiece);
        document.getElementById('kmTouchDown')?.addEventListener('click', () => {
            if (activePiece) activePiece.vy = 260;
        });
        document.getElementById('kmTouchTalisman')?.addEventListener('click', () => activateTalisman('horasan'));
    }

    function rotateMatrix(mat) {
        const rows = mat.length;
        const cols = mat[0].length;
        const out = Array.from({ length: cols }, () => Array(rows).fill(0));
        for (let r = 0; r < rows; r++) {
            for (let c = 0; c < cols; c++) {
                out[c][rows - 1 - r] = mat[r][c];
            }
        }
        return out;
    }

    function spawnPiece() {
        const isGiant = nextGiant;
        nextGiant = false;
        const mat = isGiant ? GIANT_SHAPE.map((r) => r.slice()) : SHAPES[Math.floor(Math.random() * SHAPES.length)].map((r) => r.slice());
        const style = isGiant ? STONE_STYLES[0] : STONE_STYLES[Math.floor(Math.random() * STONE_STYLES.length)];
        const pw = mat[0].length * CELL;
        const ph = mat.length * CELL;
        const spawnY = Math.min(20, getHighestTowerY() - 220);

        activePiece = {
            mat,
            style,
            x: W / 2 - pw / 2,
            y: spawnY,
            w: pw,
            h: ph,
            vy: 82 + Math.min(60, placedCount * 2.5),
            horasan: nextHorasan,
            isGiant
        };
        nextHorasan = false;
    }

    function getHighestTowerY() {
        let minY = PLATFORM_Y;
        for (const b of towerBlocks) {
            if (b.y < minY) minY = b.y;
        }
        return minY;
    }

    function getCellsWorld(piece) {
        const cells = [];
        for (let r = 0; r < piece.mat.length; r++) {
            for (let c = 0; c < piece.mat[0].length; c++) {
                if (!piece.mat[r][c]) continue;
                cells.push({
                    x: piece.x + c * CELL,
                    y: piece.y + r * CELL,
                    w: CELL,
                    h: CELL
                });
            }
        }
        return cells;
    }

    function nudgePiece(dx) {
        if (!running || !activePiece) return;
        const nextX = Math.max(12, Math.min(W - activePiece.w - 12, activePiece.x + dx));
        activePiece.x = nextX;
    }

    function rotateActivePiece() {
        if (!running || !activePiece || activePiece.isGiant) return;
        const rotated = rotateMatrix(activePiece.mat);
        const newW = rotated[0].length * CELL;
        const newH = rotated.length * CELL;
        const cx = activePiece.x + activePiece.w / 2;
        activePiece.mat = rotated;
        activePiece.w = newW;
        activePiece.h = newH;
        activePiece.x = Math.max(12, Math.min(W - newW - 12, cx - newW / 2));
    }

    function activateTalisman(kind) {
        if (!running || energy < 100) return;
        energy = 0;
        if (kind === 'horasan') {
            if (activePiece) activePiece.horasan = true;
            else nextHorasan = true;
        } else if (kind === 'giant') {
            nextGiant = true;
        } else if (kind === 'calm') {
            windCalmTimer = 8.0;
            windForce = 0;
            windTarget = 0;
        }
        updateTalismanUI();
    }

    function updateTalismanUI() {
        const pct = Math.min(100, Math.round(energy));
        const fill = document.getElementById('kmEnergyFill');
        const txt = document.getElementById('kmEnergyText');
        if (fill) fill.style.width = `${pct}%`;
        if (txt) txt.textContent = pct >= 100 ? 'HAZIR! (%100)' : `%${pct}`;

        const ready = running && energy >= 100;
        ['kmBtnHorasan', 'kmBtnGiant', 'kmBtnCalm'].forEach((id) => {
            const btn = document.getElementById(id);
            if (!btn) return;
            btn.disabled = !ready;
            btn.classList.toggle('is-ready', ready);
        });
    }

    function checkLanding(piece) {
        const cells = getCellsWorld(piece);
        let hitY = null;

        for (const c of cells) {
            const bottom = c.y + c.h;
            // Ana temel platformu kontrolü
            if (c.x + c.w > PLATFORM_X && c.x < PLATFORM_X + PLATFORM_W) {
                if (bottom >= PLATFORM_Y && c.y < PLATFORM_Y) {
                    const dy = bottom - PLATFORM_Y;
                    if (hitY === null || dy > hitY) hitY = dy;
                }
            }
            // Kuledeki mevcut taşlara çarpma kontrolü
            for (const tb of towerBlocks) {
                if (tb.falling) continue;
                for (const tc of getCellsWorld(tb)) {
                    if (c.x + c.w - 3 > tc.x && c.x + 3 < tc.x + tc.w) {
                        if (bottom >= tc.y && c.y < tc.y + 10) {
                            const dy = bottom - tc.y;
                            if (hitY === null || dy > hitY) hitY = dy;
                        }
                    }
                }
            }
        }

        if (hitY !== null) {
            piece.y -= hitY;
            return true;
        }
        return false;
    }

    function evaluateTowerStability() {
        // Kütle merkezi ve destek aralığı tork fiziği
        for (const b of towerBlocks) {
            if (b.falling || b.horasan) continue;
            const cells = getCellsWorld(b);
            let sumX = 0;
            let minSupX = Infinity;
            let maxSupX = -Infinity;

            for (const c of cells) {
                sumX += c.x + c.w / 2;
                const bottom = c.y + c.h;

                // Platform desteği
                if (Math.abs(bottom - PLATFORM_Y) <= 4) {
                    const ovL = Math.max(c.x, PLATFORM_X);
                    const ovR = Math.min(c.x + c.w, PLATFORM_X + PLATFORM_W);
                    if (ovR > ovL) {
                        minSupX = Math.min(minSupX, ovL);
                        maxSupX = Math.max(maxSupX, ovR);
                    }
                }

                // Alt taşların desteği
                for (const other of towerBlocks) {
                    if (other === b || other.falling) continue;
                    for (const oc of getCellsWorld(other)) {
                        if (Math.abs(bottom - oc.y) <= 4) {
                            const ovL = Math.max(c.x, oc.x);
                            const ovR = Math.min(c.x + c.w, oc.x + oc.w);
                            if (ovR > ovL) {
                                minSupX = Math.min(minSupX, ovL);
                                maxSupX = Math.max(maxSupX, ovR);
                            }
                        }
                    }
                }
            }

            const comX = sumX / Math.max(1, cells.length);
            const windBias = windForce * 0.14;
            const effectiveCom = comX + windBias;

            if (minSupX === Infinity || effectiveCom < minSupX - 4 || effectiveCom > maxSupX + 4) {
                b.falling = true;
                b.vx = effectiveCom < minSupX ? -55 : 55;
                b.vy = 20;
                b.angle = 0;
                b.omega = effectiveCom < minSupX ? -2.2 : 2.2;
                fallingDebris.push(b);
            }
        }

        towerBlocks = towerBlocks.filter((b) => !b.falling);
    }

    function updatePhysics(dt) {
        if (!running) return;
        elapsedSec += dt;

        // Rüzgâr fiziği
        if (windCalmTimer > 0) {
            windCalmTimer = Math.max(0, windCalmTimer - dt);
            windForce = 0;
        } else {
            windChangeTimer -= dt;
            if (windChangeTimer <= 0) {
                windChangeTimer = 4 + Math.random() * 4;
                const intensity = mode === 'survival' ? Math.min(48, 16 + placedCount * 1.4) : 24;
                windTarget = (Math.random() * 2 - 1) * intensity;
            }
            windForce += (windTarget - windForce) * Math.min(1, dt * 1.5);
        }

        // Aktif parça hareketi
        if (activePiece) {
            moveCooldown = Math.max(0, moveCooldown - dt);
            if (moveCooldown <= 0) {
                if (keys.left) { nudgePiece(-CELL * 0.35); moveCooldown = 0.055; }
                else if (keys.right) { nudgePiece(CELL * 0.35); moveCooldown = 0.055; }
            }

            // Yan rüzgâr itkisi
            activePiece.x += windForce * dt * 0.45;
            activePiece.x = Math.max(10, Math.min(W - activePiece.w - 10, activePiece.x));

            const fallSpeed = keys.down ? Math.max(280, activePiece.vy * 2.6) : activePiece.vy;
            activePiece.y += fallSpeed * dt;

            if (checkLanding(activePiece)) {
                towerBlocks.push({ ...activePiece, falling: false, angle: 0 });
                placedCount += 1;
                energy = Math.min(100, energy + 28);
                updateTalismanUI();
                activePiece = null;
                evaluateTowerStability();
                spawnPiece();
            } else if (activePiece.y > PLATFORM_Y + 90) {
                // Platformu ıskaladı
                handleStoneDropped();
                activePiece = null;
                if (running) spawnPiece();
            }
        }

        // Devrilen taşlar
        for (const d of fallingDebris) {
            d.vy += 460 * dt;
            d.x += d.vx * dt;
            d.y += d.vy * dt;
            d.angle += d.omega * dt;
            if (!d.counted && d.y > PLATFORM_Y + 90) {
                d.counted = true;
                handleStoneDropped();
            }
        }
        fallingDebris = fallingDebris.filter((d) => d.y < PLATFORM_Y + 260);

        // Yükseklik & Kamera takibi
        const topY = getHighestTowerY();
        currentHeightM = Math.max(0, (PLATFORM_Y - topY) / PX_PER_METER);
        if (currentHeightM > maxHeightM) maxHeightM = currentHeightM;

        const targetCamY = Math.min(0, topY - H * 0.42);
        cameraY += (targetCamY - cameraY) * Math.min(1, dt * 4);

        // Kubbe Yüksekliği (Race) kazanma kontrolü: Alem seviyesinde 3 sn denge!
        if (mode === 'race') {
            if (currentHeightM >= TARGET_HEIGHT_M) {
                holdTimer += dt;
                if (holdTimer >= HOLD_REQUIRED_SEC) {
                    finishMatch(true);
                }
            } else {
                holdTimer = 0;
            }
        }

        // Rüzgâr parçacıkları
        if (Math.abs(windForce) > 6 && Math.random() < 0.35) {
            windParticles.push({
                x: windForce > 0 ? -20 : W + 20,
                y: cameraY + Math.random() * H,
                len: 20 + Math.random() * 30,
                spd: windForce * 6
            });
        }
        for (const wp of windParticles) wp.x += wp.spd * dt;
        windParticles = windParticles.filter((wp) => wp.x > -80 && wp.x < W + 80);

        updateHud();
    }

    function handleStoneDropped() {
        fallenCount += 1;
        if (mode === 'survival') {
            lives -= 1;
            if (lives <= 0) {
                finishMatch(false);
            }
        }
    }

    function computeScore(wonRace) {
        const heightPts = Math.round(maxHeightM * 140);
        const stonePts = placedCount * 35;
        const speedBonus = wonRace ? Math.max(0, Math.round((180 - elapsedSec) * 12)) : 0;
        const flawlessBonus = fallenCount === 0 ? 350 : 0;
        return Math.max(50, heightPts + stonePts + speedBonus + flawlessBonus);
    }

    function finishMatch(wonRace) {
        running = false;
        gameOver = true;
        updateTalismanUI();

        const finalScore = computeScore(wonRace);
        const diffLabel = mode === 'race' ? 'Kubbe Yüksekliği' : '3 Can Denge Sınavı';
        const summary = wonRace
            ? `Alem seviyesine (${TARGET_HEIGHT_M.toFixed(1)} m) ${Math.floor(elapsedSec)} saniyede ulaşıp 3 saniye dengede tuttunuz!`
            : `Maksimum kule yüksekliğiniz: ${maxHeightM.toFixed(1)} m (${placedCount} taş yerleştirildi).`;

        if (window.DivanGameSDK) {
            window.DivanGameSDK.openVictoryModal({
                difficulty: mode,
                difficultyLabel: diffLabel,
                previewScore: finalScore,
                durationSeconds: Math.max(3, Math.floor(elapsedSec)),
                mistakes: fallenCount,
                icon: wonRace ? '🕌' : '🧱',
                title: wonRace ? 'Kubbe Tamamlandı!' : 'İnşa Sona Erdi',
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
            if (mLbl) mLbl.textContent = holdTimer > 0 ? 'Denge Sayacı' : 'Hedef (Alem)';
            if (mVal) mVal.textContent = holdTimer > 0 ? `${(HOLD_REQUIRED_SEC - holdTimer).toFixed(1)} sn` : `${TARGET_HEIGHT_M.toFixed(1)} m`;
        } else {
            if (mLbl) mLbl.textContent = 'Kalan Can';
            if (mVal) mVal.textContent = '❤️'.repeat(Math.max(0, lives)) || '💔';
        }

        if (wEl) {
            if (windCalmTimer > 0) wEl.textContent = `✨ ${Math.ceil(windCalmTimer)}s`;
            else if (Math.abs(windForce) < 6) wEl.textContent = 'Sakin';
            else wEl.textContent = `${windForce > 0 ? '→' : '←'} ${Math.round(Math.abs(windForce))}`;
        }

        if (tEl) {
            const m = String(Math.floor(elapsedSec / 60)).padStart(2, '0');
            const s = String(Math.floor(elapsedSec % 60)).padStart(2, '0');
            tEl.textContent = `${m}:${s}`;
        }
    }

    function drawStoneCell(ctx, x, y, style, horasan) {
        ctx.fillStyle = style.base;
        ctx.fillRect(x + 1, y + 1, CELL - 2, CELL - 2);

        // Üst ışık kenarı
        ctx.fillStyle = style.light;
        ctx.fillRect(x + 1, y + 1, CELL - 2, 3);
        ctx.fillRect(x + 1, y + 1, 3, CELL - 2);

        // Alt gölge
        ctx.fillStyle = style.dark;
        ctx.fillRect(x + 1, y + CELL - 4, CELL - 2, 3);
        ctx.fillRect(x + CELL - 4, y + 1, 3, CELL - 2);

        // Osmanlı geometrik motifi (İznik / Mermer / Kubbe detayı)
        ctx.strokeStyle = style.accent;
        ctx.lineWidth = 1;
        ctx.strokeRect(x + 5, y + 5, CELL - 10, CELL - 10);

        if (horasan) {
            ctx.strokeStyle = '#fbbf24';
            ctx.lineWidth = 2;
            ctx.strokeRect(x + 2, y + 2, CELL - 4, CELL - 4);
        }
    }

    function render() {
        const canvas = document.getElementById('kmCanvas');
        if (!canvas) return;
        const ctx = canvas.getContext('2d');
        if (!ctx) return;

        ctx.clearRect(0, 0, W, H);

        // Gökyüzü yıldızları & hilal
        ctx.fillStyle = 'rgba(253, 230, 138, 0.35)';
        for (let i = 0; i < 18; i++) {
            const sx = (i * 73) % W;
            const sy = (i * 47) % (H * 0.65);
            ctx.fillRect(sx, sy, 2, 2);
        }

        ctx.save();
        ctx.translate(0, -cameraY);

        // Rüzgâr çizgileri
        ctx.strokeStyle = 'rgba(186, 230, 253, 0.32)';
        ctx.lineWidth = 1.5;
        for (const wp of windParticles) {
            ctx.beginPath();
            ctx.moveTo(wp.x, wp.y);
            ctx.lineTo(wp.x + wp.len, wp.y);
            ctx.stroke();
        }

        // Kubbe Yüksekliği Alem Hedef Çizgisi
        if (mode === 'race') {
            const targetY = PLATFORM_Y - TARGET_HEIGHT_M * PX_PER_METER;
            ctx.save();
            ctx.setLineDash([8, 6]);
            ctx.strokeStyle = holdTimer > 0 ? '#34d399' : '#fbbf24';
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.moveTo(0, targetY);
            ctx.lineTo(W, targetY);
            ctx.stroke();
            ctx.fillStyle = holdTimer > 0 ? '#34d399' : '#fbbf24';
            ctx.font = 'bold 12px serif';
            ctx.fillText(`☽ ALEM SEVİYESİ (${TARGET_HEIGHT_M.toFixed(1)} m)`, 12, targetY - 6);
            ctx.restore();
        }

        // Osmanlı Kemerli Taş Temel Platformu
        const grad = ctx.createLinearGradient(PLATFORM_X, PLATFORM_Y, PLATFORM_X, PLATFORM_Y + 40);
        grad.addColorStop(0, '#d4af37');
        grad.addColorStop(0.2, '#785a28');
        grad.addColorStop(1, '#3b2c14');
        ctx.fillStyle = grad;
        ctx.fillRect(PLATFORM_X, PLATFORM_Y, PLATFORM_W, 28);
        ctx.strokeStyle = '#fde68a';
        ctx.lineWidth = 2;
        ctx.strokeRect(PLATFORM_X, PLATFORM_Y, PLATFORM_W, 28);

        // Kuledeki yerleşik taşlar
        for (const b of towerBlocks) {
            for (const c of getCellsWorld(b)) {
                drawStoneCell(ctx, c.x, c.y, b.style, b.horasan);
            }
        }

        // Devrilen taşlar (dönerek düşer)
        for (const d of fallingDebris) {
            ctx.save();
            ctx.translate(d.x + d.w / 2, d.y + d.h / 2);
            ctx.rotate(d.angle);
            for (let r = 0; r < d.mat.length; r++) {
                for (let c = 0; c < d.mat[0].length; c++) {
                    if (!d.mat[r][c]) continue;
                    drawStoneCell(ctx, -d.w / 2 + c * CELL, -d.h / 2 + r * CELL, d.style, false);
                }
            }
            ctx.restore();
        }

        // Aktif düşen taş + dikey kılavuz gölgesi
        if (activePiece) {
            ctx.fillStyle = 'rgba(212, 175, 55, 0.06)';
            ctx.fillRect(activePiece.x, activePiece.y, activePiece.w, PLATFORM_Y - activePiece.y);
            for (const c of getCellsWorld(activePiece)) {
                drawStoneCell(ctx, c.x, c.y, activePiece.style, activePiece.horasan);
            }
        }

        ctx.restore();
    }

    function loop(ts) {
        if (!lastTs) lastTs = ts;
        const dt = Math.min(0.05, (ts - lastTs) / 1000);
        lastTs = ts;

        updatePhysics(dt);
        render();

        if (running || fallingDebris.length > 0) {
            rafId = requestAnimationFrame(loop);
        }
    }

    function startNewGame() {
        if (rafId) cancelAnimationFrame(rafId);
        running = true;
        gameOver = false;
        elapsedSec = 0;
        lives = 3;
        fallenCount = 0;
        placedCount = 0;
        maxHeightM = 0;
        currentHeightM = 0;
        holdTimer = 0;
        cameraY = 0;
        energy = 40;
        nextHorasan = false;
        nextGiant = false;
        windCalmTimer = 0;
        windForce = 0;
        windTarget = 0;
        towerBlocks = [];
        fallingDebris = [];
        windParticles = [];
        lastTs = 0;

        document.getElementById('kmOverlay')?.classList.add('is-hidden');
        spawnPiece();
        updateHud();
        updateTalismanUI();
        rafId = requestAnimationFrame(loop);
    }

    // Zorluk/Mod Sekmeleriyle Senkronizasyon (Play.cshtml #gameDifficultySelector)
    document.querySelectorAll('#gameDifficultySelector .sudoku-diff-btn').forEach((btn) => {
        btn.addEventListener('click', () => {
            const key = btn.dataset.difficultyKey;
            if (key === 'race' || key === 'survival') {
                mode = key;
                document.querySelectorAll('#gameDifficultySelector .sudoku-diff-btn').forEach((b) => b.classList.toggle('active', b === btn));
                const desc = document.getElementById('kmOverlayDesc');
                if (desc) {
                    desc.textContent = mode === 'race'
                        ? `Kubbe Yüksekliği: Kesme taşları dengede tutarak Alem seviyesine (${TARGET_HEIGHT_M.toFixed(1)} m) en kısa sürede ulaş ve 3 saniye tut!`
                        : '3 Can Denge Sınavı: Her düşen taş 1 can götürür. Artan rüzgârda en yüksek metreye ulaş!';
                }
                if (running || gameOver) startNewGame();
                else updateHud();
            }
        });
    });

    // Klavye Kontrolleri
    document.addEventListener('keydown', (e) => {
        if (!running) return;
        if (e.key === 'ArrowLeft' || e.key === 'a' || e.key === 'A') { keys.left = true; e.preventDefault(); }
        else if (e.key === 'ArrowRight' || e.key === 'd' || e.key === 'D') { keys.right = true; e.preventDefault(); }
        else if (e.key === 'ArrowDown' || e.key === 's' || e.key === 'S') { keys.down = true; e.preventDefault(); }
        else if (e.key === 'ArrowUp' || e.key === 'w' || e.key === 'W') { rotateActivePiece(); e.preventDefault(); }
        else if (e.key === ' ') { activateTalisman('horasan'); e.preventDefault(); }
    });

    document.addEventListener('keyup', (e) => {
        if (e.key === 'ArrowLeft' || e.key === 'a' || e.key === 'A') keys.left = false;
        else if (e.key === 'ArrowRight' || e.key === 'd' || e.key === 'D') keys.right = false;
        else if (e.key === 'ArrowDown' || e.key === 's' || e.key === 'S') keys.down = false;
    });

    buildUI();
    render();
})();
