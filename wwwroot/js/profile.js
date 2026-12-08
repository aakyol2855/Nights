(() => {
    'use strict';

    // 1. Profil Düzenle & Şifre Değiştir Modal Yönetimi
    const openModal = (id) => {
        const el = document.getElementById(id);
        if (el) el.classList.add('active');
    };
    const closeModal = (id) => {
        const el = document.getElementById(id);
        if (el) el.classList.remove('active');
    };

    document.getElementById('openEditProfileModalBtn')?.addEventListener('click', () => openModal('editProfileModal'));
    document.getElementById('openChangePassModalBtn')?.addEventListener('click', () => openModal('changePassModal'));

    document.querySelectorAll('[data-close-profile-modal]').forEach((btn) => {
        btn.addEventListener('click', () => {
            const targetId = btn.getAttribute('data-close-profile-modal');
            if (targetId) closeModal(targetId);
        });
    });

    ['editProfileModal', 'changePassModal'].forEach((id) => {
        const backdrop = document.getElementById(id);
        backdrop?.addEventListener('click', (e) => {
            if (e.target === backdrop) closeModal(id);
        });
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') {
            closeModal('editProfileModal');
            closeModal('changePassModal');
        }
    });

    // 2. Karakter Avatarı Seçici
    const buttons = document.querySelectorAll('.avatar-choice-btn');
    const hiddenInput = document.getElementById('avatarKeyInput');
    const preview = document.getElementById('profileAvatarPreview');
    const labelEl = document.getElementById('selectedAvatarLabel');

    if (!buttons.length || !hiddenInput) return;

    buttons.forEach((btn) => {
        btn.addEventListener('click', () => {
            const key = btn.getAttribute('data-avatar-key') || 'seyyah';
            const label = btn.getAttribute('data-avatar-label') || 'Seyyah';
            const icon = btn.getAttribute('data-avatar-icon') || '🧭';
            const bg = btn.getAttribute('data-avatar-bg') || 'linear-gradient(135deg,#1e3a5f,#0f172a)';
            const image = btn.getAttribute('data-avatar-image') || '/images/avatars/' + key + '.webp';

            hiddenInput.value = key;
            if (labelEl) labelEl.textContent = label;
            if (preview) {
                preview.style.background = bg;
                const imgEl = preview.querySelector('.avatar-preview-img');
                if (imgEl) {
                    imgEl.src = image;
                    imgEl.alt = label;
                }
            }

            buttons.forEach((other) => {
                other.classList.toggle('is-selected', other === btn);
            });
        });
    });
})();
