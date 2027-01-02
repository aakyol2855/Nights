// Herkese açık odaların listesi: oyunların giriş ekranında ve Oyunhane ana sayfasında kullanılır.
(() => {
    'use strict';

    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);
    const el = (tag, className, text) => {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text) node.textContent = text;
        return node;
    };

    const fetchRooms = async () => {
        const resp = await fetch('/api/games/open-rooms', { headers: { Accept: 'application/json' } });
        if (!resp.ok) throw new Error(String(resp.status));
        return resp.json();
    };

    const roomRow = (room, title, detail, action) => {
        const row = el('li', 'open-room');
        const info = el('div', 'open-room-info');
        info.append(el('strong', '', title), el('small', '', `${detail ? `${detail} • ` : ''}${room.players}/${room.max}`));
        row.append(info, action);
        return row;
    };

    /**
     * Oyunun giriş ekranına listeyi yerleştirir. onJoin(oda) katılır, onCreate() oda kurmaya yönlendirir.
     * Ekran yeniden çizilip kutu sayfadan kalkınca yenileme kendiliğinden durur.
     */
    const mount = (box, key, { onJoin, onCreate, detail = () => '' }) => {
        box.classList.add('open-rooms');
        const head = el('h3', '', T('Açık odalar', 'Open rooms'));
        const body = el('div');
        body.setAttribute('aria-live', 'polite');
        box.replaceChildren(head, body);

        const refresh = async () => {
            let rooms;
            try {
                rooms = (await fetchRooms())[key] || [];
            } catch {
                return;
            }
            if (rooms.length === 0) {
                const empty = el('p', 'open-rooms-empty', T('Şu an açık oda yok.', 'There are no open rooms right now.'));
                const create = el('button', 'btn-ottoman-outline', T('Açık oda kur', 'Create an open room'));
                create.type = 'button';
                create.addEventListener('click', onCreate);
                body.replaceChildren(empty, create);
                return;
            }
            const list = el('ul');
            rooms.forEach((room) => {
                const join = el('button', 'btn-divan-primary', T('Katıl', 'Join'));
                join.type = 'button';
                join.addEventListener('click', () => onJoin(room));
                list.append(roomRow(room, room.host, detail(room), join));
            });
            body.replaceChildren(list);
        };

        refresh();
        const timer = setInterval(() => {
            if (!box.isConnected) clearInterval(timer);
            else if (!document.hidden) refresh();
        }, 8000);
    };

    window.DivanOpenRooms = { mount };

    // Oyunhane ana sayfasındaki toplu liste
    const hub = document.getElementById('hubOpenRooms');
    if (!hub) return;
    const games = {
        sudokuArena: ['Sudoku Arena', '/oyunhane/sudoku-arena'],
        mubareze: [T('Mübareze', 'Mubareze'), '/oyunhane/mubareze'],
        tabu: [T('Tabu', 'Taboo'), '/oyunhane/tabu'],
        vampirKoylu: [T('Vampir Köylü', 'Vampire Village'), '/oyunhane/vampir-koylu']
    };
    const refreshHub = async () => {
        let all;
        try {
            all = await fetchRooms();
        } catch {
            return;
        }
        const list = el('ul');
        Object.entries(games).forEach(([key, [name, href]]) => {
            (all[key] || []).forEach((room) => {
                const link = el('a', 'btn-ottoman-outline', T('Odaya git', 'Go to room'));
                link.href = href;
                list.append(roomRow(room, name, room.host, link));
            });
        });
        hub.replaceChildren(list.childElementCount
            ? list
            : el('p', 'open-rooms-empty', T('Şu an açık oda yok. Sudoku Arena, Mübareze, Tabu veya Vampir Köylü içinde "Herkese açık" seçeneğiyle bir oda kurabilirsin.', 'There are no open rooms right now. You can create one with the "Public" option in Sudoku Arena, Mubareze, Taboo or Vampire Village.')));
    };
    refreshHub();
    setInterval(() => { if (!document.hidden) refreshHub(); }, 15000);
})();
