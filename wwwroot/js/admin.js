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

            const matrixCheckboxes = row.querySelectorAll('[data-perm-code]');
            if (matrixCheckboxes.length > 0) {
                formData.append('HasPermissionMatrix', 'true');
                matrixCheckboxes.forEach(cb => {
                    if (cb.checked) {
                        formData.append('GrantedPermissions', cb.dataset.permCode);
                    }
                });
            }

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
                    resetBox.classList.add('is-visible');
                    resetBox.scrollIntoView({ behavior: 'smooth', block: 'center' });
                }
            } catch {
                NightsApp.notify('Şifre sıfırlama bağlantısı üretilirken hata oluştu.', true);
            } finally {
                btn.disabled = false;
            }
        });
    });

    // =========================================================================
    // KULLANICILAR & GRANÜLER YETKİ MATRİSİ (AdminUsers)
    // =========================================================================
    const permSearchInput = document.getElementById('permUserSearchInput');
    const permFilterButtons = document.querySelectorAll('[data-perm-filter-btn]');
    const permUserRows = document.querySelectorAll('[data-perm-user-row]');
    let activePermFilter = 'all';

    const applyPermTableFilter = () => {
        const query = (permSearchInput ? permSearchInput.value : '').trim().toLowerCase();
        permUserRows.forEach((row) => {
            const searchText = row.dataset.searchText || '';
            const matchesQuery = !query || searchText.includes(query);

            let matchesCategory = true;
            if (activePermFilter === 'admin') {
                matchesCategory = row.dataset.isAdmin === 'true';
            } else if (activePermFilter === 'contributor') {
                matchesCategory = row.dataset.isContributor === 'true';
            } else if (activePermFilter === 'locked') {
                matchesCategory = row.dataset.isLocked === 'true';
            }

            row.classList.toggle('is-hidden', !(matchesQuery && matchesCategory));
        });
    };

    if (permSearchInput) {
        permSearchInput.addEventListener('input', applyPermTableFilter);
    }

    permFilterButtons.forEach((btn) => {
        btn.addEventListener('click', () => {
            activePermFilter = btn.dataset.permFilterBtn || 'all';
            permFilterButtons.forEach((b) => {
                b.classList.toggle('is-active', b.dataset.permFilterBtn === activePermFilter);
            });
            applyPermTableFilter();
        });
    });

    // Hesap Kilitleme / Kilit Açma (ToggleLockout)
    document.querySelectorAll('[data-toggle-user-lockout]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const userId = btn.dataset.toggleUserLockout;
            const isLocked = btn.dataset.isLocked === 'true';
            const confirmMsg = isLocked
                ? 'Bu kullanıcının hesap kilidini kaldırmak istediğinize emin misiniz?'
                : 'Bu kullanıcının hesabını askıya almak (kilitlemek) ve aktif oturumunu sonlandırmak istediğinize emin misiniz?';

            if (!confirm(confirmMsg)) return;

            const fd = new FormData();
            fd.append('userId', userId);
            fd.append('__RequestVerificationToken', NightsApp.getToken());

            btn.disabled = true;
            try {
                const prefix = '/' + (window.location.pathname.split('/')[1] || 'yonetim-x9k2m');
                const resp = await fetch(`${prefix}/AdminUsers/ToggleLockout`, {
                    method: 'POST',
                    body: fd
                });
                const res = await resp.json();
                NightsApp.notify(res.message || 'İşlem tamamlandı.', !res.success);
                if (res.success) {
                    setTimeout(() => window.location.reload(), 650);
                } else {
                    btn.disabled = false;
                }
            } catch {
                NightsApp.notify('Hesap kilit durumu güncellenirken sunucu hatası oluştu.', true);
                btn.disabled = false;
            }
        });
    });

    // Oturumları kapatma ve hesap silme
    document.querySelectorAll('[data-user-action]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const fd = new FormData();
            if (btn.dataset.promptText) {
                const typed = prompt(btn.dataset.promptText);
                if (!typed) return;
                fd.append('confirmation', typed);
            } else if (!confirm(btn.dataset.confirmText)) {
                return;
            }
            fd.append('userId', btn.dataset.userId);
            fd.append('__RequestVerificationToken', NightsApp.getToken());

            btn.disabled = true;
            try {
                const prefix = '/' + window.location.pathname.split('/')[1];
                const resp = await fetch(`${prefix}/AdminUsers/${btn.dataset.userAction}`, { method: 'POST', body: fd });
                const res = await resp.json();
                NightsApp.notify(res.message, !res.success);
                if (res.success && btn.dataset.userAction === 'DeleteUser') btn.closest('tr')?.remove();
            } catch {
                NightsApp.notify('İşlem tamamlanamadı, sayfayı yenileyip tekrar dene.', true);
            } finally {
                btn.disabled = false;
            }
        });
    });

    // Yetki Matrisi Modal Yönetimi
    const permModal = document.getElementById('permMatrixModal');
    if (permModal) {
        const totalPermsCount = parseInt(permModal.dataset.totalPerms || '25', 10);
        const modalUserIdInput = document.getElementById('permModalUserId');
        const modalTemplateKeyInput = document.getElementById('permModalTemplateKey');
        const modalAvatarEl = document.getElementById('permModalAvatar');
        const modalUserNameEl = document.getElementById('permModalUserName');
        const modalUserEmailEl = document.getElementById('permModalUserEmail');
        const modalLiveCountEl = document.getElementById('permModalLiveCount');
        const modalRoleModeSelect = document.getElementById('permModalRoleMode');
        const adminFullBanner = document.getElementById('permAdminFullBanner');
        const selfGuardBanner = document.getElementById('permSelfGuardBanner');
        const closePermBtn = document.getElementById('closePermMatrixBtn');
        const cancelPermBtn = document.getElementById('cancelPermMatrixBtn');
        const savePermBtn = document.getElementById('savePermMatrixBtn');

        const matrixCheckboxes = Array.from(permModal.querySelectorAll('[data-matrix-perm]'));
        const groupToggleButtons = Array.from(permModal.querySelectorAll('[data-toggle-perm-group]'));
        const templateButtons = Array.from(permModal.querySelectorAll('[data-perm-template-btn]'));

        const SELF_PROTECTED_PERMS = new Set([
            'Permissions.Admin.Access',
            'Permissions.Admin.UsersManage'
        ]);

        let currentModalIsSelf = false;
        let currentModalWasFullAdmin = false;
        let savedCustomSelection = new Set();

        const updateLiveCount = () => {
            if (!modalLiveCountEl) return;
            const isAdminMode = modalRoleModeSelect && modalRoleModeSelect.value === 'Admin';
            const checkedCount = isAdminMode
                ? totalPermsCount
                : matrixCheckboxes.filter((cb) => cb.checked).length;
            modalLiveCountEl.textContent = `${checkedCount} / ${totalPermsCount} İzin`;
        };

        const syncModalModeState = () => {
            const isAdminMode = modalRoleModeSelect && modalRoleModeSelect.value === 'Admin';

            if (adminFullBanner) {
                adminFullBanner.classList.toggle('is-visible', isAdminMode);
            }
            if (selfGuardBanner) {
                selfGuardBanner.classList.toggle('is-visible', currentModalIsSelf);
            }

            if (isAdminMode) {
                matrixCheckboxes.forEach((cb) => {
                    cb.checked = true;
                    cb.disabled = true;
                });
                groupToggleButtons.forEach((btn) => {
                    btn.disabled = true;
                });
            } else {
                matrixCheckboxes.forEach((cb) => {
                    const code = cb.dataset.matrixPerm || '';
                    const isSelfLockedPerm = currentModalIsSelf && SELF_PROTECTED_PERMS.has(code);
                    cb.checked = isSelfLockedPerm || savedCustomSelection.has(code);
                    cb.disabled = isSelfLockedPerm;
                });
                groupToggleButtons.forEach((btn) => {
                    btn.disabled = false;
                });
            }

            // Kendi hesabında Admin rolündeyken kendi Admin rolünü düşürmesini engelle
            const lockToAdminRole = currentModalIsSelf && currentModalWasFullAdmin;
            if (modalRoleModeSelect) {
                modalRoleModeSelect.disabled = lockToAdminRole;
            }
            templateButtons.forEach((tplBtn) => {
                const tplMode = tplBtn.dataset.templateMode || 'Custom';
                tplBtn.disabled = lockToAdminRole && tplMode !== 'Admin';
            });

            updateLiveCount();
        };

        const clearSelectedTemplateHighlight = () => {
            templateButtons.forEach((b) => b.classList.remove('is-selected'));
        };

        const closePermModal = () => {
            permModal.classList.remove('is-open');
        };

        if (closePermBtn) closePermBtn.addEventListener('click', closePermModal);
        if (cancelPermBtn) cancelPermBtn.addEventListener('click', closePermModal);
        permModal.addEventListener('click', (e) => {
            if (e.target === permModal) closePermModal();
        });
        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' && permModal.classList.contains('is-open')) {
                closePermModal();
            }
        });

        // Satırdan "Yetkileri Yönet" butonuna tıklama
        document.querySelectorAll('[data-open-perm-matrix]').forEach((btn) => {
            btn.addEventListener('click', () => {
                const userId = btn.dataset.userId || '';
                const userName = btn.dataset.userName || 'Kullanıcı';
                const userEmail = btn.dataset.userEmail || '';
                const avatar = btn.dataset.userAvatar || '🧭';
                const avatarImg = btn.dataset.userAvatarImg || '';
                const roleMode = btn.dataset.roleMode === 'Admin' ? 'Admin' : 'Custom';
                currentModalIsSelf = btn.dataset.isSelf === 'true';
                currentModalWasFullAdmin = btn.dataset.isFullAdmin === 'true';

                const rawPerms = (btn.dataset.userPerms || '')
                    .split(',')
                    .map((p) => p.trim())
                    .filter(Boolean);
                savedCustomSelection = new Set(rawPerms);

                if (modalUserIdInput) modalUserIdInput.value = userId;
                if (modalTemplateKeyInput) modalTemplateKeyInput.value = roleMode === 'Admin' ? 'FullAdmin' : 'Custom';
                if (modalAvatarEl) {
                    modalAvatarEl.innerHTML = '';
                    if (avatarImg) {
                        const img = document.createElement('img');
                        img.src = avatarImg;
                        img.alt = userName;
                        img.width = 38;
                        img.height = 38;
                        img.decoding = 'async';
                        modalAvatarEl.appendChild(img);
                    } else {
                        modalAvatarEl.textContent = avatar;
                    }
                }
                if (modalUserNameEl) modalUserNameEl.textContent = `${userName} — Yetki Matrisi`;
                if (modalUserEmailEl) modalUserEmailEl.textContent = userEmail;
                if (modalRoleModeSelect) modalRoleModeSelect.value = roleMode;

                clearSelectedTemplateHighlight();
                syncModalModeState();
                permModal.classList.add('is-open');
            });
        });

        // Rol Modu (Admin / Custom) değiştiğinde
        if (modalRoleModeSelect) {
            modalRoleModeSelect.addEventListener('change', () => {
                if (currentModalIsSelf && currentModalWasFullAdmin && modalRoleModeSelect.value !== 'Admin') {
                    modalRoleModeSelect.value = 'Admin';
                    NightsApp.notify('Kendi hesabınızın Yönetici (Admin) rolünü kaldıramazsınız.', true);
                    return;
                }
                if (modalTemplateKeyInput) {
                    modalTemplateKeyInput.value = modalRoleModeSelect.value === 'Admin' ? 'FullAdmin' : 'Custom';
                }
                clearSelectedTemplateHighlight();
                syncModalModeState();
            });
        }

        // Tek Tıkla Hazır Rol Şablonları
        templateButtons.forEach((tplBtn) => {
            tplBtn.addEventListener('click', () => {
                if (tplBtn.disabled) return;

                const tplKey = tplBtn.dataset.templateKey || 'Custom';
                const tplMode = tplBtn.dataset.templateMode === 'Admin' ? 'Admin' : 'Custom';
                const tplPerms = (tplBtn.dataset.templatePerms || '')
                    .split(',')
                    .map((p) => p.trim())
                    .filter(Boolean);

                if (currentModalIsSelf && currentModalWasFullAdmin && tplMode !== 'Admin') {
                    NightsApp.notify('Kendi hesabınızın Yönetici (Admin) rolünü kaldıramazsınız.', true);
                    return;
                }

                savedCustomSelection = new Set(tplPerms);
                if (currentModalIsSelf) {
                    SELF_PROTECTED_PERMS.forEach((p) => savedCustomSelection.add(p));
                }

                if (modalTemplateKeyInput) modalTemplateKeyInput.value = tplKey;
                if (modalRoleModeSelect) modalRoleModeSelect.value = tplMode;

                clearSelectedTemplateHighlight();
                tplBtn.classList.add('is-selected');
                syncModalModeState();
            });
        });

        // Tekil Checkbox Değişimi
        matrixCheckboxes.forEach((cb) => {
            cb.addEventListener('change', () => {
                const code = cb.dataset.matrixPerm || '';
                if (currentModalIsSelf && SELF_PROTECTED_PERMS.has(code) && !cb.checked) {
                    cb.checked = true;
                    NightsApp.notify('Kendi hesabınızın yönetim erişim yetkisini kaldıramazsınız.', true);
                    return;
                }

                if (cb.checked) {
                    savedCustomSelection.add(code);
                } else {
                    savedCustomSelection.delete(code);
                }

                if (modalTemplateKeyInput) modalTemplateKeyInput.value = 'Custom';
                clearSelectedTemplateHighlight();
                updateLiveCount();
            });
        });

        // Modül Kartı "Tümünü Seç / Kaldır"
        groupToggleButtons.forEach((toggleBtn) => {
            toggleBtn.addEventListener('click', () => {
                if (toggleBtn.disabled) return;
                const groupKey = toggleBtn.dataset.togglePermGroup;
                const groupBoxes = matrixCheckboxes.filter(
                    (cb) => cb.dataset.matrixGroup === groupKey && !cb.disabled
                );
                if (groupBoxes.length === 0) return;

                const allChecked = groupBoxes.every((cb) => cb.checked);
                groupBoxes.forEach((cb) => {
                    const nextState = !allChecked;
                    cb.checked = nextState;
                    const code = cb.dataset.matrixPerm || '';
                    if (nextState) {
                        savedCustomSelection.add(code);
                    } else {
                        savedCustomSelection.delete(code);
                    }
                });

                if (modalTemplateKeyInput) modalTemplateKeyInput.value = 'Custom';
                clearSelectedTemplateHighlight();
                updateLiveCount();
            });
        });

        // Yetki Matrisini Kaydetme (SaveMatrix)
        if (savePermBtn) {
            savePermBtn.addEventListener('click', async () => {
                const userId = modalUserIdInput ? modalUserIdInput.value : '';
                if (!userId) return;

                const roleMode = modalRoleModeSelect ? modalRoleModeSelect.value : 'Custom';
                const templateKey = modalTemplateKeyInput ? modalTemplateKeyInput.value : 'Custom';

                const fd = new FormData();
                fd.append('UserId', userId);
                fd.append('RoleMode', roleMode);
                fd.append('TemplateKey', templateKey);

                matrixCheckboxes.forEach((cb) => {
                    if (cb.checked && cb.dataset.matrixPerm) {
                        fd.append('GrantedPermissions', cb.dataset.matrixPerm);
                    }
                });

                fd.append('__RequestVerificationToken', NightsApp.getToken());

                savePermBtn.disabled = true;
                try {
                    const prefix = '/' + (window.location.pathname.split('/')[1] || 'yonetim-x9k2m');
                    const resp = await fetch(`${prefix}/AdminUsers/SaveMatrix`, {
                        method: 'POST',
                        body: fd
                    });
                    const res = await resp.json();
                    NightsApp.notify(res.message || 'Yetkiler güncellendi.', !res.success);
                    if (res.success) {
                        closePermModal();
                        setTimeout(() => window.location.reload(), 650);
                    } else {
                        savePermBtn.disabled = false;
                    }
                } catch {
                    NightsApp.notify('Yetki matrisi kaydedilirken sunucu hatası oluştu.', true);
                    savePermBtn.disabled = false;
                }
            });
        }
    }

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

