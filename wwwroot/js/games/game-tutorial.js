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
        'tabu': {
            "tr": {
                "title": "Tabu — Nasıl Oynanır?",
                "skip": "Atla & Oyna",
                "back": "← Geri",
                "next": "Devam Et →",
                "start": "✦ Oyuna Başla",
                "stepLabel": "Adım",
                "steps": [
                    {
                        "icon": "👥",
                        "heading": "1. İki Takım, Tek Cihaz",
                        "text": "En az dört kişi iki takıma ayrılır ve telefonu sırayla kullanır.",
                        "bullets": [
                            "Sırası gelen takımdan bir kişi anlatır, takım arkadaşları tahmin eder.",
                            "Süreyi ve pas hakkını oyuna başlamadan seçin.",
                            "Herkes kendi cihazından oynasın isterseniz “Çoklu Cihaz” ile oda kurun."
                        ]
                    },
                    {
                        "icon": "🚫",
                        "heading": "2. Yasaklı Kelimeler",
                        "text": "Kartın başındaki kelimeyi, altındaki kelimeleri söylemeden anlatın.",
                        "bullets": [
                            "Doğru tahmin takıma 1 puan kazandırır.",
                            "Yasaklı kelime söylenirse “Tabu”ya basılır ve 1 puan düşer.",
                            "Zor kartı “Pas” ile geçebilirsiniz; hakkınız sınırlıdır."
                        ]
                    }
                ]
            },
            "en": {
                "title": "Taboo — How to Play",
                "skip": "Skip & Play",
                "back": "← Back",
                "next": "Continue →",
                "start": "✦ Start Playing",
                "stepLabel": "Step",
                "steps": [
                    {
                        "icon": "👥",
                        "heading": "1. Two Teams, One Device",
                        "text": "At least four people split into two teams and take turns with the phone.",
                        "bullets": [
                            "One player from the active team describes, the teammates guess.",
                            "Choose the turn time and the number of passes before you start.",
                            "To let everyone play on their own device, open a room with “Several Devices”."
                        ]
                    },
                    {
                        "icon": "🚫",
                        "heading": "2. Forbidden Words",
                        "text": "Describe the word at the top without saying any of the words below it.",
                        "bullets": [
                            "A correct guess earns the team 1 point.",
                            "If a forbidden word is said, press “Taboo” and the team loses 1 point.",
                            "Skip a hard card with “Pass”; your passes are limited."
                        ]
                    }
                ]
            }
        },
        'vampir-koylu': {
            "tr": {
                "title": "Vampir Köylü — Nasıl Oynanır?",
                "skip": "Atla & Oyna",
                "back": "← Geri",
                "next": "Devam Et →",
                "start": "✦ Oyuna Başla",
                "stepLabel": "Adım",
                "steps": [
                    {
                        "icon": "🌙",
                        "heading": "1. Gece ve Gündüz",
                        "text": "Köyde gizlenen vampirleri bulun ya da vampirseniz yakalanmadan köyü ele geçirin.",
                        "bullets": [
                            "Oyun 4–12 kişiliktir. Tek başına botlarla başlayabilir ya da oda kurup kodu paylaşabilirsin; eksik yerlere bot eklenir.",
                            "Gece, özel rolü olanlar gizlice hedef seçer.",
                            "Gündüz herkes tartışır ve şüphelendiği kişiye oy verir."
                        ]
                    },
                    {
                        "icon": "🎭",
                        "heading": "2. Roller",
                        "text": "Rolünüzü yalnızca siz görürsünüz.",
                        "bullets": [
                            "🧛 Vampir her gece bir kişiyi hedef alır. 7 ve daha çok oyuncuda iki vampir olur.",
                            "🩺 Doktor bir kişiyi korur, ama üst üste iki gece aynı kişiyi koruyamaz.",
                            "🔭 Gözcü bir kişinin vampir olup olmadığını öğrenir.",
                            "🃏 Deli kendini Gözcü sanır ve yanıltıcı bilgi alır. 🌾 Köylünün gücü oyudur."
                        ]
                    }
                ]
            },
            "en": {
                "title": "Vampire Village — How to Play",
                "skip": "Skip & Play",
                "back": "← Back",
                "next": "Continue →",
                "start": "✦ Start Playing",
                "stepLabel": "Step",
                "steps": [
                    {
                        "icon": "🌙",
                        "heading": "1. Night and Day",
                        "text": "Find the vampires hiding in the village, or take it over unnoticed if you are one.",
                        "bullets": [
                            "The game takes 4–12 players. Start alone with bots, or open a room and share the code; bots can fill the empty seats.",
                            "At night, players with a special role secretly pick a target.",
                            "By day everyone talks and votes for the person they suspect."
                        ]
                    },
                    {
                        "icon": "🎭",
                        "heading": "2. Roles",
                        "text": "Only you can see your role.",
                        "bullets": [
                            "🧛 The Vampire targets one person each night. With 7 or more players there are two.",
                            "🩺 The Doctor protects one person, but never the same one two nights in a row.",
                            "🔭 The Seer learns whether one person is a vampire.",
                            "🃏 The Fool believes they are the Seer and gets misleading answers. 🌾 The Villager’s power is the vote."
                        ]
                    }
                ]
            }
        },
        'minare-mystica': {
            "tr": {
                "title": "Minare-Mystica — Nasıl Oynanır?",
                "skip": "Atla & Oyna",
                "back": "← Geri",
                "next": "Devam Et →",
                "start": "✦ Oyuna Başla",
                "stepLabel": "Adım",
                "steps": [
                    {
                        "icon": "🗼",
                        "heading": "1. Kuleni Dengede Tut",
                        "text": "Düşen blokları üst üste yerleştir, kuleyi devirmeden yüksel.",
                        "bullets": [
                            "Parmağını sağa sola sürükleyerek bloğu kaydır, ekrana bir kez dokunarak döndür.",
                            "Klavyede ok tuşları ya da WASD kullanılır.",
                            "Suya düşen blok moda göre can ya da yükseklik kaybettirir."
                        ]
                    },
                    {
                        "icon": "✨",
                        "heading": "2. Büyüler",
                        "text": "Oynadıkça büyü kazanırsın.",
                        "bullets": [
                            "E: kuleni sağlamlaştıran aydınlık büyü.",
                            "R: rakibini zorlayan karanlık büyü.",
                            "C: bloğu sonra kullanmak için cebe koy. Telefonda bunların düğmeleri ekrandadır."
                        ]
                    },
                    {
                        "icon": "🏁",
                        "heading": "3. Modlar ve Rakipler",
                        "text": "Yarış, Hayatta Kalma, Bulmaca, Sonsuz Kule ve Kristal Terazisi.",
                        "bullets": [
                            "Yarışta bitiş çizgisini geçen kuleyi 3 saniye ayakta tut.",
                            "Tek başına, yapay zekâya karşı ya da arkadaşlarınla çevrimiçi oynayabilirsin."
                        ]
                    }
                ]
            },
            "en": {
                "title": "Minare-Mystica — How to Play",
                "skip": "Skip & Play",
                "back": "← Back",
                "next": "Continue →",
                "start": "✦ Start Playing",
                "stepLabel": "Step",
                "steps": [
                    {
                        "icon": "🗼",
                        "heading": "1. Keep Your Tower Balanced",
                        "text": "Stack the falling blocks and climb without toppling the tower.",
                        "bullets": [
                            "Drag left or right to move the block and tap once to rotate it.",
                            "On a keyboard, use the arrow keys or WASD.",
                            "A block that falls into the water costs a life or some height, depending on the mode."
                        ]
                    },
                    {
                        "icon": "✨",
                        "heading": "2. Spells",
                        "text": "You earn spells as you play.",
                        "bullets": [
                            "E: a light spell that strengthens your tower.",
                            "R: a dark spell that troubles your rival.",
                            "C: put a block in your pocket for later. On a phone these are buttons on the screen."
                        ]
                    },
                    {
                        "icon": "🏁",
                        "heading": "3. Modes and Rivals",
                        "text": "Race, Survival, Puzzle, Endless Tower and Crystal Balance.",
                        "bullets": [
                            "In a race, keep the tower standing above the finish line for 3 seconds.",
                            "Play alone, against the computer or online with friends."
                        ]
                    }
                ]
            }
        },
        'runeward': {
            "tr": {
                "title": "Runeward — Nasıl Oynanır?",
                "skip": "Atla & Oyna",
                "back": "← Geri",
                "next": "Devam Et →",
                "start": "✦ Oyuna Başla",
                "stepLabel": "Adım",
                "steps": [
                    {
                        "icon": "🃏",
                        "heading": "1. Desteni Oyna",
                        "text": "Her tur 4 kart çekersin ve 3 enerjin olur. Enerjin yettikçe kart oyna.",
                        "bullets": [
                            "Saldır, Savun, özel saldırı ya da Yer Değiştir o kahramanın sırasını bitirir.",
                            "Düşmanın ne yapacağı başının üstünde yazar.",
                            "Zehir + Ateş ya da Buz + Ateş gibi kartlar aynı hedefte birleşir."
                        ]
                    },
                    {
                        "icon": "🗺️",
                        "heading": "2. Derine İn",
                        "text": "Haritada yolunu seç, derinliğin efendisini yen.",
                        "bullets": [
                            "Efendiden sonra ganimetle dönebilir ya da daha derine inebilirsin.",
                            "Ölürsen külün ve ruhun %35’ini kaybedersin; kartların kalır.",
                            "Puanın, geçtiğin derinlik ve kazandığın savaşlardan oluşur."
                        ]
                    },
                    {
                        "icon": "🔥",
                        "heading": "3. Mabette Güçlen",
                        "text": "Kül ve ruhla kahramanlarını, kartlarını ve yapılarını geliştir.",
                        "bullets": [
                            "Klavyede kartlar 1–8, hamleler Q W E R.",
                            "Telefonda açıklamasını okumak için karta basılı tut, oynamadan bırakmak için parmağını dışarı kaydır.",
                            "İlerlemen bu tarayıcıda saklanır."
                        ]
                    }
                ]
            },
            "en": {
                "title": "Runeward — How to Play",
                "skip": "Skip & Play",
                "back": "← Back",
                "next": "Continue →",
                "start": "✦ Start Playing",
                "stepLabel": "Step",
                "steps": [
                    {
                        "icon": "🃏",
                        "heading": "1. Play Your Deck",
                        "text": "Each round you draw 4 cards and have 3 energy. Play cards while your energy lasts.",
                        "bullets": [
                            "Attack, Guard, the special attack or Swap ends that hero’s turn.",
                            "What each enemy is about to do is written above its head.",
                            "Cards such as Poison + Fire or Frost + Fire combine on the same target."
                        ]
                    },
                    {
                        "icon": "🗺️",
                        "heading": "2. Descend",
                        "text": "Pick your path on the map and defeat the master of each depth.",
                        "bullets": [
                            "After the master you may return with the loot or go deeper.",
                            "If you die you lose 35% of your ash and souls; your cards stay.",
                            "Your score comes from the depth you cleared and the battles you won."
                        ]
                    },
                    {
                        "icon": "🔥",
                        "heading": "3. Grow in the Sanctum",
                        "text": "Spend ash and souls on your heroes, cards and buildings.",
                        "bullets": [
                            "On a keyboard, cards are 1–8 and actions are Q W E R.",
                            "On a phone, hold a card to read what it does and slide your finger off to let go without playing it.",
                            "Your progress is kept in this browser."
                        ]
                    }
                ]
            }
        },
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
                        heading: '3. Zorluk Çarpanı ve Sıralama Puanı',
                        text: 'Kolay, Orta, Zor ve İmkansız seviyeleri farklı zorluk çarpanlarına sahiptir.',
                        bullets: [
                            'Daha hızlı çözüm ve daha az hata size daha yüksek oyun skoru kazandırır.',
                            'İlk 10’a girerek genel sıralama için puan toplayın.',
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
                        heading: '3. Difficulty Multipliers & Ranking',
                        text: 'Easy, Medium, Hard, and Impossible each carry higher difficulty multipliers.',
                        bullets: [
                            'Faster solve times and fewer mistakes award a higher final score.',
                            'Reach the top 10 to earn points for the overall ranking.',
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
                        heading: '1. Amaç: 3 Turluk Taktik Savaş (iki tur alan kazanır)',
                        text: '24 kartlık Osmanlı-Türk ordusu destesinden maç başında 10 kart çekersiniz. Başlangıçta en fazla 2 kartı desteyle değiştirebilirsiniz.',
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
                            '🔥 Topçu beklemesi: Topçu birlikleri sahaya indiğinde salvo atar ve bekleme süresi sıfırlanınca tekrar ateşlenebilir.',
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

        // Oyunhane kartındaki "Nasıl Oynanır?" bağlantısı rehberi açık getirir
        if (new URLSearchParams(window.location.search).get('rehber') === '1') openGuide(host.dataset.gameSlug, null);

        window.DivanGameTutorial = {
            showBeforeStart: (slug, onReady) => openGuide(slug, onReady),
            openManual: (slug) => openGuide(slug, null)
        };
    });
})();
