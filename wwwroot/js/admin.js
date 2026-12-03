/**
 * Nights - Admin Yönetim Paneli Modülü
 * Onaylama, reddetme, proje silme ve kullanıcı yetki yönetimi
 */
(() => {
    const fallbackApp = {
        getToken() {
            const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
            return tokenInput ? tokenInput.value : '';
        },
        notify(message, isError = false) {
            let toast = document.getElementById('app-toast') || document.getElementById('nights-toast-container');
            if (!toast) {
                toast = document.createElement('div');
                toast.id = 'app-toast';
                document.body.appendChild(toast);
            }
            toast.textContent = message || '';
            toast.style.position = 'fixed';
            toast.style.bottom = '1.5rem';
            toast.style.right = '1.5rem';
            toast.style.padding = '0.85rem 1.25rem';
            toast.style.borderRadius = '8px';
            toast.style.color = '#fff';
            toast.style.zIndex = '9999';
            toast.style.background = isError ? '#dc2626' : '#0f766e';
            toast.style.display = 'block';
            clearTimeout(window.__adminToastTimer);
            window.__adminToastTimer = setTimeout(() => { toast.style.display = 'none'; }, 4500);
        }
    };
    if (!window.NightsApp) {
        window.NightsApp = fallbackApp;
    }
})();

