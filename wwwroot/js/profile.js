(() => {
    'use strict';

    const buttons = document.querySelectorAll('.avatar-choice-btn');
    const hiddenInput = document.getElementById('avatarKeyInput');
    const preview = document.getElementById('profileAvatarPreview');
    const labelEl = document.getElementById('selectedAvatarLabel');

    if (!buttons.length || !hiddenInput) return;

    buttons.forEach((btn) => {
        btn.addEventListener('click', () => {
            const key = btn.getAttribute('data-avatar-key') || 'avatar-seyyah';
            const label = btn.getAttribute('data-avatar-label') || 'Seyyah';
            const icon = btn.getAttribute('data-avatar-icon') || '🧭';
            const bg = btn.getAttribute('data-avatar-bg') || 'linear-gradient(135deg,#1e3a5f,#0f172a)';

            hiddenInput.value = key;
            if (labelEl) labelEl.textContent = label;
            if (preview) {
                preview.style.background = bg;
                const emojiSpan = preview.querySelector('.avatar-preview-emoji');
                if (emojiSpan) emojiSpan.textContent = icon;
            }

            buttons.forEach((other) => {
                const active = other === btn;
                other.classList.toggle('is-selected', active);
                other.style.borderColor = active ? 'var(--gold-bright)' : 'rgba(255,255,255,0.12)';
                other.style.background = active ? 'rgba(212,175,55,0.16)' : 'rgba(255,255,255,0.03)';
            });
        });
    });
})();
