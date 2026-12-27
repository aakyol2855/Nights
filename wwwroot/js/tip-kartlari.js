/**
 * Tıp kartları. Kart paketleri bir kez iner ve tarayıcıda kalır; cevaplar önce cihaza yazılır,
 * sunucuya toplu gönderilir. Bağlantı yoksa çalışma sürer, cevaplar sonra gider.
 */
(() => {
    const root = document.getElementById('tk');
    if (!root) return;

    const $ = (id) => document.getElementById('tk-' + id);
    const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);
    const DAY = 864e5;
    const NEW_PER_DAY = 20;
    const SEND_AFTER = 10;
    const SEND_DELAY = 15000;
    const KEY = 'tipkart:' + root.dataset.anahtar;

    const read = (key, fallback) => { try { return JSON.parse(localStorage.getItem(key)) ?? fallback; } catch { return fallback; } };
    const write = (key, value) => { try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* depolama kapalı: ilerleme yalnızca sunucuda */ } };

    // k: {kart: [aralıkGün, sonraki, tekrar, unutma, ilk, güncelleme]}, q: {gönderilmeyi bekleyen kart: güncelleme}, e: {gün: ek yeni kart}
    const S = Object.assign({ k: {}, q: {}, e: {} }, read(KEY, {}));
    const prefs = Object.assign({ ders: '', mod: 'tekrar' }, read(KEY + ':ayar', {}));
    const save = () => write(KEY, S);

    let cards = [], byId = {}, subjects = [], queue = [], current = null, open = false, undo = null, partial = false;

    // Gezinme: entry gösterilen kartın kaydı {card, open, n: verilen cevap, before: cevaptan önceki durum}.
    // trail geride kalanlar, ahead "Önceki" ile geri dönülünce ileride kalanlar.
    let entry = null, trail = [], ahead = [];

    const dayOf = (ms) => { const d = new Date(ms); return `${d.getFullYear()}-${d.getMonth() + 1}-${d.getDate()}`; };
    const shuffle = (a) => { for (let i = a.length - 1; i > 0; i--) { const j = Math.random() * (i + 1) | 0; [a[i], a[j]] = [a[j], a[i]]; } return a; };

    // ------------------------------------------------------------ sunucuyla eşitleme
    let sending = false, timer = 0, failures = 0;

    const post = (url, body, keepalive = false) => fetch(url, {
        method: 'POST', keepalive, body: JSON.stringify(body),
        headers: { 'Content-Type': 'application/json', Accept: 'application/json', RequestVerificationToken: NightsApp.getToken() }
    }).then((r) => {
        if (!r.ok || r.redirected) throw new Error(r.redirected ? 'giris' : String(r.status));
        return r;
    });

    const batch = () => Object.entries(S.q).slice(0, 150);
    const wire = ([key, updatedMs]) => {
        const s = S.k[key];
        return { key, updatedMs, state: s ? { intervalDays: s[0], dueMs: Math.round(s[1]), reviews: s[2], lapses: s[3], firstMs: s[4] } : null };
    };

    async function send() {
        clearTimeout(timer);
        timer = 0;
        if (sending) return;
        sending = true;
        try {
            for (let items = batch(); items.length; items = batch()) {
                await post('/TipKartlari/ilerleme', items.map(wire));
                for (const [key, sent] of items) if (S.q[key] === sent) delete S.q[key];
                save();
            }
            failures = 0;
        } catch {
            failures++;
            schedule(Math.min(300000, 15000 * 2 ** failures));
        } finally {
            sending = false;
            showSaved();
        }
    }
    const schedule = (delay) => { clearTimeout(timer); timer = setTimeout(send, delay); };

    function changed(key, updated) {
        S.q[key] = updated;
        save();
        if (failures) return;
        if (Object.keys(S.q).length >= SEND_AFTER) send(); else schedule(SEND_DELAY);
    }

    document.addEventListener('visibilitychange', () => {
        const items = batch();
        if (document.visibilityState !== 'hidden' || !items.length || sending) return;
        post('/TipKartlari/ilerleme', items.map(wire), true)
            .then(() => { for (const [key, sent] of items) if (S.q[key] === sent) delete S.q[key]; save(); })
            .catch(() => schedule(SEND_DELAY));
    });
    addEventListener('online', () => { failures = 0; if (Object.keys(S.q).length) send(); });

    const showSaved = () => {
        const n = Object.keys(S.q).length;
        $('kayit').textContent = n ? `${n} cevap bu cihazda bekliyor, bağlantı kurulunca hesabına kaydedilecek.` : 'Cevapların hesabına kaydedildi, başka cihazdan devam edebilirsin.';
    };

    async function pull() {
        const r = await fetch('/TipKartlari/ilerleme', { headers: { Accept: 'application/json' } });
        if (!r.ok || r.redirected) throw new Error('ilerleme');
        const next = {};
        for (const [key, u, g, due, n, z, first] of await r.json()) next[key] = [g, due, n, z, first, u];
        // Henüz gönderilmemiş cevaplar sunucudakinden yeniyse kalır
        for (const [key, u] of Object.entries(S.q)) {
            if (next[key] && next[key][5] > u) delete S.q[key];
            else if (S.k[key]) next[key] = S.k[key];
            else delete next[key];
        }
        S.k = next;
        save();
    }

    // ------------------------------------------------------------ sıra ve zamanlama
    const pool = () => cards.filter((k) => !prefs.ders || k.d === prefs.ders);
    const newLeft = () => {
        const today = dayOf(Date.now());
        const started = Object.values(S.k).filter((s) => dayOf(s[4]) === today).length;
        return Math.max(0, NEW_PER_DAY + (S.e[today] || 0) - started);
    };

    function build() {
        const p = pool(), now = Date.now();
        if (prefs.mod === 'tekrar') queue = [...shuffle(p.filter((k) => S.k[k.i]?.[1] <= now)), ...shuffle(p.filter((k) => !S.k[k.i])).slice(0, newLeft())];
        else if (prefs.mod === 'resim') queue = shuffle(p.filter((k) => k.t));
        else if (prefs.mod === 'zor') queue = shuffle(p.filter((k) => S.k[k.i]?.[3] > 0));
        else queue = shuffle([...p]);
        undo = null;
        entry = null;
        trail = [];
        ahead = [];
        next();
    }
    function show(e) { entry = e; current = e?.card || null; open = !!e?.open; draw(); }
    function next() {
        if (entry) trail.push(entry);
        show(ahead.pop() || (queue.length ? { card: queue.shift() } : null));
    }
    function forward() { if (entry) { next(); toTop(); } }
    function back() {
        if (!trail.length) return;
        if (entry) ahead.push(entry);
        show(trail.pop());
        toTop();
    }
    const answered = (e) => e.n !== undefined;
    // Cevaplanmadan geçilen, sonradan da cevaplanmayan kartlar
    const skipped = () => {
        const done = new Set(trail.filter(answered).map((e) => e.card));
        return [...new Set(trail.filter((e) => !answered(e)).map((e) => e.card))].filter((k) => !done.has(k));
    };
    // Cevabı değiştirilen kart, ilk cevabından önceki durumuna göre hesaplanır; iki kez sayılmaz
    const base = () => answered(entry) ? entry.before : S.k[current.i];

    const interval = (n) => {
        const g = base()?.[0] || 0;
        if (n === 0) return 0;
        if (n === 1) return Math.max(1, g * 1.2);
        if (n === 2) return g < 1 ? 2 : Math.max(4, g * 2.3);
        return g < 1 ? 4 : Math.max(6, g * 3.2);
    };
    const span = (g) => g < 1 ? '10 dk' : g < 30 ? `${Math.round(g)} gün` : g < 365 ? `${Math.round(g / 30)} ay` : `${(g / 365).toFixed(1).replace('.', ',')} yıl`;

    function rate(n) {
        if (!current || !open) return;
        const card = current, stored = S.k[card.i], before = base(), now = Date.now(), g = Math.min(3650, interval(n));
        undo = { card, before: stored && [...stored], queue: [...queue], trail: [...trail], ahead: [...ahead], entry: { ...entry, open: true } };
        S.k[card.i] = [g, now + (g ? g * DAY - 4 * 36e5 : 6e5), (before?.[2] || 0) + 1, Math.max(0, (before?.[3] || 0) + (n === 0 ? 1 : n === 3 ? -1 : 0)), stored?.[4] || now, now];
        Object.assign(entry, { n, before: before && [...before], open: true });
        changed(card.i, now);
        queue = queue.filter((k) => k !== card);
        if (n === 0) queue.splice(Math.min(6, queue.length), 0, card);
        next();
        toTop();
    }
    function takeBack() {
        if (!undo) return;
        const now = Date.now(), { card, before } = undo;
        if (before) { before[5] = now; S.k[card.i] = before; } else delete S.k[card.i];
        ({ queue, trail, ahead } = undo);
        const e = undo.entry;
        undo = null;
        changed(card.i, now);
        show(e);
    }

    // ------------------------------------------------------------ çizim
    const toTop = () => { if (root.getBoundingClientRect().top < 0) root.scrollIntoView(); };
    const picture = (k, alt) => `<img src="/TipKartlari/resim/${esc(k.r[0])}" alt="${esc(alt)}">`;

    function draw() {
        const box = $('kart'), keys = $('tus'), k = current;
        $('geri').disabled = !undo;
        $('once').disabled = !trail.length;
        $('sonra').disabled = !k;
        $('hata').hidden = !k;
        $('hata-form').hidden = true;
        $('sol').innerHTML = `Kalan <b>${queue.length + ahead.filter((e) => !answered(e)).length + (k && !answered(entry) ? 1 : 0)}</b>`;
        $('sag').innerHTML = `Çalışılan <b>${cards.filter((c) => S.k[c.i]).length}</b> / ${cards.length}`;

        const left = k ? [] : skipped();
        if (left.length) {
            box.className = 'on bitti';
            box.innerHTML = `<h2>Sona geldin</h2><p>${left.length} kartı cevaplamadan geçtin.</p>`;
            keys.innerHTML = '<button type="button" class="tk-tek" data-gecilen>Geçtiklerime dön</button>';
            return;
        }
        if (!k) {
            const daily = prefs.mod === 'tekrar', unseen = pool().some((c) => !S.k[c.i]);
            box.className = 'on bitti';
            box.innerHTML = `<h2>${prefs.mod === 'zor' ? 'Zorlandığın kart yok' : 'Bugünlük bitti'}</h2><p>${!daily ? 'Başka bir ders veya çalışma biçimi seç.' : unseen ? 'Yeni kartlar yarın açılır. İstersen şimdi 20 kart daha al.' : 'Buradaki bütün kartları gördün. Tekrar zamanı gelenler burada çıkacak.'}</p>`;
            keys.innerHTML = daily && unseen ? '<button type="button" class="tk-tek" data-daha>20 kart daha</button>' : '';
            return;
        }
        if (!open) {
            const ask = k.t && k.r;
            box.className = 'on';
            box.innerHTML = `<span class="tk-ders">${esc(k.d)}</span>` + (ask ? picture(k, 'Tanınacak görsel') + '<h2 class="tk-soru">Bu nedir?</h2>' : `<h2 lang="la">${esc(k.o)}</h2>`);
            keys.innerHTML = '<button type="button" class="tk-tek" data-cevir>Cevabı göster</button>';
        } else {
            const sources = k.s.map((s) => `<li>${s[1] ? `<a href="${esc(s[1])}" target="_blank" rel="noopener noreferrer">${esc(s[0])}</a>` : esc(s[0])}</li>`).join('');
            const credit = k.r ? `<li>Resim: ${esc(k.r[1] || 'yazar belirtilmemiş')}, ${esc(k.r[2])}, <a href="${esc(k.r[3])}" target="_blank" rel="noopener noreferrer">Wikimedia Commons</a></li>` : '';
            box.className = 'arka';
            box.innerHTML = `<span class="tk-ders">${esc(k.d)}</span><h2 lang="la">${esc(k.o)}</h2><p class="tk-ad">${esc(k.a)}</p><p class="tk-bilgi">${esc(k.b)}</p>${k.r ? picture(k, k.a) : ''}` +
                (k.y ? `<details><summary>Detay</summary><p>${esc(k.y)}</p></details>` : '') + `<details><summary>Kaynak</summary><ul>${sources}${credit}</ul></details>`;
            keys.innerHTML = `<div class="tk-puan">${['Bilemedim', 'Zor', 'İyi', 'Kolay'].map((name, n) => `<button type="button" data-n="${n}"${entry.n === n ? ' aria-pressed="true"' : ''}>${name}<small>${span(interval(n))}</small></button>`).join('')}</div>`;
            // Sıradaki resim, kart açılmadan sessizce insin
            if (queue[0]?.r) new Image().src = `/TipKartlari/resim/${queue[0].r[0]}`;
        }
        for (const img of box.querySelectorAll('img')) img.addEventListener('error', () => { img.alt = 'Resim yüklenemedi, internet bağlantını kontrol et'; }, { once: true });
    }
    function flip() { if (current && !open) { open = entry.open = true; draw(); toTop(); } }

    $('kart').addEventListener('click', (e) => { if (!open && !e.target.closest('a')) flip(); });
    $('tus').addEventListener('click', (e) => {
        const b = e.target.closest('button');
        if (!b) return;
        if ('cevir' in b.dataset) flip();
        else if ('gecilen' in b.dataset) { queue = skipped(); trail = []; next(); }
        else if ('daha' in b.dataset) { const today = dayOf(Date.now()); S.e = { [today]: (S.e[today] || 0) + 20 }; save(); build(); }
        else rate(Number(b.dataset.n));
    });
    $('geri').addEventListener('click', takeBack);
    $('once').addEventListener('click', back);
    $('sonra').addEventListener('click', forward);
    document.addEventListener('keydown', (e) => {
        if ($('calis').hidden || e.ctrlKey || e.metaKey || e.altKey || e.target.closest?.('input, textarea, select')) return;
        if (/^[1-4]$/.test(e.key)) rate(e.key - 1);
        else if (e.key === 'ArrowLeft') back();
        else if (e.key === 'ArrowRight') forward();
        else if ((e.key === ' ' || e.key === 'Enter') && !open && !e.target.closest?.('button, a, summary')) { e.preventDefault(); flip(); }
    });

    // ------------------------------------------------------------ hata bildirme
    $('hata').addEventListener('click', () => { $('hata-form').hidden = false; $('hata-metin').value = ''; $('hata-metin').focus(); });
    $('hata-vazgec').addEventListener('click', () => { $('hata-form').hidden = true; });
    $('hata-form').addEventListener('submit', async (e) => {
        e.preventDefault();
        const button = e.submitter;
        if (button) button.disabled = true;
        try {
            await post('/TipKartlari/hata', { key: current.i, text: $('hata-metin').value });
            $('hata-form').hidden = true;
            NightsApp.notify('Bildirimin gönderildi, teşekkürler.');
        } catch {
            NightsApp.notify('Gönderilemedi. Bağlantını kontrol edip yeniden dene.', true);
        } finally {
            if (button) button.disabled = false;
        }
    });

    // ------------------------------------------------------------ arama ve durum
    const plain = (s) => s.toLocaleLowerCase('tr').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/ı/g, 'i').replace(/æ/g, 'ae');

    function search() {
        const q = plain($('q').value.trim());
        const found = cards.filter((k) => !q || q.split(/\s+/).every((w) => k.z.includes(w)));
        if (q) { const order = (k) => k.x.startsWith(q) ? 0 : k.x.includes(q) ? 1 : 2; found.sort((a, b) => order(a) - order(b)); }
        $('qsay').textContent = `${found.length} kart${found.length > 60 ? ', ilk 60 gösteriliyor' : ''}`;
        $('sonuc').innerHTML = found.slice(0, 60).map((k) => `<button type="button" data-i="${k.i}"><b>${esc(k.o)}</b><small>${esc(k.a)} · ${esc(k.d)}</small></button>`).join('');
    }
    $('q').addEventListener('input', search);
    $('sonuc').addEventListener('click', (e) => {
        const b = e.target.closest('button');
        if (!b) return;
        const found = byId[b.dataset.i];
        if (entry && entry.card !== found) trail.push(entry);
        queue = queue.filter((k) => k !== found);
        undo = null;
        location.hash = 'calis';
        show(entry?.card === found ? { ...entry, open: true } : { card: found, open: true });
        toTop();
    });

    function status() {
        const seen = cards.filter((k) => S.k[k.i]), now = Date.now();
        $('ozet').textContent = `${seen.length} kart çalışıldı, ${seen.filter((k) => S.k[k.i][1] <= now).length} kart tekrar bekliyor`;
        showSaved();
        $('cubuklar').innerHTML = subjects.map((d) => {
            const all = cards.filter((k) => k.d === d), n = all.filter((k) => S.k[k.i]).length;
            return `<div class="tk-cubuk"><span>${esc(d)}</span><span>${n} / ${all.length}</span><i><b style="width:${100 * n / all.length}%"></b></i></div>`;
        }).join('');
    }

    function route() {
        const name = ['calis', 'ara', 'durum'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'calis';
        for (const s of ['calis', 'ara', 'durum']) $(s).hidden = s !== name;
        root.querySelectorAll('nav button').forEach((b) => b.dataset.g === name ? b.setAttribute('aria-current', 'page') : b.removeAttribute('aria-current'));
        if (!cards.length) return;
        if (name === 'ara') search();
        if (name === 'durum') { status(); if (Object.keys(S.q).length) send(); }
    }
    root.querySelector('nav').addEventListener('click', (e) => { if (e.target.dataset.g) location.hash = e.target.dataset.g; });
    addEventListener('hashchange', route);
    for (const name of ['ders', 'mod']) $(name).addEventListener('change', (e) => { prefs[name] = e.target.value; write(KEY + ':ayar', prefs); build(); });

    // ------------------------------------------------------------ açılış
    const wait = (ms) => new Promise((done) => setTimeout(done, ms));
    async function loadPack([id, version]) {
        for (let attempt = 0; attempt < 3; attempt++) {
            if (attempt) await wait(2000 * attempt);
            try {
                const r = await fetch(`/TipKartlari/paket/${id}/${version}`);
                if (r.status === 404) return [];
                if (r.ok && !r.redirected) return await r.json();
            } catch { /* yeniden dene */ }
        }
        partial = true;
        return [];
    }

    async function start() {
        route();
        const packs = JSON.parse(root.dataset.paketler);
        if (!packs.length) { $('kart').textContent = 'Henüz kart yüklenmedi.'; return; }
        const progress = pull().catch(() => { failures = 1; });
        // Paketler sırayla iner: sunucuya aynı anda yük binmesin
        for (const p of packs) cards.push(...await loadPack(p));
        await progress;
        if (!cards.length) { $('kart').textContent = 'Kartlar yüklenemedi. Bağlantını kontrol edip sayfayı yenile.'; return; }

        for (const k of cards) { byId[k.i] = k; k.x = plain(`${k.o} ${k.a}`); k.z = plain([k.o, k.a, k.b, k.y, k.d].join(' ')); }
        subjects = [...new Set(cards.map((k) => k.d))];
        $('ders').insertAdjacentHTML('beforeend', subjects.map((d) => `<option>${esc(d)}</option>`).join(''));
        if (!subjects.includes(prefs.ders)) prefs.ders = '';
        $('ders').value = prefs.ders;
        $('mod').value = prefs.mod;
        build();
        route();
        if (partial) NightsApp.notify('Kartların bir bölümü yüklenemedi. Sayfayı sonra yenile.', true);
        if (Object.keys(S.q).length) schedule(failures ? 30000 : 2000);
        failures = 0;
    }
    start();
})();
