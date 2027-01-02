/**
 * Nights - Özel Not Defteri Modülü
 * Gerçek zamanlı kelime sayacı, not ekleme, düzenleme ve silme
 */
document.addEventListener('DOMContentLoaded', () => {
    const isEn = (document.documentElement.lang || '').toLowerCase().startsWith('en');
    const T = (tr, en) => (isEn ? en : tr);

    const countWords = (text) => {
        if (!text || !text.trim()) return 0;
        return text.trim().split(/\s+/).length;
    };

    // 1. Yeni Not Modalı Yönetimi
    const createModal = document.getElementById('noteCreateModal');
    const openCreateNoteModalBtn = document.getElementById('openCreateNoteModalBtn');
    const openCreateNoteFromEmptyBtn = document.getElementById('openCreateNoteFromEmptyBtn');
    const closeCreateModalBtn = document.getElementById('closeCreateModalBtn');
    const cancelCreateModalBtn = document.getElementById('cancelCreateModalBtn');
    const noteTitleInput = document.getElementById('noteTitle');

    const openCreateModal = () => {
        if (!createModal) return;
        createModal.classList.add('active');
        createModal.style.display = 'flex';
        document.body.style.overflow = 'hidden';
        if (noteTitleInput) {
            setTimeout(() => noteTitleInput.focus(), 150);
        }
    };

    const closeCreateModal = () => {
        if (!createModal) return;
        createModal.classList.remove('active');
        createModal.style.display = 'none';
        document.body.style.overflow = '';
    };

    if (openCreateNoteModalBtn) {
        openCreateNoteModalBtn.addEventListener('click', openCreateModal);
    }
    if (openCreateNoteFromEmptyBtn) {
        openCreateNoteFromEmptyBtn.addEventListener('click', openCreateModal);
    }
    if (closeCreateModalBtn) {
        closeCreateModalBtn.addEventListener('click', closeCreateModal);
    }
    if (cancelCreateModalBtn) {
        cancelCreateModalBtn.addEventListener('click', closeCreateModal);
    }
    if (createModal) {
        createModal.addEventListener('click', (e) => {
            if (e.target === createModal) {
                closeCreateModal();
            }
        });
    }

    // URL hash kontrolü (#new veya #add varsa otomatik aç)
    if (window.location.hash === '#new' || window.location.hash === '#add') {
        openCreateModal();
    }

    // 2. Yeni Not Formu Kelime Sayacı
    const noteContent = document.getElementById('noteContent');
    const wordCountDisplay = document.getElementById('wordCountDisplay');
    const wordCountBadge = document.getElementById('wordCountBadge');

    if (noteContent && wordCountDisplay) {
        noteContent.addEventListener('input', () => {
            const count = countWords(noteContent.value);
            wordCountDisplay.textContent = count;
            if (count > 280) {
                wordCountDisplay.style.color = 'var(--danger-rose)';
                if (wordCountBadge) wordCountBadge.style.borderColor = 'var(--danger-rose)';
            } else {
                wordCountDisplay.style.color = 'var(--accent-sapphire)';
                if (wordCountBadge) wordCountBadge.style.borderColor = 'var(--accent-gold-border)';
            }
        });
    }

    // 3. Yeni Not Kaydetme (AJAX)
    const noteCreateForm = document.getElementById('noteCreateForm');
    if (noteCreateForm) {
        noteCreateForm.addEventListener('submit', async (e) => {
            e.preventDefault();

            const title = document.getElementById('noteTitle').value.trim();
            const content = noteContent.value.trim();
            const isPinnedInput = document.getElementById('noteIsPinned');
            const isPinned = isPinnedInput ? isPinnedInput.checked : false;
            const visibilityInput = document.getElementById('noteVisibility');
            const visibility = visibilityInput ? visibilityInput.value : '1';
            const tagsInput = document.getElementById('noteTags');
            const tags = tagsInput ? tagsInput.value.trim() : '';
            const submitBtn = document.getElementById('noteSubmitBtn');

            if (!title) {
                NightsApp.notify(T('Lütfen not başlığı giriniz.', 'Please enter a title for the note.'), true);
                return;
            }

            if (!content) {
                NightsApp.notify(T('Not içeriği boş bırakılamaz.', 'The note cannot be empty.'), true);
                return;
            }

            const formData = new FormData();
            formData.append('Title', title);
            formData.append('Content', content);
            formData.append('IsPinned', isPinned);
            formData.append('Visibility', visibility);
            formData.append('Tags', tags);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            submitBtn.disabled = true;
            submitBtn.innerHTML = '<span>Kaydediliyor...</span>';

            try {
                const response = await fetch('/Notes/Create', {
                    method: 'POST',
                    body: formData
                });

                const result = await response.json();
                if (result.success) {
                    NightsApp.notify(result.message, false);
                    closeCreateModal();
                    setTimeout(() => window.location.reload(), 700);
                } else {
                    NightsApp.notify(result.message || T('Kayıt başarısız.', 'Could not save.'), true);
                    submitBtn.disabled = false;
                    submitBtn.innerHTML = `<span>${T('Notu Kaydet', 'Save Note')}</span>`;
                }
            } catch {
                NightsApp.notify(T('Sunucuyla iletişim kurulurken hata oluştu.', 'Could not reach the server.'), true);
                submitBtn.disabled = false;
                submitBtn.innerHTML = `<span>${T('Notu Kaydet', 'Save Note')}</span>`;
            }
        });
    }

    // 4. Not Düzenleme Modalı
    const editModal = document.getElementById('noteEditModal');
    const editNoteId = document.getElementById('editNoteId');
    const editNoteTitle = document.getElementById('editNoteTitle');
    const editNoteContent = document.getElementById('editNoteContent');
    const editNoteIsPinned = document.getElementById('editNoteIsPinned');
    const editNoteVisibility = document.getElementById('editNoteVisibility');
    const editNoteTags = document.getElementById('editNoteTags');
    const editWordCountDisplay = document.getElementById('editWordCountDisplay');
    const closeEditModalBtn = document.getElementById('closeEditModalBtn');
    const closeEditModalTopBtn = document.getElementById('closeEditModalTopBtn');
    const noteEditForm = document.getElementById('noteEditForm');

    const openEditModal = () => {
        if (!editModal) return;
        editModal.classList.add('active');
        editModal.style.display = 'flex';
        document.body.style.overflow = 'hidden';
    };

    const closeEditModal = () => {
        if (!editModal) return;
        editModal.classList.remove('active');
        editModal.style.display = 'none';
        document.body.style.overflow = '';
    };

    if (closeEditModalBtn) {
        closeEditModalBtn.addEventListener('click', closeEditModal);
    }
    if (closeEditModalTopBtn) {
        closeEditModalTopBtn.addEventListener('click', closeEditModal);
    }
    if (editModal) {
        editModal.addEventListener('click', (e) => {
            if (e.target === editModal) {
                closeEditModal();
            }
        });
    }

    // ESC Tuşu ile Açık Modalları Kapatma
    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') {
            if (createModal && createModal.classList.contains('active')) {
                closeCreateModal();
            }
            if (editModal && editModal.classList.contains('active')) {
                closeEditModal();
            }
        }
    });

    if (editNoteContent && editWordCountDisplay) {
        editNoteContent.addEventListener('input', () => {
            const count = countWords(editNoteContent.value);
            editWordCountDisplay.textContent = count;
            editWordCountDisplay.style.color = count > 280 ? 'var(--danger-rose)' : 'var(--accent-sapphire)';
        });
    }

    document.querySelectorAll('[data-note-edit]').forEach(btn => {
        btn.addEventListener('click', (e) => {
            const button = e.currentTarget;
            editNoteId.value = button.dataset.id;
            editNoteTitle.value = button.dataset.title;
            editNoteContent.value = button.dataset.content;
            if (editNoteIsPinned) {
                editNoteIsPinned.checked = button.dataset.pinned === 'true';
            }
            if (editNoteVisibility) {
                editNoteVisibility.value = button.dataset.visibility ?? '1';
            }
            if (editNoteTags) {
                editNoteTags.value = button.dataset.tags ?? '';
            }
            if (editWordCountDisplay) {
                editWordCountDisplay.textContent = countWords(button.dataset.content);
            }
            openEditModal();
        });
    });

    if (noteEditForm) {
        noteEditForm.addEventListener('submit', async (e) => {
            e.preventDefault();

            const id = editNoteId.value;
            const title = editNoteTitle.value.trim();
            const content = editNoteContent.value.trim();
            const isPinned = editNoteIsPinned ? editNoteIsPinned.checked : false;
            const visibility = editNoteVisibility ? editNoteVisibility.value : '1';
            const tags = editNoteTags ? editNoteTags.value.trim() : '';

            const formData = new FormData();
            formData.append('Id', id);
            formData.append('Title', title);
            formData.append('Content', content);
            formData.append('IsPinned', isPinned);
            formData.append('Visibility', visibility);
            formData.append('Tags', tags);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            const saveBtn = document.getElementById('saveEditNoteBtn');
            saveBtn.disabled = true;

            try {
                const response = await fetch('/Notes/Edit', {
                    method: 'POST',
                    body: formData
                });

                const result = await response.json();
                if (result.success) {
                    NightsApp.notify(result.message, false);
                    setTimeout(() => window.location.reload(), 700);
                } else {
                    NightsApp.notify(result.message || T('Güncelleme başarısız.', 'Could not update.'), true);
                    saveBtn.disabled = false;
                }
            } catch {
                NightsApp.notify(T('Hata oluştu.', 'Something went wrong.'), true);
                saveBtn.disabled = false;
            }
        });
    }

    // 4. Not Silme
    document.querySelectorAll('[data-note-delete]').forEach(btn => {
        btn.addEventListener('click', async (e) => {
            const button = e.currentTarget;
            const id = button.dataset.id;

            if (!confirm(T('Bu notu silmek istediğinize emin misiniz?', 'Delete this note?'))) {
                return;
            }

            const formData = new FormData();
            formData.append('id', id);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            button.disabled = true;

            try {
                const response = await fetch('/Notes/Delete', {
                    method: 'POST',
                    body: formData
                });

                const result = await response.json();
                if (result.success) {
                    NightsApp.notify(result.message, false);
                    const card = document.getElementById(`note-card-${id}`);
                    if (card) {
                        card.style.transition = 'all 0.3s ease';
                        card.style.opacity = '0';
                        card.style.transform = 'scale(0.95)';
                        setTimeout(() => card.remove(), 300);
                    }
                } else {
                    NightsApp.notify(result.message || T('Silme işlemi başarısız.', 'Could not delete.'), true);
                    button.disabled = false;
                }
            } catch {
                NightsApp.notify(T('Sunucu hatası oluştu.', 'A server error occurred.'), true);
                button.disabled = false;
            }
        });
    });
});

