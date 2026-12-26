/**
 * Hesabım sayfasının sekmeleri. Adresin # kısmı bir bölümü ya da bölümün içindeki bir öğeyi
 * gösterebilir (örneğin #minare-mystica, Oyunlar sekmesini açar).
 */
(() => {
    'use strict';
    const panels = [...document.querySelectorAll('.pf-panel-tab')];
    const links = [...document.querySelectorAll('.pf-tabs a')];
    if (!panels.length) return;

    const open = (scroll) => {
        const id = decodeURIComponent(location.hash.slice(1));
        const target = id ? document.getElementById(id) : null;
        const panel = target?.closest('.pf-panel-tab') || panels[0];
        panels.forEach((p) => p.classList.toggle('is-active', p === panel));
        links.forEach((a) => {
            const on = a.hash === `#${panel.id}`;
            a.classList.toggle('is-active', on);
            if (on) a.setAttribute('aria-current', 'true');
            else a.removeAttribute('aria-current');
        });
        if (scroll && target) {
            const inner = target !== panel;
            (inner ? target : document.querySelector('.pf-tabs')).scrollIntoView({ block: 'start' });
        }
    };

    window.addEventListener('hashchange', () => open(true));
    links.forEach((a) => a.addEventListener('click', (e) => {
        // Sekme değişirken sayfa yerinden oynamasın
        e.preventDefault();
        history.pushState(null, '', a.hash);
        open(false);
    }));
    window.addEventListener('popstate', () => open(false));
    open(Boolean(location.hash));
})();
