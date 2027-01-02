// Oyunun çevresindeki sayfa: derlemeyi yükler, telefonu yan çevirmeyi hatırlatır.
(() => {
  const params = new URLSearchParams(location.search);
  const turkish = (params.get('dil') || navigator.language || '').startsWith('tr');
  document.documentElement.lang = turkish ? 'tr' : 'en';
  const text = turkish
    ? {
        loading: 'Yükleniyor...',
        failed: 'Oyun yüklenemedi. Bağlantını kontrol edip sayfayı yenile.',
        graphics: 'Tarayıcında WebGL kapalı ya da desteklenmiyor; oyun bunsuz çizilemiyor.',
        turn: 'Runeward yatay ekranda oynanır. Telefonunu yan çevir.',
        skip: 'Böyle devam et',
      }
    : {
        loading: 'Loading...',
        failed: 'The game could not be loaded. Check your connection and refresh the page.',
        graphics: 'WebGL is turned off or not supported in your browser, and the game cannot be drawn without it.',
        turn: 'Runeward is played in landscape. Turn your phone sideways.',
        skip: 'Continue like this',
      };

  const loading = document.getElementById('loading');
  loading.textContent = text.loading;
  const script = document.createElement('script');
  script.src = `${document.documentElement.dataset.build}/app.js`;
  script.onload = () => {
    loading.textContent = '';
    window.main();
  };
  script.onerror = () => {
    loading.textContent = text.failed;
  };
  const probe = document.createElement('canvas').getContext('webgl');
  if (probe) {
    probe.getExtension('WEBGL_lose_context')?.loseContext();
    document.head.append(script);
  } else {
    loading.textContent = text.graphics;
  }

  const turn = document.getElementById('turn');
  const portrait = matchMedia('(orientation: portrait) and (max-width: 767px)');
  let skipped = false;
  const update = () => {
    turn.hidden = skipped || !portrait.matches;
  };
  document.getElementById('turn-text').textContent = text.turn;
  const skip = document.getElementById('turn-skip');
  skip.textContent = text.skip;
  skip.addEventListener('click', () => {
    skipped = true;
    update();
  });
  portrait.addEventListener('change', update);
  update();
  addEventListener('contextmenu', (e) => e.preventDefault());
})();

// Sayfa kapanırken gelen son görünürlük olayı, kapanmış oyuna ulaşıp hata vermesin
window.addEventListener('pagehide', () => {
    document.addEventListener('visibilitychange', (e) => e.stopImmediatePropagation(), { capture: true, once: true });
});