// Kamuya Açık Yazı & Not Detay Sayfası Okuyucu Yorumları (AJAX + Turnstile)
document.addEventListener('DOMContentLoaded', () => {
    const commentForm = document.querySelector('[data-note-comment-form]');
    if (!commentForm) return;

    const listEl = document.getElementById('noteCommentList');
    const countEl = document.getElementById('noteCommentCount');
    const emptyMsgEl = document.getElementById('noteCommentEmptyMsg');

    commentForm.addEventListener('submit', async (e) => {
        e.preventDefault();
        const submitBtn = commentForm.querySelector('button[type="submit"]');
        const authorInput = commentForm.querySelector('input[name="authorName"]');
        const contentInput = commentForm.querySelector('textarea[name="content"]');
        const noteIdInput = commentForm.querySelector('input[name="noteId"]');
        const articleIdInput = commentForm.querySelector('input[name="articleNoteId"]');

        const authorName = authorInput ? authorInput.value.trim() : '';
        const content = contentInput ? contentInput.value.trim() : '';
        if (authorName.length < 2 || content.length < 3) {
            NightsApp.notify(T('Lütfen geçerli bir isim ve yorum giriniz.', 'Please enter a valid name and comment.'), true);
            return;
        }

        const fd = new FormData();
        if (noteIdInput && noteIdInput.value) fd.append('noteId', noteIdInput.value);
        if (articleIdInput && articleIdInput.value) fd.append('articleNoteId', articleIdInput.value);
        fd.append('authorName', authorName);
        fd.append('content', content);
        const tsToken = window.DivanTurnstile ? window.DivanTurnstile.getToken(commentForm) : '';
        if (tsToken) fd.append('cf-turnstile-response', tsToken);
        fd.append('__RequestVerificationToken', NightsApp.getToken());

        if (submitBtn) submitBtn.disabled = true;
        try {
            const resp = await fetch('/Notes/AddComment', { method: 'POST', body: fd });
            const res = await resp.json();
            NightsApp.notify(res.message || T('İşlem tamamlandı.', 'Done.'), !res.success);

            if (res.success) {
                if (contentInput) contentInput.value = '';
                if (res.isApproved && res.comment && listEl) {
                    if (emptyMsgEl) emptyMsgEl.remove();
                    const c = res.comment;
                    const card = document.createElement('div');
                    card.style.cssText = 'display:flex; gap:0.85rem; align-items:flex-start; padding:0.95rem 1.1rem; border-radius:var(--radius-sm); background:rgba(0,0,0,0.24); border:1px solid rgba(197,160,89,0.2);';

                    const av = document.createElement('div');
                    av.style.cssText = `width:40px; height:40px; border-radius:50%; overflow:hidden; display:flex; align-items:center; justify-content:center; font-size:0.95rem; font-weight:700; color:#fff; background:${c.avatarBg || 'linear-gradient(135deg,#1e3a5f,#0f172a)'}; border:1.5px solid var(--gold-border); flex-shrink:0;`;
                    if (c.avatarImagePath) {
                        const img = document.createElement('img');
                        img.src = c.avatarImagePath;
                        img.alt = c.authorName || '';
                        img.width = 40;
                        img.height = 40;
                        img.decoding = 'async';
                        img.style.cssText = 'width:100%; height:100%; object-fit:cover; border-radius:50%; display:block;';
                        av.appendChild(img);
                    } else {
                        av.textContent = c.initialLetter || '?';
                    }

                    const body = document.createElement('div');
                    body.style.cssText = 'min-width:0; flex:1;';

                    const head = document.createElement('div');
                    head.style.cssText = 'display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:0.4rem; margin-bottom:0.3rem;';
                    const strong = document.createElement('strong');
                    strong.style.cssText = 'color:var(--gold-bright); font-size:0.92rem;';
                    strong.textContent = c.authorName;
                    const timeSpan = document.createElement('span');
                    timeSpan.style.cssText = 'font-size:0.76rem; color:var(--text-muted);';
                    timeSpan.textContent = `${c.createdAtTr}`;
                    head.appendChild(strong);
                    head.appendChild(timeSpan);

                    const textDiv = document.createElement('div');
                    textDiv.style.cssText = 'color:var(--text-main); font-size:0.92rem; line-height:1.6; white-space:pre-wrap; word-break:break-word;';
                    textDiv.textContent = c.content;

                    body.appendChild(head);
                    body.appendChild(textDiv);
                    card.appendChild(av);
                    card.appendChild(body);
                    listEl.prepend(card);

                    if (countEl) countEl.textContent = String((parseInt(countEl.textContent || '0', 10) || 0) + 1);
                }
            }
        } catch {
            NightsApp.notify(T('Yorum gönderilirken sunucu hatası oluştu.', 'A server error occurred while sending the comment.'), true);
        } finally {
            if (window.DivanTurnstile) window.DivanTurnstile.reset(commentForm);
            if (submitBtn) submitBtn.disabled = false;
        }
    });
});
