/**
 * DİVAN OYUNHANE - Ana Vitrin & Genel Top Tier List Etkileşim Modülü
 * Sıfır Inline Script | XSS Korumalı DOM Oluşturucu
 */

document.addEventListener('DOMContentLoaded', () => {
    const refreshBtn = document.getElementById('refreshTopTierBtn');
    const container = document.getElementById('globalTopTierContainer');
    if (!refreshBtn || !container) return;

    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const L = isEn ? {
        empty: 'No players ranked yet. Complete the first game to claim the top spot!',
        player: 'Player', guest: 'Guest', rankTitle: 'Title: ', rankedSuffix: ' Ranked Games', tierPts: 'Tier Points'
    } : {
        empty: 'Henüz sıralamaya giren bir oyuncu bulunmuyor. İlk oyunu tamamlayarak zirvenin ilk sahibi olun!',
        player: 'Oyuncu', guest: 'Misafir', rankTitle: 'Ünvan: ', rankedSuffix: ' Oyun Derecesi', tierPts: 'Tier Puanı'
    };

    const renderGlobalTier = (entries) => {
        container.textContent = '';

        if (!Array.isArray(entries) || entries.length === 0) {
            const empty = document.createElement('div');
            empty.style.cssText = 'padding: 2rem 1rem; text-align: center; color: var(--text-muted); font-size: 0.9rem;';
            empty.textContent = L.empty;
            container.appendChild(empty);
            return;
        }

        entries.forEach((entry) => {
            const rankVal = entry.rank ?? 0;
            const displayName = entry.displayName || entry.playerDisplayName || L.player;
            const isGuest = Boolean(entry.isGuest ?? entry.isGuestSession);
            const levelTitle = entry.level || entry.tierTitle || 'Ehliyetli';
            const gamesPlayed = entry.gamesPlayed ?? entry.gamesRankedCount ?? 0;
            const scoreVal = entry.score ?? entry.totalTierPoints ?? 0;

            const row = document.createElement('div');
            row.className = 'tier-row';
            if (rankVal === 1) row.classList.add('is-top-1');
            else if (rankVal === 2) row.classList.add('is-top-2');
            else if (rankVal === 3) row.classList.add('is-top-3');
            if (entry.isCurrentUser) row.classList.add('is-current-player');

            const badge = document.createElement('span');
            badge.className = 'tier-rank-badge';
            badge.textContent = String(rankVal);

            const meta = document.createElement('div');
            meta.className = 'tier-player-meta';

            const nameRow = document.createElement('div');
            nameRow.className = 'tier-player-name';
            const nameSpan = document.createElement('span');
            nameSpan.textContent = displayName;
            nameRow.appendChild(nameSpan);

            if (isGuest) {
                const guestPill = document.createElement('span');
                guestPill.className = 'guest-pill';
                guestPill.textContent = L.guest;
                nameRow.appendChild(guestPill);
            }

            const subRow = document.createElement('div');
            subRow.className = 'tier-player-sub';
            subRow.appendChild(document.createTextNode(L.rankTitle));
            const titleStrong = document.createElement('strong');
            titleStrong.style.color = 'var(--gold-bright)';
            titleStrong.textContent = levelTitle;
            subRow.appendChild(titleStrong);
            subRow.appendChild(document.createTextNode(` • ${gamesPlayed}${L.rankedSuffix}`));

            meta.appendChild(nameRow);
            meta.appendChild(subRow);

            const ptsBox = document.createElement('div');
            ptsBox.className = 'tier-points-box';
            const ptsVal = document.createElement('div');
            ptsVal.className = 'tier-points-val';
            ptsVal.textContent = String(scoreVal);
            const ptsLbl = document.createElement('div');
            ptsLbl.className = 'tier-points-lbl';
            ptsLbl.textContent = L.tierPts;
            ptsBox.appendChild(ptsVal);
            ptsBox.appendChild(ptsLbl);

            row.appendChild(badge);
            row.appendChild(meta);
            row.appendChild(ptsBox);
            container.appendChild(row);
        });
    };

    refreshBtn.addEventListener('click', async () => {
        refreshBtn.disabled = true;
        try {
            const resp = await fetch('/api/games/top-tier', {
                method: 'GET',
                headers: { 'Accept': 'application/json' }
            });
            if (resp.ok) {
                const data = await resp.json();
                if (data.success) {
                    renderGlobalTier(data.entries);
                }
            }
        } finally {
            refreshBtn.disabled = false;
        }
    });
});