// Yazı formunda kategori ve hashtag seçme: yazdıkça süzer, olmayanı ekler
document.addEventListener('DOMContentLoaded', () => {
    const key = (s) => s.toLocaleLowerCase('tr').replaceAll('ı', 'i').normalize('NFD').replace(/[^\p{L}\p{N}]/gu, '');

    document.querySelectorAll('[data-label-picker]').forEach((picker) => {
        const { labelPicker: field, mark } = picker.dataset;
        const options = picker.querySelector('.label-options'), input = picker.querySelector('.label-add input');
        const chips = () => [...options.children];

        const filter = () => {
            const text = key(input.value);
            chips().forEach((c) => { c.hidden = !c.firstElementChild.checked && !key(c.textContent).includes(text); });
            input.setCustomValidity('');
        };

        const add = () => {
            for (let name of input.value.split(mark ? /[,;#]/ : /[,;]|\s&\s/)) {
                name = name.trim().slice(0, 40).trim();
                if (!key(name)) continue;
                if (mark) name = name.toLocaleLowerCase('tr');
                let chip = chips().find((c) => key(c.textContent) === key(name));
                if (!chip) {
                    chip = document.createElement('label');
                    chip.className = 'label-chip';
                    const box = Object.assign(document.createElement('input'), { type: 'checkbox', name: field, value: name });
                    chip.append(box, Object.assign(document.createElement('span'), { textContent: mark + name }));
                }
                options.prepend(chip);
                chip.firstElementChild.checked = true;
            }
            input.value = '';
            filter();
            input.focus();
        };

        input.addEventListener('input', filter);
        input.addEventListener('keydown', (e) => {
            if (e.key !== 'Enter' || e.isComposing) return;
            e.preventDefault();
            add();
        });
        picker.querySelector('[data-label-add]').addEventListener('click', add);
        options.addEventListener('change', () => input.setCustomValidity(''));

        if (picker.dataset.required) {
            picker.closest('form').querySelector('button[type="submit"]').addEventListener('click', () => {
                const empty = !key(input.value) && !options.querySelector(':checked');
                input.setCustomValidity(empty ? 'En az bir kategori seç ya da yeni bir tane yaz.' : '');
            });
        }
    });
});
