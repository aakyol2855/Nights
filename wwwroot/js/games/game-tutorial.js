/**
 * DİVAN OYUNHANE - Etkileşimli "Nasıl Oynanır?" (How to Play) Başlangıç Rehberi
 * Oyun başlamadan önce açılır; "Atla & Oyna" ile hemen geçilebilir veya "Devam Et" ile adım adım okunabilir.
 */

(() => {
    const isEnglish = () => {
        const lang = (document.documentElement.lang || 'tr').toLowerCase();
        return lang.startsWith('en');
    };

    const GUIDES = {
        sudoku: {
            tr: {
                title: 'Divan Sudoku — Nasıl Oynanır?',
                skip: 'Atla & Oyna',
                back: '← Geri',
                next: 'Devam Et →',
                start: '✦ Oyuna Başla',
                stepLabel: 'Adım',
                steps: [
                    {
                        icon: '۞',
                        heading: '1. Temel Kural: 9×9 Denge',
                        text: 'Amaç, 9×9 ızgaradaki tüm boş hücreleri 1’den 9’a kadar rakamlarla doldurmaktır. Her bulmacanın matematiksel olarak yalnızca tek bir doğru çözümü vardır.',
                        bullets: [
                            'Her yatay satırda 1–9 rakamları yalnızca bir kez yer alabilir.',
                            'Her dikey sütunda 1–9 rakamları yalnızca bir kez yer alabilir.',
                            'Kalın altın çizgilerle ayrılmış her 3×3 blokta 1–9 rakamları tekrar edemez.'
                        ]
                    },
                    {
                        icon: '✎',
                        heading: '2. Kalem (Not) Modu & Kısayollar',
                        text: 'Zor seviyelerde aday rakamları unutmamak için Kalem (Not) modunu kullanın.',
                        bullets: [
                            '✎ Kalem (N veya P tuşu): Boş hücrelere küçük aday rakamlar not alın. Doğru rakam yerleştirdiğinizde çakışan notlar otomatik temizlenir.',
                            '↶ Geri Al (Z tuşu) ve ⌫ Sil (Backspace/Delete) ile hamlelerinizi kolayca yönetin.',
                            'Klavye ok tuşları / WASD veya alttaki dokunmatik rakam tuş takımını kullanabilirsiniz.'
                        ]
                    },
                    {
                        icon: '♛',
                        heading: '3. Zorluk Çarpanı & Top-Tier Puanı',
                        text: 'Kolay, Orta, Zor ve İmkansız seviyeleri farklı zorluk çarpanlarına sahiptir.',
                        bullets: [
                            'Daha hızlı çözüm ve daha az hata size daha yüksek oyun skoru kazandırır.',
                            'Top 10 listesine girerek Genel Top Tier List (Şampiyonlar Divanı) için kümülatif puan toplayın.',
                            'Misafir skorları yalnızca mevcut oturumda geçerlidir; kalıcı rekor için giriş yapabilirsiniz.'
                        ]
                    }
                ]
            },
            en: {
                title: 'Divan Sudoku — How to Play',
                skip: 'Skip & Play',
                back: '← Back',
                next: 'Continue →',
                start: '✦ Start Playing',
                stepLabel: 'Step',
                steps: [
                    {
                        icon: '۞',
                        heading: '1. Core Rule: 9×9 Harmony',
                        text: 'Fill every empty cell in the 9×9 grid with digits from 1 to 9. Every generated board is guaranteed to have a single unique solution.',
                        bullets: [
                            'Each horizontal row must contain digits 1–9 without repetition.',
                            'Each vertical column must contain digits 1–9 without repetition.',
                            'Each 3×3 gold-bordered block must contain digits 1–9 without repetition.'
                        ]
                    },
                    {
                        icon: '✎',
                        heading: '2. Pencil (Notes) Mode & Controls',
                        text: 'Use Pencil Mode on harder levels to track candidate digits effortlessly.',
                        bullets: [
                            '✎ Pencil (N or P key): Toggle candidate notes inside empty cells. Placing a valid digit auto-clears conflicting peer notes.',
                            '↶ Undo (Z key) and ⌫ Erase (Backspace/Delete) let you refine moves anytime.',
                            'Navigate with Arrow keys / WASD or tap cells and use the numpad below.'
                        ]
                    },
                    {
                        icon: '♛',
                        heading: '3. Difficulty Multipliers & Top-Tier',
                        text: 'Easy, Medium, Hard, and Impossible each carry higher difficulty multipliers.',
                        bullets: [
                            'Faster solve times and fewer mistakes award a higher final score.',
                            'Reach the Top 10 to earn cumulative Tier Points toward the Global Top Tier List.',
                            'Guest scores last for your current session only; sign in to save permanent records.'
                        ]
                    }
                ]
            }
        },
        mubareze: {
            tr: {
                title: 'Mübareze — Nasıl Oynanır?',
                skip: 'Atla & Oyna',
                back: '← Geri',
                next: 'Devam Et →',
                start: '⚔ Savaşa Geç',
                stepLabel: 'Adım',
                steps: [
                    {
                        icon: '⚔',
                        heading: '1. Amaç: 3 Turluk Taktik Savaş (Best-of-3)',
                        text: '24 kartlık Osmanlı-Türk ordusu destesinden maç başında 10 kart çekersiniz. Başlangıçta en fazla 2 kartı desteyle değiştirebilirsiniz (Mulligan).',
                        bullets: [
                            'Oyun boyunca ekstra kart çekilmez (Casus kartları hariç) — elinizdeki 10 kartı 3 tura akıllıca paylaştırın!',
                            'İstediğiniz zaman "Pas Geç" diyerek turu sonlandırabilirsiniz. İki taraf da pas geçtiğinde toplam gücü yüksek olan turu kazanır.',
                            'Rakibin 2 can kristalinden ikisini de söndüren (2 tur kazanan) mübarezeyi alır!'
                        ]
                    },
                    {
                        icon: '🏹',
                        heading: '2. Üç Savaş Hattı (Şeritler)',
                        text: 'Her birlik yalnızca kendi sınıfına ait savaş hattına yerleşir ve o hattın gücünü artırır:',
                        bullets: [
                            '⚔ Piyade Hattı (Yakın Dövüş): Azap Neferi, Sekban Bölüğü, Yeniçeri Ortası, Has Oda Muhafızı.',
                            '🏹 Okçu Hattı (Menzilli): Yaya Kemankeş, Tımarlı Sipahi, Solak Muhafızları, Delibaşı Süvarisi.',
                            '💣 Topçu & Kuşatma Hattı: Lağımcı Ocağı, Humbaracı Birliği, Balyemez Topu, Şahi Topu.'
                        ]
                    },
                    {
                        icon: '★',
                        heading: '3. Özel Birlik Yetenekleri',
                        text: 'Doğru zamanda oynanan özel kartlar savaşın kaderini tek hamlede çevirir:',
                        bullets: [
                            '★ Kahraman (Altın Çerçeveli, 10 Güç): Hava durumu ve özel etkilerden kesinlikle etkilenmez.',
                            '👁 Casus (Akıncı Beyi / Ulak): Rakip sahaya oynanır, rakibe puan verir ama size desteden 2 YENİ KART çektirir!',
                            '✚ Hekim (Ordu Cerrahı): Mezarlığınızdaki kahraman olmayan bir birliği seçip sahaya geri çağırır.',
                            '🎺 Mehter Takımı (Boru): Seçtiğiniz savaş hattındaki kahraman olmayan tüm birliklerin gücünü 2 KATINA çıkarır.'
                        ]
                    },
                    {
                        icon: '☁',
                        heading: '4. İklim (Hava Durumu) & Strateji',
                        text: 'İklim kartları her iki ordunun ilgili hattını birden etkiler:',
                        bullets: [
                            '❄ Balkan Ayazı (Piyade), 🌫 Boğaz Sisi (Okçu), 🌧 Sağanak Yağmur (Topçu): O hattaki kahraman olmayan tüm birliklerin gücünü 1’e düşürür.',
                            '☀ Güneşli Sancak: Sahadaki tüm hava durumu etkilerini anında temizler.',
                            'İpucu: Bir turda çok gerideyseniz kart harcamak yerine Pas Geçip güçlü kartlarınızı sonraki turlara saklayın!'
                        ]
                    },
                    {
                        icon: '🗺',
                        heading: '5. Coğrafya, Nizam, Topçu & 30 sn PvP',
                        text: 'İleri seviye taktik mekanikler her turda stratejinizi derinleştirir:',
                        bullets: [
                            '🗺 Meydan Coğrafyası: Sarp Geçit, Bataklık, Puslu Vadi ve Açık Bozkır farklı birlik sınıflarına güç ve kritik avantaj/dezavantaj verir.',
                            '✦ Nizam (Odaklan): Her turda 1 kez kullanılır; sonraki birliğinizin kritik vuruşunu garantiler ve o hattaki hava etkisini dağıtır.',
                            '🔥 Topçu Cooldown: Topçu birlikleri sahaya indiğinde salvo atar ve bekleme süresi (CD) sıfırlanınca tekrar ateşlenebilir.',
                            '⚔ PvP (30 sn): Kullanıcı adı veya davet koduyla arkadaşınıza meydan okuyun; her hamle için 30 saniye süreniz vardır.'
                        ]
                    }
                ]
            },
            en: {
                title: 'Mubareze — How to Play',
                skip: 'Skip & Play',
                back: '← Back',
                next: 'Continue →',
                start: '⚔ Enter Battle',
                stepLabel: 'Step',
                steps: [
                    {
                        icon: '⚔',
                        heading: '1. Objective: Best-of-3 Tactical Battle',
                        text: 'You draw 10 cards from a 24-card Ottoman-Turkish army deck. Before Round 1, you may redraw up to 2 cards (Mulligan).',
                        bullets: [
                            'No extra cards are drawn between rounds (except via Spy cards) — manage your 10-card hand wisely across 3 rounds!',
                            'You may click "Pass Round" at any time. Once both sides pass, the higher total combat power wins the round.',
                            'Win 2 rounds (extinguish both enemy life gems) to claim victory!'
                        ]
                    },
                    {
                        icon: '🏹',
                        heading: '2. Three Battle Rows',
                        text: 'Each unit deploys to its designated combat row and contributes to your army total:',
                        bullets: [
                            '⚔ Infantry Row (Melee): Azap Infantry, Sekban Company, Janissary Regiment, Imperial Chamber Guard.',
                            '🏹 Archers Row (Ranged): Foot Archer, Timarli Sipahi, Solak Guards, Delibashi Cavalry.',
                            '💣 Artillery & Siege Row: Sapper Corps, Bombardier Unit, Balyemez Cannon, Shahi Great Cannon.'
                        ]
                    },
                    {
                        icon: '★',
                        heading: '3. Special Abilities',
                        text: 'Timing your special units and Mehter bands can swing an entire round:',
                        bullets: [
                            '★ Hero (Gold Frame, Power 10): Completely immune to weather and special effects.',
                            '👁 Spy (Akinci Bey / Envoy): Deploys to the opponent’s row, granting them strength while drawing you 2 NEW CARDS!',
                            '✚ Medic (Army Surgeon): Revives a non-hero unit from your graveyard back onto the battlefield.',
                            '🎺 Mehter Military Band (Horn): Doubles the strength of all non-hero units on your chosen row.'
                        ]
                    },
                    {
                        icon: '☁',
                        heading: '4. Weather & Tactical Strategy',
                        text: 'Climate cards affect the matching row on BOTH sides of the battlefield:',
                        bullets: [
                            '❄ Balkan Frost (Melee), 🌫 Bosphorus Fog (Ranged), 🌧 Torrential Rain (Siege): Sets all non-hero units on that row to 1 strength.',
                            '☀ Sunlit Banner: Clears all active weather effects from the board.',
                            'Tip: If you fall far behind in Round 1, pass early to conserve your strongest cards for Rounds 2 and 3!'
                        ]
                    },
                    {
                        icon: '🗺',
                        heading: '5. Terrain, Nizam, Artillery & 30s PvP',
                        text: 'Master battlefield geography and special tactical timings:',
                        bullets: [
                            '🗺 Battlefield Terrain: Mountain Pass, Swamp Marsh, Misty Valley, and Open Steppe buff/debuff specific unit classes.',
                            '✦ Nizam (Focus): Usable once per round; guarantees a critical strike on your next unit and clears row weather.',
                            '🔥 Artillery Cooldown: Siege units fire an opening salvo and can be clicked to fire again once cooldown reaches 0.',
                            '⚔ Turn-Based PvP (30s): Challenge friends by username or invite code with an authoritative 30-second turn timer.'
                        ]
                    }
                ]
            }
        }
    };

    document.addEventListener('DOMContentLoaded', () => {
        const backdrop = document.getElementById('divanTutorialModal');
        const manualBtn = document.getElementById('openHowToPlayBtn');
        const host = document.getElementById('divanGameHost');
        if (!backdrop || !host) return;

        const titleEl = document.getElementById('tutorialModalTitle');
        const stepBadgeEl = document.getElementById('tutorialStepBadge');
        const iconEl = document.getElementById('tutorialStepIcon');
        const headingEl = document.getElementById('tutorialStepHeading');
        const textEl = document.getElementById('tutorialStepText');
        const bulletsEl = document.getElementById('tutorialStepBullets');
        const dotsEl = document.getElementById('tutorialDots');
        const skipBtn = document.getElementById('tutorialSkipBtn');
        const backBtn = document.getElementById('tutorialBackBtn');
        const nextBtn = document.getElementById('tutorialNextBtn');

        let activeGuide = null;
        let stepIndex = 0;
        let pendingCallback = null;

        const closeAndContinue = () => {
            backdrop.classList.remove('show');
            const cb = pendingCallback;
            pendingCallback = null;
            if (typeof cb === 'function') cb();
        };

        const renderStep = () => {
            if (!activeGuide) return;
            const steps = activeGuide.steps;
            const s = steps[stepIndex];

            if (titleEl) titleEl.textContent = activeGuide.title;
            if (stepBadgeEl) stepBadgeEl.textContent = `${activeGuide.stepLabel} ${stepIndex + 1} / ${steps.length}`;
            if (iconEl) iconEl.textContent = s.icon;
            if (headingEl) headingEl.textContent = s.heading;
            if (textEl) textEl.textContent = s.text;

            if (bulletsEl) {
                bulletsEl.textContent = '';
                (s.bullets || []).forEach((b) => {
                    const li = document.createElement('li');
                    li.textContent = b;
                    bulletsEl.appendChild(li);
                });
            }

            if (dotsEl) {
                dotsEl.textContent = '';
                steps.forEach((_, idx) => {
                    const dot = document.createElement('span');
                    dot.className = 'divan-tutorial-dot' + (idx === stepIndex ? ' active' : '');
                    dotsEl.appendChild(dot);
                });
            }

            if (skipBtn) skipBtn.textContent = `⏭ ${activeGuide.skip}`;
            if (backBtn) {
                backBtn.textContent = activeGuide.back;
                backBtn.style.display = stepIndex > 0 ? 'inline-flex' : 'none';
            }
            if (nextBtn) {
                nextBtn.textContent = stepIndex < steps.length - 1 ? activeGuide.next : activeGuide.start;
            }
        };

        const openGuide = (slug, onDone) => {
            const gameSet = GUIDES[slug];
            if (!gameSet) {
                if (typeof onDone === 'function') onDone();
                return;
            }

            activeGuide = isEnglish() ? gameSet.en : gameSet.tr;
            stepIndex = 0;
            pendingCallback = onDone || null;
            renderStep();
            backdrop.classList.add('show');
        };

        if (skipBtn) skipBtn.addEventListener('click', closeAndContinue);
        if (backBtn) {
            backBtn.addEventListener('click', () => {
                if (stepIndex > 0) {
                    stepIndex--;
                    renderStep();
                }
            });
        }
        if (nextBtn) {
            nextBtn.addEventListener('click', () => {
                if (!activeGuide) return;
                if (stepIndex < activeGuide.steps.length - 1) {
                    stepIndex++;
                    renderStep();
                } else {
                    closeAndContinue();
                }
            });
        }

        if (manualBtn) {
            manualBtn.addEventListener('click', () => {
                openGuide(host.dataset.gameSlug, null);
            });
        }

        document.addEventListener('keydown', (e) => {
            if (!backdrop.classList.contains('show')) return;
            if (e.key === 'Escape') {
                e.preventDefault();
                closeAndContinue();
            } else if (e.key === 'ArrowRight') {
                e.preventDefault();
                if (nextBtn) nextBtn.click();
            } else if (e.key === 'ArrowLeft') {
                e.preventDefault();
                if (backBtn && stepIndex > 0) backBtn.click();
            }
        });

        window.DivanGameTutorial = {
            showBeforeStart: (slug, onReady) => openGuide(slug, onReady),
            openManual: (slug) => openGuide(slug, null)
        };
    });
})();
