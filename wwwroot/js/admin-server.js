// Sunucu sayfasını açık ve görünür olduğu sürece 5 saniyede bir yeniler.
(() => {
    const box = document.getElementById('serverStatus');
    const error = document.getElementById('serverStatusError');
    if (!box) return;

    let busy = false;
    const refresh = async () => {
        if (busy || document.hidden) return;
        busy = true;
        try {
            const response = await fetch(box.dataset.url, { cache: 'no-store', signal: AbortSignal.timeout(10000) });
            // Oturum bittiyse giriş sayfasına yönlenir; onu kutunun içine basma
            if (!response.ok || response.redirected) throw new Error();
            box.innerHTML = await response.text();
            error.hidden = true;
        } catch {
            error.hidden = false;
        } finally {
            busy = false;
        }
    };

    setInterval(refresh, 5000);
    document.addEventListener('visibilitychange', refresh);
})();
