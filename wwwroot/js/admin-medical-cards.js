/**
 * Kart paketi yükleme. Dosyayı upload-progress.js parça parça gönderir; kopunca kaldığı yerden sürer.
 */
(() => {
    const panel = document.getElementById('kartYukle');
    if (!panel) return;

    const WORK_TIMEOUT = 180000;
    const MAX_SIZE = 40 * 1024 * 1024;

    const el = (id) => document.getElementById(id);
    const input = el('kartDosya'), bar = el('kartCubuk'), message = el('kartMesaj'), summary = el('kartOzet'), add = el('kartEkle'), again = el('kartTekrar');
    const wait = (ms) => new Promise((done) => setTimeout(done, ms));
    let uploadId = '', busy = false, lastStep = null;

    const { Refused } = DivanUpload;
    const onWait = (pause) => { message.textContent = `Bağlantı koptu, ${pause} saniye sonra kaldığı yerden sürecek…`; };
    const work = (url) => DivanUpload.request(url, { id: uploadId }, { method: 'POST' }, { timeout: WORK_TIMEOUT, onWait });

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

        const meter = DivanUpload.meter(file.size);
        el('kartIlerleme').hidden = false;
        uploadId = await DivanUpload.chunked(file, {
            statusUrl: panel.dataset.durum, chunkUrl: panel.dataset.parca,
            onWait: (pause) => { meter.restart(); onWait(pause); },
            onProgress: (received) => {
                meter.update(received);
                bar.style.width = `${meter.percent()}%`;
                message.textContent = `Yükleniyor: ${DivanUpload.percentText(meter.percent())} · ${meter.text()}`;
            }
        });
        await preview();
    }

    async function preview() {
        message.textContent = 'Paket inceleniyor…';
        const p = await work(panel.dataset.incele);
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
        const r = await work(panel.dataset.ekle);
        message.textContent = `Bitti: ${r.added} kart eklendi, ${r.changed} kart güncellendi${r.badImages ? `, ${r.badImages} resim alınamadı` : ''}. Sayfa yenileniyor…`;
        await wait(2500);
        location.reload();
    }

    input.addEventListener('change', () => run(upload));
    add.addEventListener('click', () => run(apply));
    again.addEventListener('click', () => lastStep && run(lastStep));
    addEventListener('beforeunload', (e) => { if (busy && !message.textContent.startsWith('Bitti')) e.preventDefault(); });
})();
