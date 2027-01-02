/**
 * RUNEWARD — Divan sayfası ile oyun arasındaki köprü.
 * Oyun /games/runeward/ altında kendi çerçevesinde çalışır; biten seferi buraya bildirir,
 * bu dosya da puanı hesaplayıp ortak skor uç noktasına gönderir.
 */
(() => {
    document.addEventListener('DOMContentLoaded', () => {
        const mount = document.getElementById('gameBoardMount');
        if (!mount) return;
        const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
        const T = isEn
            ? { play: 'Play', note: 'Played in landscape. The first load is about 3 MB.', full: 'Full screen', idle: 'Your score is saved to your account. Game progress stays in this browser.', guest: 'Sign in to keep your score. Game progress stays in this browser.', login: 'Sign in', failed: 'Your score could not be saved.', points: 'points', rank: 'rank' }
            : { play: 'Oyna', note: 'Yatay ekranda oynanır. İlk açılışta yaklaşık 3 MB iner.', full: 'Tam ekran', idle: 'Puanın hesabına kaydedilir. Oyundaki ilerlemen bu tarayıcıda kalır.', guest: 'Puanının kalması için giriş yap. Oyundaki ilerlemen bu tarayıcıda kalır.', login: 'Giriş yap', failed: 'Puanın kaydedilemedi.', points: 'puan', rank: 'sıra' };
        const phone = window.matchMedia('(max-width: 767px), (pointer: coarse) and (max-height: 500px)');

        const stage = document.createElement('div');
        stage.className = 'rw-stage';
        let frame = null;

        const load = () => {
            frame = document.createElement('iframe');
            frame.className = 'mm-frame rw-frame';
            frame.title = 'Runeward';
            frame.allow = 'fullscreen; autoplay';
            frame.src = `/games/runeward/index.html?dil=${isEn ? 'en' : 'tr'}`;
            // Klavye tuşları çerçeveye gitsin
            frame.addEventListener('load', () => frame.contentWindow.focus());
            stage.replaceChildren(frame);
        };

        const openFull = async () => {
            try {
                await frame.requestFullscreen();
                await screen.orientation.lock('landscape');
            } catch {
                // iPhone tam ekranı, bilgisayar da yönü kilitlemeyi desteklemez; çerçeve yine ekranı kaplar
            }
            frame?.contentWindow.focus();
        };

        const enterFull = () => {
            load();
            frame.classList.add('mm-full');
            document.documentElement.classList.add('mm-lock');
            // Telefonun geri tuşu siteden çıkmasın, oyunu kapatsın
            history.pushState({ runewardFull: true }, '');
            void openFull();
        };
        const exitFull = () => {
            if (!frame?.classList.contains('mm-full')) return;
            document.documentElement.classList.remove('mm-lock');
            if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
            frame = null;
            showStart();
            stage.scrollIntoView({ block: 'center' });
        };
        window.addEventListener('popstate', exitFull);
        document.addEventListener('fullscreenchange', () => {
            if (!document.fullscreenElement && history.state?.runewardFull) history.back();
        });

        // Telefonda oyun, düğmeye basılınca iner ve ekranı kaplar
        const showStart = () => {
            const start = document.createElement('div');
            start.className = 'rw-start';
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn-divan-primary';
            button.textContent = T.play;
            button.addEventListener('click', enterFull);
            const note = document.createElement('p');
            note.textContent = T.note;
            start.append(button, note);
            stage.replaceChildren(start);
        };

        const bar = document.createElement('div');
        bar.className = 'mm-bar';
        const status = document.createElement('p');
        status.className = 'mm-status';
        status.setAttribute('role', 'status');
        const member = document.getElementById('divanGameHost').dataset.isAuthenticated === 'true';
        status.textContent = member ? T.idle : T.guest;
        const actions = document.createElement('div');
        actions.className = 'mm-actions';
        if (!member) {
            const login = document.createElement('a');
            login.className = 'btn-ottoman-outline';
            login.textContent = T.login;
            login.href = `/Identity/Account/Login?returnUrl=${encodeURIComponent(location.pathname)}`;
            actions.append(login);
        }
        bar.append(status, actions);
        mount.append(stage, bar);

        if (phone.matches) {
            showStart();
        } else {
            load();
            const full = document.createElement('button');
            full.type = 'button';
            full.className = 'btn-ottoman-outline';
            full.textContent = T.full;
            full.hidden = !document.fullscreenEnabled;
            full.addEventListener('click', openFull);
            actions.append(full);
        }

        /** Puan: geçilen en derin yer ve kazanılan savaşlar. Sunucu aynı hesabı denetler. */
        const save = async (r) => {
            if (!(r.battles >= 1) || r.seconds < 5) return;
            const token = document.querySelector('input[name="__RequestVerificationToken"]');
            try {
                const res = await fetch('/api/games/runeward/score', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'Accept': 'application/json',
                        'RequestVerificationToken': token ? token.value : ''
                    },
                    body: JSON.stringify({
                        difficulty: 'expedition',
                        score: r.depth * 1000 + r.battles * 100,
                        durationSeconds: Math.min(r.seconds, 14400),
                        mistakes: 0,
                        completedCells: r.battles,
                        displayName: sessionStorage.getItem('divan_guest_nick') || ''
                    })
                });
                const data = await res.json();
                if (!res.ok || !data.success) throw new Error(data.message);
                const place = data.currentRank ? `, ${data.currentRank}. ${T.rank}` : '';
                status.textContent = `${data.finalScore} ${T.points}${place}. ${data.message}`;
                if (window.DivanGameSDK) window.DivanGameSDK.loadLeaderboard('expedition');
            } catch {
                status.textContent = T.failed;
            }
        };

        window.addEventListener('message', (e) => {
            if (!frame || e.origin !== location.origin || e.source !== frame.contentWindow) return;
            if (e.data?.type === 'runeward:result') void save(e.data.result);
            if (e.data?.type === 'runeward:exit') {
                if (history.state?.runewardFull) history.back();
                else location.href = '/oyunhane';
            }
        });
    });
})();
