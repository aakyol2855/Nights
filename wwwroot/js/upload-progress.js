/**
 * DİVAN - Yükleme ilerlemesi
 * Dosya gönderen her ekran bunu kullanır. Küçük dosyalar tek istekle (DivanUpload.send),
 * büyük dosyalar parça parça ve kaldığı yerden sürerek (DivanUpload.chunked) gider.
 * Dosya adı ve sunucu iletileri yalnızca textContent ile yazılır.
 */
window.DivanUpload = (() => {
    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);

    // Sunucunun Wi-Fi kartı yük altında koptuğu için parçalar küçük ve aralıklı gider
    const PIECE = 96 * 1024;
    const REST = 250;
    const PIECE_TIMEOUT = 45000;
    const MAX_TRIES = 14;
    const QUIET_MS = 8000;

    class Refused extends Error {}
    class Cancelled extends Refused {
        constructor() { super(T('Yükleme iptal edildi.', 'Upload cancelled.')); }
    }

    const size = (bytes) => bytes < 1024 * 1024
        ? `${Math.ceil(bytes / 1024)} KB`
        : `${(bytes / 1024 / 1024).toLocaleString(isEn ? 'en' : 'tr', { maximumFractionDigits: 1 })} MB`;
    const clock = (seconds) => `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
    const percentText = (value) => (isEn ? `${value}%` : `%${value}`);

    /** Hız ve kalan süre. Hız son 15 saniyeden ölçülür; önceden yüklenmiş bölüm hıza sayılmaz. */
    function meter(total) {
        let samples = [];
        let sent = 0;
        return {
            update(bytes) {
                const now = Date.now();
                sent = Math.min(bytes, total);
                samples.push([now, sent]);
                while (samples.length > 2 && now - samples[0][0] > 15000) samples.shift();
            },
            restart() { samples = []; },
            percent: () => Math.floor((100 * sent) / total),
            text() {
                const parts = [`${size(sent)} / ${size(total)}`];
                const first = samples[0], last = samples.at(-1);
                const seconds = first ? (last[0] - first[0]) / 1000 : 0;
                if (seconds >= 2 && last[1] > first[1]) {
                    const speed = (last[1] - first[1]) / seconds;
                    parts.push(`${size(speed)}/${T('sn', 's')}`, T(`kalan ${clock((total - sent) / speed)}`, `${clock((total - sent) / speed)} left`));
                }
                return parts.join(' · ');
            }
        };
    }

    async function siteIsUp() {
        try {
            const response = await fetch('/durum', { cache: 'no-store', signal: AbortSignal.timeout(8000) });
            return response.status < 500;
        } catch {
            return false;
        }
    }

    /** Sayfanın altında duran ilerleme kutusu. */
    function panel(file, onCancel) {
        const make = (tag, className, text = '') => Object.assign(document.createElement(tag), { className, textContent: text });
        const box = make('section', 'upload-box');
        const title = make('strong', 'upload-title');
        const percent = make('span', 'upload-percent');
        const bar = make('progress', 'upload-bar');
        const detail = make('p', 'upload-detail');
        const note = make('p', 'upload-note');
        const cancel = make('button', 'btn-ottoman-outline upload-cancel', T('İptal', 'Cancel'));
        const head = make('div', 'upload-head');
        box.setAttribute('aria-label', T('Yükleme durumu', 'Upload status'));
        bar.max = 100;
        bar.setAttribute('aria-label', T('Yükleme ilerlemesi', 'Upload progress'));
        note.setAttribute('role', 'status');
        cancel.type = 'button';
        cancel.addEventListener('click', onCancel);
        title.textContent = title.title = file.name;
        head.append(title, percent);
        box.append(head, bar, detail, note, cancel);
        document.body.append(box);

        const progress = meter(file.size);
        let phase = 'sending', phaseStart = Date.now(), lastMove = Date.now(), lastCheck = 0, waiting = '', checking = false;

        const setNote = (text, warn = false) => {
            if (note.textContent !== text) note.textContent = text;
            box.classList.toggle('is-waiting', warn);
        };

        const check = async () => {
            if (checking || Date.now() - lastCheck < 10000) return;
            checking = true;
            const moved = lastMove, checkedPhase = phase;
            const up = await siteIsUp();
            checking = false;
            lastCheck = Date.now();
            if (!box.isConnected || moved !== lastMove || checkedPhase !== phase) return;
            if (!up) setNote(T('Siteye şu an ulaşılamıyor. Bağlantı bekleniyor…', 'The site cannot be reached right now. Waiting for the connection…'), true);
            else if (phase === 'sending') setNote(waiting || T('Site ayakta, bağlantı yavaş. Yükleme sürüyor…', 'The site is up but the connection is slow. Still uploading…'), true);
            else setNote(T('Site ayakta, sunucu dosyayı işliyor…', 'The site is up and the server is working on the file…'));
        };

        const draw = () => {
            if (phase === 'sending') {
                bar.value = progress.percent();
                percent.textContent = percentText(progress.percent());
                detail.textContent = progress.text();
            } else {
                detail.textContent = T(`Geçen süre ${clock((Date.now() - phaseStart) / 1000)}`, `Elapsed ${clock((Date.now() - phaseStart) / 1000)}`);
            }
            if (Date.now() - lastMove > QUIET_MS) check();
        };
        const timer = setInterval(draw, 1000);
        const warnLeave = (e) => { if (phase === 'sending') e.preventDefault(); };
        addEventListener('beforeunload', warnLeave);
        setNote(T('Yükleniyor, sayfayı kapatma.', 'Uploading, keep this page open.'));
        draw();

        return {
            move(sent) {
                progress.update(sent);
                lastMove = Date.now();
                waiting = '';
                if (phase === 'sending') setNote(T('Yükleniyor, sayfayı kapatma.', 'Uploading, keep this page open.'));
                draw();
            },
            wait(seconds) {
                waiting = T(`Bağlantı koptu, ${seconds} saniye sonra kaldığı yerden sürecek…`, `Connection lost, resuming in ${seconds} seconds…`);
                progress.restart();
                setNote(waiting, true);
            },
            working(text) {
                if (phase === 'working') return;
                phase = 'working';
                phaseStart = lastMove = Date.now();
                cancel.hidden = true;
                percent.textContent = '';
                bar.removeAttribute('value');
                setNote(text);
                draw();
            },
            close() {
                clearInterval(timer);
                removeEventListener('beforeunload', warnLeave);
                box.remove();
            }
        };
    }

    /** fetch gibi çalışır; formda dosya varsa ilerlemeyi gösterir. */
    function send(url, formData) {
        return new Promise((resolve, reject) => {
            const file = [...formData.values()].find((value) => value instanceof File && value.size);
            const xhr = new XMLHttpRequest();
            const view = file ? panel(file, () => xhr.abort()) : null;
            const finish = (action) => () => { view?.close(); action(); };
            xhr.open('POST', url);
            xhr.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
            xhr.setRequestHeader('Accept', 'application/json');
            if (view) {
                // Ölçülen boyut formun diğer alanlarını da içerir, dosya boyutuna oranlanır
                xhr.upload.addEventListener('progress', (e) => e.lengthComputable && view.move((file.size * e.loaded) / e.total));
                xhr.upload.addEventListener('load', () => view.working(T('Gönderildi, sunucunun yanıtı bekleniyor…', 'Sent, waiting for the server to respond…')));
            }
            xhr.addEventListener('load', finish(() => resolve({
                status: xhr.status,
                ok: xhr.status >= 200 && xhr.status < 300,
                json: async () => JSON.parse(xhr.responseText)
            })));
            xhr.addEventListener('error', finish(() => reject(new TypeError('network'))));
            xhr.addEventListener('abort', finish(() => reject(new Cancelled())));
            xhr.send(formData);
        });
    }

    const wait = (ms, signal) => new Promise((done, fail) => {
        const stop = () => { clearTimeout(timer); fail(new Cancelled()); };
        const timer = setTimeout(() => { signal?.removeEventListener('abort', stop); done(); }, ms);
        if (signal?.aborted) stop();
        else signal?.addEventListener('abort', stop, { once: true });
    });

    /** Bağlantı hatasında bekleyip yeniden dener; sunucunun açıkça reddettiği istek yinelenmez. */
    async function request(url, params, options = {}, { timeout = PIECE_TIMEOUT, signal, onWait } = {}) {
        for (let attempt = 1; ; attempt++) {
            if (signal?.aborted) throw new Cancelled();
            try {
                const limit = AbortSignal.timeout(timeout);
                const response = await fetch(`${url}?${new URLSearchParams(params)}`, {
                    ...options,
                    signal: signal ? AbortSignal.any([signal, limit]) : limit,
                    headers: { Accept: 'application/json', RequestVerificationToken: NightsApp.getToken(), 'Content-Type': 'application/octet-stream' }
                });
                if (response.redirected || [400, 401, 403].includes(response.status)) throw new Refused(T('Oturumun kapanmış olabilir. Sayfayı yenileyip aynı dosyayı seç, kaldığı yerden sürer.', 'You may have been signed out. Reload the page and choose the same file to resume.'));
                if (response.status === 422) throw new Refused((await response.json()).message);
                if (!response.ok) throw new Error(String(response.status));
                return await response.json();
            } catch (error) {
                if (error instanceof Refused) throw error;
                if (signal?.aborted) throw new Cancelled();
                if (attempt >= MAX_TRIES) throw new Refused(T('Sunucuya ulaşılamadı. Bağlantı gelince yeniden dene, kaldığı yerden sürer.', 'The server could not be reached. Try again later, it will resume.'));
                const pause = Math.min(60, 2 ** attempt);
                onWait?.(pause);
                await wait(pause * 1000, signal);
            }
        }
    }

    /** Boyut ve FNV-1a özeti: aynı dosya her zaman aynı kimliği alır. Dosya belleğe bütün alınmaz. */
    async function fileId(file) {
        let hash = 0x811c9dc5;
        for (let start = 0; start < file.size; start += 4 * 1024 * 1024) {
            const bytes = new Uint8Array(await file.slice(start, start + 4 * 1024 * 1024).arrayBuffer());
            for (let i = 0; i < bytes.length; i++) hash = Math.imul(hash ^ bytes[i], 0x01000193);
        }
        return `${file.size}-${(hash >>> 0).toString(16).padStart(8, '0')}`;
    }

    /** İlerleme, sunucunun diske yazdığını bildirdiği bayttır. Yüklenen dosyanın kimliğini döner. */
    async function chunked(file, { statusUrl, chunkUrl, onProgress, onWait, signal }) {
        const id = await fileId(file);
        let { received } = await request(statusUrl, { id }, {}, { signal, onWait });
        onProgress(received);
        while (received < file.size) {
            ({ received } = await request(chunkUrl, { id, offset: received },
                { method: 'POST', body: file.slice(received, received + PIECE) }, { signal, onWait }));
            onProgress(received);
            await wait(REST, signal);
        }
        return id;
    }

    // Küçük dosyalı normal formlar: <form data-upload-form>
    async function submitSmall(form) {
        const button = form.querySelector('[type="submit"]');
        button.disabled = true;
        try {
            const response = await send(form.action, new FormData(form));
            if (response.status === 413) throw new Refused(T('Dosya izin verilenden büyük.', 'The file is too large.'));
            if (!response.ok) throw new Error(String(response.status));
            location.assign((await response.json()).redirect);
        } catch (error) {
            NightsApp.notify(error instanceof Refused ? error.message : T('Yüklenemedi. Dosya çok büyük olabilir ya da bağlantı koptu.', 'Upload failed. The file may be too large or the connection dropped.'), true);
            button.disabled = false;
        }
    }

    // Büyük dosyalı formlar: dosya önce parça parça gider, form yalnızca kimliğini taşır
    async function submitLarge(form, input, file) {
        const button = form.querySelector('[type="submit"]');
        const stop = new AbortController();
        const view = panel(file, () => stop.abort());
        button.disabled = input.disabled = true;
        try {
            form.querySelector(input.dataset.uploadId).value = await chunked(file, {
                statusUrl: input.dataset.status, chunkUrl: input.dataset.chunk, signal: stop.signal, onProgress: view.move, onWait: view.wait
            });
            view.working(T('Dosya sunucuda. Kuruluyor, birkaç dakika sürebilir…', 'The file is on the server. Installing, this may take a few minutes…'));
            form.submit();
        } catch (error) {
            view.close();
            button.disabled = input.disabled = false;
            NightsApp.notify(error instanceof Cancelled
                ? T('Yükleme durdu. Yeniden kaydedersen kaldığı yerden sürer.', 'Upload stopped. Save again to resume.')
                : error instanceof Refused ? error.message : T('Dosya okunamadı.', 'The file could not be read.'), true);
        }
    }

    document.addEventListener('submit', (e) => {
        const form = e.target;
        if (e.defaultPrevented || !(form instanceof HTMLFormElement)) return;
        const input = [...form.querySelectorAll('input[type="file"]')].find((x) => x.files.length);
        if (!input) return;
        const file = input.files[0];
        const isLarge = Boolean(input.dataset.chunk);
        if (!isLarge && !form.hasAttribute('data-upload-form')) return;
        e.preventDefault();

        const max = Number(input.dataset.maxMb);
        if (!file.size || file.size > max * 1024 * 1024) {
            NightsApp.notify(T(`Dosya boş olamaz, en fazla ${max} MB olabilir.`, `The file cannot be empty and can be at most ${max} MB.`), true);
        } else if (isLarge && !file.name.toLowerCase().endsWith(input.accept)) {
            NightsApp.notify(T(`Yalnızca ${input.accept} dosyası yüklenebilir.`, `Only ${input.accept} files can be uploaded.`), true);
        } else if (isLarge) {
            submitLarge(form, input, file);
        } else {
            submitSmall(form);
        }
    });

    // Geri tuşuyla dönülen sayfada eski kutu ve kilitli düğme kalmasın
    addEventListener('pageshow', (e) => { if (e.persisted && document.querySelector('.upload-box')) location.reload(); });

    return { send, chunked, request, meter, percentText, Refused, Cancelled };
})();
