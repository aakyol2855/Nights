/**
 * DİVAN - Admin Site Ayarları & Canlı Arka Plan/Logo Önizleme Modülü
 * Sıfır Inline Script | CSP Uyumlu
 */
document.addEventListener('DOMContentLoaded', () => {
    let previewTheme = 'dark';

    const imgSection = document.getElementById('bgImageSection');
    const colorSection = document.getElementById('bgColorSection');
    const darkBgInput = document.getElementById('darkBgInput');
    const lightBgInput = document.getElementById('lightBgInput');
    const blurRangeInput = document.getElementById('blurRangeInput');
    const opacityRangeInput = document.getElementById('opacityRangeInput');
    const blurValueDisplay = document.getElementById('blurValueDisplay');
    const opacityValueDisplay = document.getElementById('opacityValueDisplay');
    const previewThemeIndicator = document.getElementById('previewThemeIndicator');
    const previewThemeToggleBtn = document.getElementById('previewThemeToggleBtn');
    const demoBgLayer = document.getElementById('demoBgLayer');
    const demoVignetteLayer = document.getElementById('demoVignetteLayer');
    const customLogoUrlInput = document.getElementById('customLogoUrlInput');
    const resetLogoBtn = document.getElementById('resetLogoBtn');

    const updateLivePreview = () => {
        const blurVal = blurRangeInput ? (blurRangeInput.value || 0) : 0;
        const opacityVal = (opacityRangeInput ? opacityRangeInput.value : 75) / 100;
        const darkImg = (darkBgInput ? darkBgInput.value.trim() : '') || '/images/brand/hero-bg.webp';
        const lightImg = (lightBgInput ? lightBgInput.value.trim() : '') || darkImg;
        const activeImg = previewTheme === 'dark' ? darkImg : lightImg;

        if (demoBgLayer) {
            demoBgLayer.style.backgroundImage = `url('${activeImg.replace(/'/g, '%27')}')`;
            demoBgLayer.style.opacity = String(opacityVal);

            if (previewTheme === 'dark') {
                const brightness = (0.20 + opacityVal * 0.70).toFixed(2);
                demoBgLayer.style.filter = `blur(${blurVal}px) brightness(${brightness}) saturate(1.1)`;
            } else {
                demoBgLayer.style.filter = `blur(${blurVal}px) brightness(0.96) saturate(0.85)`;
            }
        }

        if (demoVignetteLayer) {
            const maskStrength = Math.max(0.1, 1.35 - opacityVal * 0.7).toFixed(2);
            demoVignetteLayer.style.opacity = maskStrength;
            demoVignetteLayer.style.background = previewTheme === 'dark'
                ? 'radial-gradient(circle at 50% 15%, rgba(14, 22, 34, 0.25) 0%, rgba(8, 13, 20, 0.78) 65%, #06090E 100%)'
                : 'radial-gradient(circle at 50% 15%, rgba(250, 247, 240, 0.45) 0%, rgba(245, 241, 232, 0.85) 65%, #EDE7D8 100%)';
        }
    };

    const toggleBgMode = (mode) => {
        if (!imgSection || !colorSection) return;
        if (mode === 'color') {
            imgSection.style.display = 'none';
            colorSection.style.display = 'block';
        } else {
            imgSection.style.display = 'block';
            colorSection.style.display = 'none';
            updateLivePreview();
        }
    };

    const selectLogo = (url) => {
        if (customLogoUrlInput) customLogoUrlInput.value = url;
        document.querySelectorAll('.logo-select-card').forEach((card) => {
            const radio = card.querySelector('input[type="radio"]');
            const isMatch = radio && radio.value === url;
            if (radio) radio.checked = !!isMatch;
            card.classList.toggle('selected', !!isMatch);
            card.style.borderColor = isMatch ? 'var(--gold-bright)' : 'var(--gold-border)';
            card.style.boxShadow = isMatch ? '0 0 12px var(--gold-glow)' : 'none';
        });
    };

    document.querySelectorAll('input[name="BackgroundMode"]').forEach((radio) => {
        radio.addEventListener('change', () => toggleBgMode(radio.value));
    });

    document.querySelectorAll('.bg-select-card[data-bg-url]').forEach((card) => {
        card.addEventListener('click', () => {
            const url = card.dataset.bgUrl || '';
            if (darkBgInput) darkBgInput.value = url;
            document.querySelectorAll('.bg-select-card').forEach((c) => {
                c.classList.remove('selected');
                c.style.borderColor = 'var(--gold-border)';
                c.style.boxShadow = 'none';
            });
            card.classList.add('selected');
            card.style.borderColor = 'var(--gold-bright)';
            card.style.boxShadow = '0 0 12px var(--gold-glow)';
            updateLivePreview();
        });
    });

    if (darkBgInput) darkBgInput.addEventListener('input', updateLivePreview);
    if (lightBgInput) lightBgInput.addEventListener('input', updateLivePreview);

    if (blurRangeInput) {
        blurRangeInput.addEventListener('input', () => {
            if (blurValueDisplay) blurValueDisplay.textContent = `${blurRangeInput.value} px`;
            updateLivePreview();
        });
    }

    if (opacityRangeInput) {
        opacityRangeInput.addEventListener('input', () => {
            if (opacityValueDisplay) opacityValueDisplay.textContent = `%${opacityRangeInput.value}`;
            updateLivePreview();
        });
    }

    if (previewThemeToggleBtn) {
        previewThemeToggleBtn.addEventListener('click', () => {
            previewTheme = previewTheme === 'dark' ? 'light' : 'dark';
            if (previewThemeIndicator) {
                previewThemeIndicator.textContent = previewTheme === 'dark'
                    ? 'Karanlık Mod Görünümü'
                    : 'Aydınlık Mod Görünümü';
            }
            updateLivePreview();
        });
    }

    document.querySelectorAll('input[name="logoSelectionRadio"]').forEach((radio) => {
        radio.addEventListener('change', () => selectLogo(radio.value));
    });

    if (resetLogoBtn) {
        resetLogoBtn.addEventListener('click', () => selectLogo(''));
    }

    const bindColorSync = (pickerId, textId) => {
        const picker = document.getElementById(pickerId);
        const text = document.getElementById(textId);
        if (!picker || !text) return;
        picker.addEventListener('change', () => { text.value = picker.value; });
        text.addEventListener('input', () => {
            if (/^#[0-9a-fA-F]{6}$/.test(text.value.trim())) {
                picker.value = text.value.trim();
            }
        });
    };
    bindColorSync('darkColorPicker', 'darkColorText');
    bindColorSync('lightColorPicker', 'lightColorText');

    document.querySelectorAll('.selected').forEach((el) => {
        el.style.borderColor = 'var(--gold-bright)';
        el.style.boxShadow = '0 0 12px var(--gold-glow)';
    });

    updateLivePreview();
});
