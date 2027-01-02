/**
 * Nights - Anılar Modülü (Memories Module)
 * Dosya yükleme pop-up modalı, Konum/Tarih metadata, Zaman Çizelgesi / Izgara görünüm geçişi,
 * ve Tıklanabilir Büyük Görsel (Lightbox) İnceleme Sistemi
 */
document.addEventListener('DOMContentLoaded', () => {
    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);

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
            lightboxImg.alt = desc || T('Misafir Anısı', 'Guest memory');
        }
        if (lightboxDesc) {
            lightboxDesc.textContent = desc;
        }
        if (lightboxLocation) {
            if (location) {
                lightboxLocation.textContent = '' + location;
                lightboxLocation.style.display = 'inline-flex';
            } else {
                lightboxLocation.style.display = 'none';
            }
        }
        if (lightboxDate) {
            lightboxDate.textContent = '' + date;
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
    const titleInput = document.getElementById('memoryTitleInput');
    const fileInput = document.getElementById('memoryFileInput');
    const locationInput = document.getElementById('memoryLocationInput');
    const dateInput = document.getElementById('memoryDateInput');
    const submitBtn = document.getElementById('memorySubmitBtn');

    if (memoryForm) {
        memoryForm.addEventListener('submit', async (e) => {
            e.preventDefault();

            if (!fileInput.files.length) {
                NightsApp.notify(T('Lütfen bir görsel seçiniz.', 'Please choose a picture.'), true);
                return;
            }

            const file = fileInput.files[0];
            if (file.size > 5 * 1024 * 1024) {
                NightsApp.notify(T('Görsel boyutu en fazla 5MB olabilir.', 'The picture can be at most 5 MB.'), true);
                return;
            }

            const desc = memoryDescInput ? memoryDescInput.value.trim() : '';
            if (desc.length < 3) {
                NightsApp.notify(T('Lütfen anınız için en az 3 karakterlik bir açıklama yazınız.', 'Please write a description of at least 3 characters.'), true);
                return;
            }

            const turnstileToken = window.DivanTurnstile
                ? window.DivanTurnstile.getToken(memoryForm)
                : (memoryForm.querySelector('[name="cf-turnstile-response"]')?.value || '');

            const formData = new FormData();
            if (titleInput && titleInput.value.trim()) {
                formData.append('Title', titleInput.value.trim());
            }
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
            submitBtn.innerHTML = `<span>${T('Yükleniyor...', 'Uploading...')}</span>`;

            try {
                const response = await DivanUpload.send('/Memories/Submit', formData);

                if (response.status === 429) {
                    NightsApp.notify(T('Çok fazla yükleme isteği gönderdiniz. Lütfen 1 dakika bekleyiniz.', 'Too many uploads. Please wait a minute.'), true);
                    return;
                }

                const data = await response.json();
                if (data.success) {
                    NightsApp.notify(data.message, false);
                    memoryForm.reset();
                    if (window.DivanTurnstile) window.DivanTurnstile.reset(memoryForm);
                    closeMemoryModal();
                    setTimeout(() => window.location.reload(), 1200);
                } else {
                    NightsApp.notify(data.message || T('Yükleme sırasında hata oluştu.', 'The upload failed.'), true);
                    if (window.DivanTurnstile) window.DivanTurnstile.reset(memoryForm);
                }
            } catch (error) {
                if (window.DivanTurnstile) window.DivanTurnstile.reset(memoryForm);
                NightsApp.notify(error instanceof DivanUpload.Cancelled ? error.message : T('Bağlantı hatası veya dosya boyutu sınırı aşıldı.', 'Connection error, or the file is too large.'), true);
            } finally {
                submitBtn.disabled = false;
                submitBtn.innerHTML = originalBtnText;
            }
        });
    }

    // 5. Kullanıcının Kendi Anısını Düzenlemesi ve Silmesi (IDOR Korumalı)
    const userEditModal = document.getElementById('memoryUserEditModal');
    const userEditForm = document.getElementById('memoryUserEditForm');
    const closeUserEditBtn = document.getElementById('closeUserEditMemoryBtn');
    const cancelUserEditBtn = document.getElementById('cancelUserEditMemoryBtn');

    const closeUserEditModal = () => {
        if (!userEditModal) return;
        userEditModal.classList.remove('active');
        userEditModal.style.display = 'none';
        document.body.style.overflow = '';
    };

    if (closeUserEditBtn) closeUserEditBtn.addEventListener('click', closeUserEditModal);
    if (cancelUserEditBtn) cancelUserEditBtn.addEventListener('click', closeUserEditModal);
    if (userEditModal) {
        userEditModal.addEventListener('click', (e) => {
            if (e.target === userEditModal) closeUserEditModal();
        });
    }

    document.querySelectorAll('[data-user-memory-edit]').forEach((btn) => {
        btn.addEventListener('click', () => {
            if (!userEditModal) return;
            document.getElementById('userEditMemoryId').value = btn.dataset.id || '';
            document.getElementById('userEditMemoryTitle').value = btn.dataset.title || '';
            document.getElementById('userEditMemoryDesc').value = btn.dataset.description || '';
            document.getElementById('userEditMemoryLocation').value = btn.dataset.location || '';
            document.getElementById('userEditMemoryDate').value = btn.dataset.date || '';
            const editFile = document.getElementById('userEditMemoryFile');
            if (editFile) editFile.value = '';
            userEditModal.classList.add('active');
            userEditModal.style.display = 'flex';
            document.body.style.overflow = 'hidden';
        });
    });

    if (userEditForm) {
        userEditForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const saveBtn = document.getElementById('saveUserEditMemoryBtn');
            const editFile = document.getElementById('userEditMemoryFile');
            if (editFile && editFile.files.length > 0 && editFile.files[0].size > 5 * 1024 * 1024) {
                NightsApp.notify(T('Görsel boyutu en fazla 5MB olabilir.', 'The picture can be at most 5 MB.'), true);
                return;
            }

            const fd = new FormData();
            fd.append('Id', document.getElementById('userEditMemoryId').value);
            fd.append('Title', document.getElementById('userEditMemoryTitle').value.trim());
            fd.append('Description', document.getElementById('userEditMemoryDesc').value.trim());
            fd.append('Location', document.getElementById('userEditMemoryLocation').value.trim());
            const dVal = document.getElementById('userEditMemoryDate').value;
            if (dVal) fd.append('MemoryDate', dVal);
            if (editFile && editFile.files.length > 0) {
                fd.append('File', editFile.files[0]);
            }
            fd.append('__RequestVerificationToken', NightsApp.getToken());

            saveBtn.disabled = true;
            try {
                const resp = await DivanUpload.send('/Memories/EditOwn', fd);
                const res = await resp.json();
                NightsApp.notify(res.message || T('İşlem tamamlandı.', 'Done.'), !res.success);
                if (res.success) {
                    closeUserEditModal();
                    setTimeout(() => window.location.reload(), 900);
                } else {
                    saveBtn.disabled = false;
                }
            } catch (error) {
                NightsApp.notify(error instanceof DivanUpload.Cancelled ? error.message : T('Güncelleme sırasında hata oluştu.', 'Could not update.'), true);
                saveBtn.disabled = false;
            }
        });
    }

    document.querySelectorAll('[data-user-memory-delete]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const id = btn.dataset.id;
            if (!confirm(T('Bu anınızı silmek istediğinize emin misiniz?', 'Delete this memory?'))) return;

            const fd = new FormData();
            fd.append('id', id);
            fd.append('__RequestVerificationToken', NightsApp.getToken());
            btn.disabled = true;

            try {
                const resp = await fetch('/Memories/DeleteOwn', { method: 'POST', body: fd });
                const res = await resp.json();
                NightsApp.notify(res.message || T('İşlem tamamlandı.', 'Done.'), !res.success);
                if (res.success) {
                    document.querySelectorAll(`[data-memory-card="${id}"]`).forEach((card) => card.remove());
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify(T('Silme sırasında hata oluştu.', 'Could not delete.'), true);
                btn.disabled = false;
            }
        });
    });

    // 6. Anı Yorumları (Ekleme & Silme — XSS Güvenli DOM Oluşturma)
    const updateCommentCounts = (memoryId, delta) => {
        document.querySelectorAll(`[data-comment-count="${memoryId}"]`).forEach((el) => {
            const cur = parseInt(el.textContent || '0', 10) || 0;
            el.textContent = String(Math.max(0, cur + delta));
        });
    };

    const bindCommentDelete = (btn) => {
        btn.addEventListener('click', async () => {
            const commentId = btn.dataset.id;
            const memoryId = btn.dataset.memoryId;
            if (!confirm(T('Bu yorumu silmek istediğinize emin misiniz?', 'Delete this comment?'))) return;

            const fd = new FormData();
            fd.append('id', commentId);
            fd.append('__RequestVerificationToken', NightsApp.getToken());
            btn.disabled = true;

            try {
                const resp = await fetch('/Memories/DeleteComment', { method: 'POST', body: fd });
                const res = await resp.json();
                NightsApp.notify(res.message || T('İşlem tamamlandı.', 'Done.'), !res.success);
                if (res.success) {
                    document.querySelectorAll(`[data-comment-item="${commentId}"]`).forEach((el) => el.remove());
                    if (memoryId) updateCommentCounts(memoryId, -1);
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify(T('Yorum silinirken hata oluştu.', 'Could not delete the comment.'), true);
                btn.disabled = false;
            }
        });
    };

    document.querySelectorAll('[data-comment-delete]').forEach(bindCommentDelete);

    const createCommentNode = (comment) => {
        const wrap = document.createElement('div');
        wrap.dataset.commentItem = String(comment.id);
        wrap.style.cssText = 'display: flex; justify-content: space-between; align-items: flex-start; gap: 0.45rem; font-size: 0.8rem; background: rgba(0, 0, 0, 0.22); padding: 0.4rem 0.55rem; border-radius: 4px;';

        const leftRow = document.createElement('div');
        leftRow.style.cssText = 'display: flex; align-items: flex-start; gap: 0.45rem; min-width: 0; flex: 1;';

        const avSpan = document.createElement('span');
        avSpan.style.cssText = 'width: 24px; height: 24px; border-radius: 50%; overflow: hidden; display: inline-flex; align-items: center; justify-content: center; font-size: 0.68rem; font-weight: 700; color: #fff; background: linear-gradient(135deg,#1e3a5f,#0f172a); border: 1px solid var(--gold-border); flex-shrink: 0;';
        if (comment.avatarImagePath) {
            const img = document.createElement('img');
            img.src = comment.avatarImagePath;
            img.alt = comment.authorName || '';
            img.width = 24;
            img.height = 24;
            img.decoding = 'async';
            img.style.cssText = 'width:100%; height:100%; object-fit:cover; border-radius:50%; display:block;';
            avSpan.appendChild(img);
        } else {
            avSpan.textContent = comment.initialLetter || (comment.authorName ? comment.authorName.trim().charAt(0).toUpperCase() : '?');
        }

        const body = document.createElement('div');
        body.style.cssText = 'min-width: 0; flex: 1;';
        const strong = document.createElement('strong');
        strong.style.color = 'var(--gold-primary)';
        strong.textContent = comment.authorName;

        const timeSpan = document.createElement('span');
        timeSpan.style.cssText = 'color: var(--text-muted); font-size: 0.7rem;';
        timeSpan.textContent = ' • ' + comment.createdAt;

        const textDiv = document.createElement('div');
        textDiv.style.cssText = 'color: var(--text-main); margin-top: 0.15rem; word-break: break-word;';
        textDiv.textContent = comment.content;

        body.appendChild(strong);
        body.appendChild(timeSpan);
        body.appendChild(textDiv);

        leftRow.appendChild(avSpan);
        leftRow.appendChild(body);

        const delBtn = document.createElement('button');
        delBtn.type = 'button';
        delBtn.className = 'btn-ottoman-outline';
        delBtn.dataset.commentDelete = '';
        delBtn.dataset.id = String(comment.id);
        delBtn.dataset.memoryId = String(comment.memoryId);
        delBtn.style.cssText = 'min-height: 22px; padding: 0.1rem 0.4rem; font-size: 0.68rem; border-color: var(--danger-rose); color: var(--danger-rose) !important; cursor: pointer;';
        delBtn.setAttribute('aria-label', T('Yorumu Sil', 'Delete comment'));
        delBtn.textContent = '✕';
        bindCommentDelete(delBtn);

        wrap.appendChild(leftRow);
        wrap.appendChild(delBtn);
        return wrap;
    };

    document.querySelectorAll('[data-memory-comment-form]').forEach((form) => {
        form.addEventListener('submit', async (e) => {
            e.preventDefault();
            const memoryId = form.dataset.memoryId;
            const input = form.querySelector('input[name="content"]');
            const btn = form.querySelector('button[type="submit"]');
            const content = input ? input.value.trim() : '';
            if (content.length < 2) {
                NightsApp.notify(T('Yorum en az 2 karakter olmalıdır.', 'A comment needs at least 2 characters.'), true);
                return;
            }

            const commentTurnstileToken = window.DivanTurnstile
                ? window.DivanTurnstile.getToken(form)
                : (form.querySelector('[name="cf-turnstile-response"]')?.value || '');

            const fd = new FormData();
            fd.append('MemoryId', memoryId);
            fd.append('Content', content);
            fd.append('cf-turnstile-response', commentTurnstileToken);
            fd.append('__RequestVerificationToken', NightsApp.getToken());

            if (btn) btn.disabled = true;
            try {
                const resp = await fetch('/Memories/AddComment', { method: 'POST', body: fd });
                const res = await resp.json();
                NightsApp.notify(res.message || T('İşlem tamamlandı.', 'Done.'), !res.success);
                if (res.success && res.comment) {
                    if (input) input.value = '';
                    document.querySelectorAll(`[data-comment-list="${memoryId}"]`).forEach((listEl) => {
                        listEl.appendChild(createCommentNode(res.comment));
                    });
                    updateCommentCounts(memoryId, 1);
                }
            } catch {
                NightsApp.notify(T('Yorum gönderilirken hata oluştu.', 'Could not send the comment.'), true);
            } finally {
                if (window.DivanTurnstile) window.DivanTurnstile.reset(form);
                if (btn) btn.disabled = false;
            }
        });
    });
});