document.addEventListener('DOMContentLoaded', () => {
    // Mobil Sidebar Aç/Kapat
    const sidebarToggle = document.getElementById('adminSidebarToggleBtn');
    const sidebar = document.getElementById('adminSidebar');
    if (sidebarToggle && sidebar) {
        sidebarToggle.addEventListener('click', () => sidebar.classList.toggle('open'));
    }

    // Genel Onay Gerektiren Butonlar (Sıfır inline onclick)
    document.querySelectorAll('[data-confirm]').forEach(btn => {
        btn.addEventListener('click', (e) => {
            const msg = btn.dataset.confirm || 'Bu işlemi onaylıyor musunuz?';
            if (!confirm(msg)) {
                e.preventDefault();
            }
        });
    });

    // Anı Onaylama / Reddetme
    document.querySelectorAll('[data-admin-action]').forEach(btn => {
        btn.addEventListener('click', async (e) => {
            const button = e.currentTarget;
            const action = button.dataset.adminAction; // 'approve' | 'reject'
            const id = button.dataset.id;
            const targetUrl = action === 'approve'
                ? '/Admin/AdminMemories/Approve'
                : '/Admin/AdminMemories/Reject';

            const confirmMsg = action === 'approve'
                ? 'Bu anıyı onaylayıp yayına almak istiyor musunuz?'
                : 'Bu anıyı reddedip görseli kalıcı olarak silmek istiyor musunuz?';

            if (!confirm(confirmMsg)) return;

            const formData = new FormData();
            formData.append('id', id);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            button.disabled = true;

            try {
                const response = await fetch(targetUrl, {
                    method: 'POST',
                    body: formData
                });

                const result = await response.json();
                if (result.success) {
                    NightsApp.notify(result.message, false);
                    const card = document.getElementById(`pending-card-${id}`);
                    if (card) {
                        card.style.transition = 'all 0.3s ease';
                        card.style.opacity = '0';
                        card.style.transform = 'scale(0.95)';
                        setTimeout(() => card.remove(), 300);
                    }
                } else {
                    NightsApp.notify(result.message || 'İşlem başarısız.', true);
                    button.disabled = false;
                }
            } catch (err) {
                NightsApp.notify('Sunucuyla iletişim kurulurken hata oluştu.', true);
                button.disabled = false;
            }
        });
    });

    // Proje Silme
    document.querySelectorAll('[data-project-delete]').forEach(btn => {
        btn.addEventListener('click', async (e) => {
            const button = e.currentTarget;
            const id = button.dataset.id;

            if (!confirm('Bu projeyi ve ilişkili tüm rehber adımlarını silmek istediğinize emin misiniz?')) {
                return;
            }

            const formData = new FormData();
            formData.append('id', id);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            button.disabled = true;

            try {
                const response = await fetch('/Admin/AdminProjects/Delete', {
                    method: 'POST',
                    body: formData
                });

                const result = await response.json();
                if (result.success) {
                    NightsApp.notify('Proje silindi.', false);
                    const row = document.getElementById(`project-row-${id}`);
                    if (row) row.remove();
                } else {
                    NightsApp.notify('Proje silinemedi.', true);
                    button.disabled = false;
                }
            } catch (err) {
                NightsApp.notify('Hata oluştu.', true);
                button.disabled = false;
            }
        });
    });

    // Kullanıcı Not Defteri Yetkisi Açma / Kapatma (Toggle)
    document.querySelectorAll('[data-toggle-note-access]').forEach(btn => {
        btn.addEventListener('click', async (e) => {
            const button = e.currentTarget;
            const userId = button.dataset.id;

            const formData = new FormData();
            formData.append('userId', userId);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            button.disabled = true;

            try {
                const response = await fetch('/Admin/AdminUsers/ToggleNoteAccess', {
                    method: 'POST',
                    body: formData
                });

                const result = await response.json();
                if (result.success) {
                    NightsApp.notify(result.message, false);
                    const badge = document.getElementById(`access-badge-${userId}`);
                    if (result.hasAccess) {
                        if (badge) badge.innerHTML = '<span style="color: #137333; font-weight: 600; font-size: 0.9rem;">✓ İzin Verildi (280 Kelime)</span>';
                        button.textContent = 'Yetkiyi Kaldır';
                    } else {
                        if (badge) badge.innerHTML = '<span style="color: var(--danger-rose); font-weight: 500; font-size: 0.9rem;">✕ Erişim Yok</span>';
                        button.textContent = 'Yetki Ver';
                    }
                } else {
                    NightsApp.notify(result.message || 'İşlem başarısız.', true);
                }
            } catch {
                NightsApp.notify('Sunucu hatası oluştu.', true);
            } finally {
                button.disabled = false;
            }
        });
    });

    // Granüler Rol & Modül Yetkileri Kaydetme (SuperAdmin / Admin / JournalWriter / User)
    document.querySelectorAll('[data-save-user-perms]').forEach(btn => {
        btn.addEventListener('click', async () => {
            const userId = btn.dataset.saveUserPerms;
            const row = document.querySelector(`[data-user-perm-row="${userId}"]`);
            if (!row) return;

            const roleEl = row.querySelector('[data-perm-role]');
            const getFlag = (name) => {
                const cb = row.querySelector(`[data-perm-flag="${name}"]`);
                return cb ? cb.checked : false;
            };

            const formData = new FormData();
            formData.append('UserId', userId);
            formData.append('Role', roleEl ? roleEl.value : 'User');
            formData.append('CanAccessJournal', getFlag('CanAccessJournal'));
            formData.append('CanManageContent', getFlag('CanManageContent'));
            formData.append('CanManageGamesAndSettings', getFlag('CanManageGamesAndSettings'));
            formData.append('CanManageUsers', getFlag('CanManageUsers'));
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            btn.disabled = true;
            try {
                const adminPrefix = '/' + (window.location.pathname.split('/')[1] || 'yonetim-x9k2m');
                const response = await fetch(`${adminPrefix}/AdminUsers/UpdatePermissions`, {
                    method: 'POST',
                    body: formData
                });
                const result = await response.json();
                NightsApp.notify(result.message || (result.success ? 'Yetkiler güncellendi.' : 'Hata oluştu.'), !result.success);
                if (result.success) {
                    setTimeout(() => window.location.reload(), 650);
                }
            } catch {
                NightsApp.notify('Sunucuyla iletişim kurulurken hata oluştu.', true);
            } finally {
                btn.disabled = false;
            }
        });
    });

    // Tek Kullanımlık Şifre Sıfırlama Bağlantısı Üretme
    const resetBox = document.getElementById('resetLinkResultBox');
    const resetInput = document.getElementById('resetLinkInput');
    const copyResetBtn = document.getElementById('copyResetLinkBtn');

    if (copyResetBtn && resetInput) {
        copyResetBtn.addEventListener('click', () => {
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(resetInput.value).catch(() => {});
            } else {
                resetInput.select();
            }
            NightsApp.notify('Şifre sıfırlama bağlantısı kopyalandı.', false);
        });
    }

    document.querySelectorAll('[data-gen-reset-link]').forEach(btn => {
        btn.addEventListener('click', async () => {
            const userId = btn.dataset.genResetLink;
            if (!confirm('Bu kullanıcı için tek kullanımlık şifre sıfırlama bağlantısı oluşturulsun mu?')) return;

            const formData = new FormData();
            formData.append('userId', userId);
            formData.append('__RequestVerificationToken', NightsApp.getToken());

            btn.disabled = true;
            try {
                const adminPrefix = '/' + (window.location.pathname.split('/')[1] || 'yonetim-x9k2m');
                const response = await fetch(`${adminPrefix}/AdminUsers/GenerateResetLink`, {
                    method: 'POST',
                    body: formData
                });
                const result = await response.json();
                NightsApp.notify(result.message || 'İşlem tamamlandı.', !result.success);
                if (result.success && result.resetUrl && resetBox && resetInput) {
                    resetInput.value = result.resetUrl;
                    resetBox.style.display = 'block';
                    resetBox.scrollIntoView({ behavior: 'smooth', block: 'center' });
                }
            } catch {
                NightsApp.notify('Şifre sıfırlama bağlantısı üretilirken hata oluştu.', true);
            } finally {
                btn.disabled = false;
            }
        });
    });

    // Admin Anı Düzenleme Modalı & Kalıcı Silme & Yorum Silme
    const adminPrefix = '/' + (window.location.pathname.split('/')[1] || 'yonetim-x9k2m');
    const adminMemModal = document.getElementById('adminMemoryEditModal');
    const adminMemForm = document.getElementById('adminMemoryEditForm');
    const closeAdminMemBtn = document.getElementById('closeAdminMemoryEditBtn');
    const cancelAdminMemBtn = document.getElementById('cancelAdminMemoryEditBtn');

    const closeAdminMemModal = () => {
        if (!adminMemModal) return;
        adminMemModal.classList.remove('active');
        adminMemModal.style.display = 'none';
    };

    if (closeAdminMemBtn) closeAdminMemBtn.addEventListener('click', closeAdminMemModal);
    if (cancelAdminMemBtn) cancelAdminMemBtn.addEventListener('click', closeAdminMemModal);
    if (adminMemModal) {
        adminMemModal.addEventListener('click', (e) => {
            if (e.target === adminMemModal) closeAdminMemModal();
        });
    }

    document.querySelectorAll('[data-admin-memory-edit]').forEach((btn) => {
        btn.addEventListener('click', () => {
            if (!adminMemModal) return;
            document.getElementById('adminEditMemoryId').value = btn.dataset.id || '';
            document.getElementById('adminEditMemoryTitle').value = btn.dataset.title || '';
            document.getElementById('adminEditMemoryDesc').value = btn.dataset.description || '';
            document.getElementById('adminEditMemoryLocation').value = btn.dataset.location || '';
            document.getElementById('adminEditMemoryDate').value = btn.dataset.date || '';
            document.getElementById('adminEditMemoryApproved').checked = btn.dataset.approved === 'true';
            const fileEl = document.getElementById('adminEditMemoryFile');
            if (fileEl) fileEl.value = '';
            adminMemModal.classList.add('active');
            adminMemModal.style.display = 'flex';
        });
    });

    if (adminMemForm) {
        adminMemForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const saveBtn = document.getElementById('saveAdminMemoryEditBtn');
            const fd = new FormData();
            fd.append('Id', document.getElementById('adminEditMemoryId').value);
            fd.append('Title', document.getElementById('adminEditMemoryTitle').value.trim());
            fd.append('Description', document.getElementById('adminEditMemoryDesc').value.trim());
            fd.append('Location', document.getElementById('adminEditMemoryLocation').value.trim());
            const dateVal = document.getElementById('adminEditMemoryDate').value;
            if (dateVal) fd.append('MemoryDate', dateVal);
            fd.append('IsApproved', document.getElementById('adminEditMemoryApproved').checked ? 'true' : 'false');
            const fileInput = document.getElementById('adminEditMemoryFile');
            if (fileInput && fileInput.files.length > 0) {
                fd.append('File', fileInput.files[0]);
            }
            fd.append('__RequestVerificationToken', NightsApp.getToken());

            saveBtn.disabled = true;
            try {
                const resp = await fetch(`${adminPrefix}/AdminMemories/Edit`, {
                    method: 'POST',
                    body: fd
                });
                const res = await resp.json();
                NightsApp.notify(res.message || 'İşlem tamamlandı.', !res.success);
                if (res.success) {
                    closeAdminMemModal();
                    setTimeout(() => window.location.reload(), 650);
                } else {
                    saveBtn.disabled = false;
                }
            } catch {
                NightsApp.notify('Anı güncellenirken sunucu hatası oluştu.', true);
                saveBtn.disabled = false;
            }
        });
    }

    document.querySelectorAll('[data-admin-memory-hard-delete]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const id = btn.dataset.id;
            if (!confirm('Bu anı veritabanından ve diskten KALICI OLARAK silinecektir. Emin misiniz?')) return;

            const fd = new FormData();
            fd.append('id', id);
            fd.append('__RequestVerificationToken', NightsApp.getToken());
            btn.disabled = true;

            try {
                const resp = await fetch(`${adminPrefix}/AdminMemories/HardDelete`, {
                    method: 'POST',
                    body: fd
                });
                const res = await resp.json();
                NightsApp.notify(res.message || 'İşlem tamamlandı.', !res.success);
                if (res.success) {
                    const card = document.getElementById(`approved-card-${id}`) || document.getElementById(`pending-card-${id}`);
                    if (card) card.remove();
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify('Anı silinirken hata oluştu.', true);
                btn.disabled = false;
            }
        });
    });

    document.querySelectorAll('[data-admin-comment-delete]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const id = btn.dataset.id;
            if (!confirm('Bu yorumu silmek istediğinize emin misiniz?')) return;

            const fd = new FormData();
            fd.append('id', id);
            fd.append('__RequestVerificationToken', NightsApp.getToken());
            btn.disabled = true;

            try {
                const resp = await fetch(`${adminPrefix}/AdminMemories/DeleteComment`, {
                    method: 'POST',
                    body: fd
                });
                const res = await resp.json();
                NightsApp.notify(res.message || 'İşlem tamamlandı.', !res.success);
                if (res.success) {
                    const el = document.getElementById(`admin-comment-${id}`);
                    if (el) el.remove();
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify('Yorum silinirken hata oluştu.', true);
                btn.disabled = false;
            }
        });
    });

    // Yazı & Not Yorumlarını Onaylama (AdminArticles)
    document.querySelectorAll('[data-note-comment-approve]').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.dataset.id;
            const fd = new FormData();
            fd.append('id', id);
            fd.append('__RequestVerificationToken', NightsApp.getToken());
            btn.disabled = true;

            try {
                const resp = await fetch(`${adminPrefix}/AdminArticles/ApproveComment`, { method: 'POST', body: fd });
                const res = await resp.json();
                NightsApp.notify(res.message || 'İşlem tamamlandı.', !res.success);
                if (res.success) {
                    const badge = document.querySelector(`[data-comment-status-badge="${id}"]`);
                    if (badge) {
                        badge.textContent = '✓ Onaylı';
                        badge.style.borderColor = '#2ecc71';
                        badge.style.color = '#6ee7b7';
                    }
                    btn.remove();
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify('Yorum onaylanırken hata oluştu.', true);
                btn.disabled = false;
            }
        });
    });

    // Yazı & Not Yorumlarını Silme (AdminArticles)
    document.querySelectorAll('[data-note-comment-delete]').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.dataset.id;
            if (!confirm('Bu yazı yorumunu kalıcı olarak silmek istediğinize emin misiniz?')) return;

            const fd = new FormData();
            fd.append('id', id);
            fd.append('__RequestVerificationToken', NightsApp.getToken());
            btn.disabled = true;

            try {
                const resp = await fetch(`${adminPrefix}/AdminArticles/DeleteComment`, { method: 'POST', body: fd });
                const res = await resp.json();
                NightsApp.notify(res.message || 'İşlem tamamlandı.', !res.success);
                if (res.success) {
                    const row = document.getElementById(`admin-note-comment-${id}`);
                    if (row) row.remove();
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify('Yorum silinirken hata oluştu.', true);
                btn.disabled = false;
            }
        });
    });
});
