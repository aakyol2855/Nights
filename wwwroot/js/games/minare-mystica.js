/**
 * MINARE-MYSTICA — Divan sayfası ile oyun arasındaki köprü.
 * Oyun /games/minare-mystica/ altında kendi çerçevesinde çalışır; biten maçı buraya bildirir,
 * bu dosya da puanı hesaplayıp ortak skor uç noktasına gönderir.
 */
(() => {
    document.addEventListener('DOMContentLoaded', () => {
        const mount = document.getElementById('gameBoardMount');
        if (!mount) return;
        const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
        const T = isEn
            ? { full: 'Full screen', idle: 'Your score, statistics and achievements are saved to your account.', guest: 'Sign in to keep your statistics and achievements in your profile.', profile: 'My profile', login: 'Sign in', failed: 'Your score could not be saved.', points: 'points', rank: 'rank' }
            : { full: 'Tam ekran', idle: 'Puanın, istatistiklerin ve başarımların hesabına kaydedilir.', guest: 'Giriş yaparsan istatistiklerin ve başarımların profilinde saklanır.', profile: 'Profilim', login: 'Giriş yap', failed: 'Puanın kaydedilemedi.', points: 'puan', rank: 'sıra' };

        const frame = document.createElement('iframe');
        frame.className = 'mm-frame';
        frame.title = 'Minare-Mystica';
        frame.allow = 'fullscreen; autoplay; gamepad; clipboard-write';
        const room = new URLSearchParams(location.search).get('oda');
        frame.src = '/games/minare-mystica/index.html'
            + (room && /^[a-z0-9]{4}$/i.test(room) ? `?oda=${room}` : '');
        const phone = window.matchMedia('(max-width: 767px), (pointer: coarse) and (max-height: 500px)');
        frame.addEventListener('load', () => {
            if (!phone.matches) {
                // Klavye tuşları çerçeveye gitsin
                frame.contentWindow.focus();
                return;
            }
            // Telefonda oyuna dokununca çerçeve bütün ekranı kaplar; sayfa arkada kaymaz
            frame.contentWindow.addEventListener('click', enterFull);
        });

        const setFull = (on) => {
            frame.classList.toggle('mm-full', on);
            document.documentElement.classList.toggle('mm-lock', on);
            frame.contentDocument?.documentElement.classList.toggle('site-full', on);
        };
        const enterFull = () => {
            if (frame.classList.contains('mm-full')) return;
            setFull(true);
            // Telefonun geri tuşu siteden çıkmasın, oyunu kapatsın
            history.pushState({ minareFull: true }, '');
            // Tarayıcı çubuğunu da gizler; iPhone desteklemez, orada çerçeve yine ekranı kaplar
            frame.requestFullscreen?.().catch(() => {});
        };
        const exitFull = () => {
            if (!frame.classList.contains('mm-full')) return;
            setFull(false);
            if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
            frame.scrollIntoView({ block: 'start' });
        };
        window.addEventListener('popstate', exitFull);

        const bar = document.createElement('div');
        bar.className = 'mm-bar';
        const status = document.createElement('p');
        status.className = 'mm-status';
        status.setAttribute('role', 'status');
        const member = document.getElementById('divanGameHost').dataset.isAuthenticated === 'true';
        status.textContent = member ? T.idle : T.guest;
        const account = document.createElement('a');
        account.className = 'btn-ottoman-outline';
        account.textContent = member ? T.profile : T.login;
        account.href = member
            ? '/Hesabim#minare-mystica'
            : `/Identity/Account/Login?returnUrl=${encodeURIComponent(location.pathname + location.search)}`;
        const actions = document.createElement('div');
        actions.className = 'mm-actions';
        const full = document.createElement('button');
        full.type = 'button';
        full.className = 'btn-ottoman-outline';
        full.textContent = T.full;
        full.hidden = !document.fullscreenEnabled;
        full.addEventListener('click', () => {
            frame.requestFullscreen().then(() => frame.contentWindow.focus()).catch(() => {});
        });
        actions.append(account, full);
        bar.append(status, actions);
        mount.append(frame, bar);

        // Oyunun kendi "Nasıl oynanır" ekranı var
        const help = document.getElementById('openHowToPlayBtn');
        if (help) help.style.display = 'none';

        const LEVEL = { easy: 1, normal: 1.25, hard: 1.5 };

        /** Kazanan yüksekliği, çabukluğu ve düşürmediği bloklar için; kaybeden kurduğu kule için puan alır. */
        const scoreOf = (r) => {
            const level = LEVEL[r.difficulty] || 1;
            let points = r.bricks * 20;
            if (r.mode === 'race') points += r.height * 100 + (r.won ? 1500 + Math.max(0, 240 - r.seconds) * 10 : 0);
            else if (r.mode === 'survival') points += r.won ? 1500 + r.hearts * 500 : 0;
            else if (r.mode === 'puzzle') points += r.puzzleScore * 60 + (r.won ? 1000 + r.puzzleIndex * 250 : 0);
            else if (r.mode === 'scales') points += r.crystals * 150 + (r.won ? 1500 : 0);
            else if (r.mode === 'endless') return Math.round(points + r.height * 150); // zorluk seviyesi yok
            if (r.won && r.lost === 0) points += 400;
            return Math.round(points * level);
        };

        const save = async (r) => {
            const score = Math.min(50000, scoreOf(r));
            // Sunucunun kabul etmeyeceği kadar kısa maçlar gönderilmez
            if (r.seconds < 5 || r.bricks < 1 || score < 1) return;
            const token = document.querySelector('input[name="__RequestVerificationToken"]');
            try {
                const res = await fetch('/api/games/minare-mystica/score', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'Accept': 'application/json',
                        'RequestVerificationToken': token ? token.value : ''
                    },
                    body: JSON.stringify({
                        difficulty: r.mode,
                        score,
                        durationSeconds: r.seconds,
                        mistakes: r.lost,
                        completedCells: r.bricks,
                        displayName: r.name || sessionStorage.getItem('divan_guest_nick') || ''
                    })
                });
                const data = await res.json();
                if (!res.ok || !data.success) throw new Error(data.message);
                const place = data.currentRank ? `, ${data.currentRank}. ${T.rank}` : '';
                status.textContent = `${data.finalScore} ${T.points}${place}. ${data.message}`;
                if (window.DivanGameSDK) window.DivanGameSDK.loadLeaderboard(r.mode);
            } catch (e) {
                status.textContent = T.failed;
            }
        };

        window.addEventListener('message', (e) => {
            if (e.origin !== location.origin || e.source !== frame.contentWindow) return;
            if (e.data && e.data.type === 'minare-mystica:exit') {
                if (history.state?.minareFull) history.back();
                else exitFull();
            }
            if (e.data && e.data.type === 'minare-mystica:result') void save(e.data.result);
        });
    });
})();
