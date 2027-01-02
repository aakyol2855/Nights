/**
 * Kart paketi yükleme. Sunucunun Wi-Fi kartı yük altında kopup kendini yeniden başlattığı için
 * dosya 96 KB'lık parçalarla, birer birer ve araya kısa mola koyarak gider; kopunca kaldığı yerden sürer.
 */
(() => {
    const panel = document.getElementById('kartYukle');
    if (!panel) return;

    const PIECE = 96 * 1024;
    const REST = 250;
    const PIECE_TIMEOUT = 45000;
    const WORK_TIMEOUT = 180000;
    const MAX_TRIES = 14;
    const MAX_SIZE = 40 * 1024 * 1024;

    const el = (id) => document.getElementById(id);
    const input = el('kartDosya'), bar = el('kartCubuk'), message = el('kartMesaj'), summary = el('kartOzet'), add = el('kartEkle'), again = el('kartTekrar');
    const wait = (ms) => new Promise((done) => setTimeout(done, ms));
    let uploadId = '', busy = false, lastStep = null;

    class Refused extends Error {}

    // Bağlantı hatasında bekleyip yeniden dener; sunucunun açıkça reddettiği istek yinelenmez
    async function request(url, params, options, timeout) {
        for (let attempt = 1; ; attempt++) {
            try {
                const response = await fetch(`${url}?${new URLSearchParams(params)}`, {
                    ...options, signal: AbortSignal.timeout(timeout),
                    headers: { Accept: 'application/json', RequestVerificationToken: NightsApp.getToken(), 'Content-Type': 'application/octet-stream' }
                });
                if (response.redirected || [400, 401, 403].includes(response.status)) throw new Refused('Oturumun kapanmış olabilir. Sayfayı yenileyip aynı dosyayı seç, kaldığı yerden sürer.');
                if (response.status === 422) throw new Refused((await response.json()).message);
                if (!response.ok) throw new Error(String(response.status));
                return await response.json();
            } catch (error) {
                if (error instanceof Refused) throw error;
                if (attempt >= MAX_TRIES) throw new Refused('Sunucuya ulaşılamadı. Bağlantı gelince "Yeniden dene" düğmesine bas, kaldığı yerden sürer.');
                const pause = Math.min(60, 2 ** attempt);
                message.textContent = `Bağlantı koptu, ${pause} saniye sonra kaldığı yerden sürecek…`;
                await wait(pause * 1000);
            }
        }
    }

    function fnv1a(bytes) {
        let hash = 0x811c9dc5;
        for (let i = 0; i < bytes.length; i++) hash = Math.imul(hash ^ bytes[i], 0x01000193);
        return (hash >>> 0).toString(16).padStart(8, '0');
    }

    async function run(step) {
        if (busy) return;
        busy = true;
        lastStep = step;
        input.disabled = true;
        add.hidden = again.hidden = true;
        try {
            await step();
        } catch (error) {
            message.textContent = error instanceof Refused ? error.message : 'Dosya okunamadı.';
            again.hidden = false;
        } finally {
            busy = false;
            input.disabled = false;
        }
    }

    async function upload() {
        const file = input.files[0];
        summary.hidden = true;
        if (!file) { message.textContent = ''; return; }
        if (!file.size || file.size > MAX_SIZE) { message.textContent = 'Paket boş olamaz, en fazla 40 MB olabilir.'; return; }

        const bytes = new Uint8Array(await file.arrayBuffer());
        uploadId = `${bytes.length}-${fnv1a(bytes)}`;
        el('kartIlerleme').hidden = false;
        let { received } = await request(panel.dataset.durum, { id: uploadId }, {}, PIECE_TIMEOUT);
        const show = () => {
            const percent = Math.floor(100 * received / bytes.length);
            bar.style.width = `${percent}%`;
            message.textContent = `Yükleniyor: %${percent}`;
        };
        show();
        while (received < bytes.length) {
            ({ received } = await request(panel.dataset.parca, { id: uploadId, offset: received },
                { method: 'POST', body: bytes.subarray(received, received + PIECE) }, PIECE_TIMEOUT));
            show();
            await wait(REST);
        }
        await preview();
    }

    async function preview() {
        message.textContent = 'Paket inceleniyor…';
        const p = await request(panel.dataset.incele, { id: uploadId }, { method: 'POST' }, WORK_TIMEOUT);
        const list = (title, items, total) => {
            if (!total) return;
            const details = document.createElement('details'), head = document.createElement('summary'), ul = document.createElement('ul');
            head.textContent = `${title}: ${total}`;
            for (const item of items) ul.append(Object.assign(document.createElement('li'), { textContent: item }));
            if (total > items.length) ul.append(Object.assign(document.createElement('li'), { textContent: `ve ${total - items.length} kart daha` }));
            details.append(head, ul);
            summary.append(details);
        };
        summary.replaceChildren(Object.assign(document.createElement('h3'), { textContent: p.title }));
        const parts = [`${p.new} yeni kart`];
        if (p.changed) parts.push(`${p.changed} güncellenecek kart`);
        if (p.same) parts.push(`${p.same} kart sitede zaten var`);
        if (p.images) parts.push(`${p.images} resim`);
        summary.append(Object.assign(document.createElement('p'), { textContent: parts.join(', ') + '.' }));
        list(panel.dataset.grup || 'Derslere göre', p.subjects, p.subjects.length);
        list('Benzeri olduğu için atlanacak', p.similarExamples, p.similar);
        list('Hatalı olduğu için atlanacak', p.invalidExamples, p.invalid);
        summary.hidden = false;
        add.hidden = !(p.new + p.changed);
        message.textContent = add.hidden ? 'Bu pakette eklenecek yeni bir şey yok.' : 'Paket hazır. Kontrol edip ekleyebilirsin.';
    }

    async function apply() {
        message.textContent = 'Kartlar ekleniyor, sayfayı kapatma…';
        const r = await request(panel.dataset.ekle, { id: uploadId }, { method: 'POST' }, WORK_TIMEOUT);
        message.textContent = `Bitti: ${r.added} kart eklendi, ${r.changed} kart güncellendi${r.badImages ? `, ${r.badImages} resim alınamadı` : ''}. Sayfa yenileniyor…`;
        await wait(2500);
        location.reload();
    }

    input.addEventListener('change', () => run(upload));
    add.addEventListener('click', () => run(apply));
    again.addEventListener('click', () => lastStep && run(lastStep));
    addEventListener('beforeunload', (e) => { if (busy && !message.textContent.startsWith('Bitti')) e.preventDefault(); });
})();
