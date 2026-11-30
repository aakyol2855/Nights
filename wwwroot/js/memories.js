/**
 * Nights - Anılar Modülü (Memories Module)
 * Dosya yükleme pop-up modalı, Konum/Tarih metadata, Zaman Çizelgesi / Izgara görünüm geçişi,
 * ve Tıklanabilir Büyük Görsel (Lightbox) İnceleme Sistemi
 */
document.addEventListener('DOMContentLoaded', () => {
    // 1. Zaman Çizelgesi (Timeline) <-> Izgara (Grid) Görünüm Geçişi
    const timelineView = document.getElementById('memoriesTimelineView');
    const gridView = document.getElementById('memoriesGridView');
    const viewButtons = document.querySelectorAll('[data-memory-view]');

    const applyView = (mode) => {
        if (!timelineView || !gridView) return;
        const isGrid = mode === 'grid';
        timelineView.style.display = isGrid ? 'none' : 'flex';
        gridView.style.display = isGrid ? 'grid' : 'none';
        viewButtons.forEach((btn) => {
            const active = btn.dataset.memoryView === mode;
            btn.className = active ? 'btn-divan-primary' : 'btn-ottoman-outline';
        });
        try { localStorage.setItem('divan-memories-view', mode); } catch { /* ignore */ }
    };

    if (viewButtons.length > 0 && timelineView && gridView) {
        let savedMode = 'timeline';
        try { savedMode = localStorage.getItem('divan-memories-view') || 'timeline'; } catch { /* ignore */ }
        applyView(savedMode === 'grid' ? 'grid' : 'timeline');

        viewButtons.forEach((btn) => {
            btn.addEventListener('click', () => applyView(btn.dataset.memoryView || 'timeline'));
        });
    }

    // 2. Hatıra Yükleme Modalı Yönetimi
    const uploadModal = document.getElementById('memoryUploadModal');
    const openMemoryModalBtn = document.getElementById('openMemoryModalBtn');
    const openMemoryModalFromEmptyBtn = document.getElementById('openMemoryModalFromEmptyBtn');
    const closeMemoryModalBtn = document.getElementById('closeMemoryModalBtn');
    const cancelMemoryModalBtn = document.getElementById('cancelMemoryModalBtn');
    const memoryDescInput = document.getElementById('memoryDescInput');

    const openMemoryModal = () => {
        if (!uploadModal) return;
        uploadModal.classList.add('active');
        uploadModal.style.display = 'flex';
        document.body.style.overflow = 'hidden';

        if (memoryDescInput) {
            setTimeout(() => memoryDescInput.focus(), 150);
        }

        // Turnstile container kontrolü ve sıfırlama/render
        if (window.turnstile) {
            try {
                const turnstileWidget = document.getElementById('memoryTurnstileWidget');
                if (turnstileWidget && turnstileWidget.children.length === 0 && typeof window.turnstile.render === 'function') {
                    window.turnstile.render('#memoryTurnstileWidget', {
                        sitekey: turnstileWidget.dataset.sitekey,
                        theme: 'dark'
                    });
                } else if (typeof window.turnstile.reset === 'function') {
                    window.turnstile.reset();
                }
            } catch {
                /* ignore */
            }
        }
    };

    const closeMemoryModal = () => {
        if (!uploadModal) return;
        uploadModal.classList.remove('active');
        uploadModal.style.display = 'none';
        document.body.style.overflow = '';
    };

    if (openMemoryModalBtn) {
        openMemoryModalBtn.addEventListener('click', openMemoryModal);
    }
    if (openMemoryModalFromEmptyBtn) {
        openMemoryModalFromEmptyBtn.addEventListener('click', openMemoryModal);
    }
    if (closeMemoryModalBtn) {
        closeMemoryModalBtn.addEventListener('click', closeMemoryModal);
    }
    if (cancelMemoryModalBtn) {
        cancelMemoryModalBtn.addEventListener('click', closeMemoryModal);
    }
    if (uploadModal) {
        uploadModal.addEventListener('click', (e) => {
            if (e.target === uploadModal) {
                closeMemoryModal();
            }
        });
    }

    // URL hash kontrolü (#add veya #new varsa modalı aç)
    if (window.location.hash === '#add' || window.location.hash === '#new') {
        openMemoryModal();
    }

    // 3. Hatıra Görseli Büyüteç (Lightbox) Yönetimi
    const lightboxModal = document.getElementById('memoryLightboxModal');
    const lightboxImg = document.getElementById('lightboxImg');
    const lightboxDesc = document.getElementById('lightboxDesc');
    const lightboxLocation = document.getElementById('lightboxLocation');
    const lightboxDate = document.getElementById('lightboxDate');
    const closeLightboxBtn = document.getElementById('closeLightboxBtn');

    const openLightbox = (triggerEl) => {
        if (!lightboxModal || !triggerEl) return;

        const fullSrc = triggerEl.dataset.fullSrc || '';
        const desc = triggerEl.dataset.desc || '';
        const location = triggerEl.dataset.location || '';
        const date = triggerEl.dataset.date || '';

        if (lightboxImg) {
            lightboxImg.src = fullSrc;
            lightboxImg.alt = desc || 'Misafir Anısı';
        }
        if (lightboxDesc) {
            lightboxDesc.textContent = desc;
        }
        if (lightboxLocation) {
            if (location) {
                lightboxLocation.textContent = '📍 ' + location;
                lightboxLocation.style.display = 'inline-flex';
            } else {
                lightboxLocation.style.display = 'none';
            }
        }
        if (lightboxDate) {
            lightboxDate.textContent = '🗓 ' + date;
        }

        lightboxModal.classList.add('active');
        lightboxModal.style.display = 'flex';
        document.body.style.overflow = 'hidden';
    };

    const closeLightbox = () => {
        if (!lightboxModal) return;
        lightboxModal.classList.remove('active');
        lightboxModal.style.display = 'none';
        document.body.style.overflow = '';
        if (lightboxImg) {
            lightboxImg.src = '';
        }
    };

    document.querySelectorAll('[data-lightbox-trigger]').forEach((trigger) => {
        trigger.addEventListener('click', (e) => {
            e.preventDefault();
            openLightbox(trigger);
        });
    });

    if (closeLightboxBtn) {
        closeLightboxBtn.addEventListener('click', closeLightbox);
    }
    if (lightboxModal) {
        lightboxModal.addEventListener('click', (e) => {
            if (e.target === lightboxModal) {
                closeLightbox();
            }
        });
    }

    // Ortak ESC Tuşu Dinleyicisi
    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') {
            if (lightboxModal && lightboxModal.classList.contains('active')) {
                closeLightbox();
            } else if (uploadModal && uploadModal.classList.contains('active')) {
                closeMemoryModal();
            }
        }
    });

    // 4. Yeni Anı Yükleme Formu Gönderimi (AJAX + Turnstile)
    const memoryForm = document.getElementById('memoryUploadForm');
    if (!memoryForm) return;

    const fileInput = document.getElementById('memoryFileInput');
    const locationInput = document.getElementById('memoryLocationInput');
    const dateInput = document.getElementById('memoryDateInput');
    const submitBtn = document.getElementById('memorySubmitBtn');

    memoryForm.addEventListener('submit', async (e) => {
        e.preventDefault();

        if (!fileInput.files.length) {
            NightsApp.notify('Lütfen bir görsel seçiniz.', true);
            return;
        }

        const file = fileInput.files[0];
        if (file.size > 5 * 1024 * 1024) {
            NightsApp.notify('Görsel boyutu en fazla 5MB olabilir.', true);
            return;
        }

        const desc = memoryDescInput ? memoryDescInput.value.trim() : '';
        if (desc.length < 3) {
            NightsApp.notify('Lütfen anınız için en az 3 karakterlik bir açıklama yazınız.', true);
            return;
        }

        const turnstileInput = document.querySelector('[name="cf-turnstile-response"]');
        const turnstileToken = turnstileInput ? turnstileInput.value : '';

        const formData = new FormData();
        formData.append('Description', desc);
        if (locationInput && locationInput.value.trim()) {
            formData.append('Location', locationInput.value.trim());
        }
        if (dateInput && dateInput.value) {
            formData.append('MemoryDate', dateInput.value);
        }
        formData.append('File', file);
        formData.append('TurnstileToken', turnstileToken);
        formData.append('__RequestVerificationToken', NightsApp.getToken());

        const originalBtnText = submitBtn.innerHTML;
        submitBtn.disabled = true;
        submitBtn.innerHTML = '<span>İşleniyor &amp; Yükleniyor...</span>';

        try {
            const response = await fetch('/Memories/Submit', {
                method: 'POST',
                body: formData
            });

            if (response.status === 429) {
                NightsApp.notify('Çok fazla yükleme isteği gönderdiniz. Lütfen 1 dakika bekleyiniz.', true);
                return;
            }

            const data = await response.json();
            if (data.success) {
                NightsApp.notify(data.message, false);
                memoryForm.reset();
                if (window.turnstile) {
                    try { window.turnstile.reset(); } catch { /* ignore */ }
                }
                closeMemoryModal();
                setTimeout(() => window.location.reload(), 1200);
            } else {
                NightsApp.notify(data.message || 'Yükleme sırasında hata oluştu.', true);
            }
        } catch {
            NightsApp.notify('Bağlantı hatası veya dosya boyutu sınırı aşıldı.', true);
        } finally {
            submitBtn.disabled = false;
            submitBtn.innerHTML = originalBtnText;
        }
    });
});
