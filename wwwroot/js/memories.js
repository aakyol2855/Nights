/**
 * Nights - Anılar Modülü (Memories Module)
 * Dosya yükleme, Konum/Tarih metadata, Zaman Çizelgesi / Izgara görünüm geçişi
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

    // 2. Yeni Anı Yükleme Formu (Turnstile + Konum + Tarih)
    const memoryForm = document.getElementById('memoryUploadForm');
    if (!memoryForm) return;

    const fileInput = document.getElementById('memoryFileInput');
    const descInput = document.getElementById('memoryDescInput');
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

        const desc = descInput.value.trim();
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
