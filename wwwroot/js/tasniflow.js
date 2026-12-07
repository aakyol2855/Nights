/**
 * Tasniflow — .NET 10 & MSSQL Entegre Görev, Liste ve Canlı Kronometre Modülü
 * Sıfır Inline Script (CSP Uyumlu) + CSRF Korumalı Fetch Mimarisi
 */
(() => {
    'use strict';

    class TasniflowWorkspace {
        constructor(initialData, culture) {
            this.culture = culture || 'tr-TR';
            this.isEnglish = this.culture.toLowerCase().startsWith('en');

            this.state = {
                displayName: initialData.displayName || 'Kullanıcı',
                email: initialData.email || '',
                initials: initialData.initials || 'TF',
                avatarUrl: initialData.avatarUrl || null,
                selectedListKey: initialData.lastSelectedListKey || 'all',
                lists: Array.isArray(initialData.lists) ? initialData.lists : [],
                tasks: Array.isArray(initialData.tasks) ? initialData.tasks : [],
                listSuggestions: Array.isArray(initialData.listSuggestions) ? initialData.listSuggestions : [],
                searchQuery: ''
            };

            this.selectedAvatarFile = null;
            this.listSortable = null;
            this.taskSortable = null;
            this.timerInterval = null;
        }

        init() {
            this.cacheElements();
            this.bindEvents();
            this.renderTodayDate();
            this.renderAll();
            this.startMasterClock();
        }

        cacheElements() {
            this.el = {
                mainAvatar: document.getElementById('tfMainAvatar'),
                usernameDisplay: document.getElementById('tfUsernameDisplay'),
                completionLabel: document.getElementById('tfCompletionLabel'),
                completionFraction: document.getElementById('tfCompletionFraction'),
                completionBar: document.getElementById('tfCompletionBar'),
                searchInput: document.getElementById('tfSearchInput'),
                staticLists: document.getElementById('tfStaticLists'),
                countAll: document.getElementById('tfCountAll'),
                countImportant: document.getElementById('tfCountImportant'),
                customListsContainer: document.getElementById('tfCustomListsContainer'),
                suggestionsContainer: document.getElementById('tfSuggestionsContainer'),
                newListForm: document.getElementById('tfNewListForm'),
                newListNameInput: document.getElementById('tfNewListNameInput'),
                currentViewTitle: document.getElementById('tfCurrentViewTitle'),
                todayFormatted: document.getElementById('tfTodayFormatted'),
                statPending: document.getElementById('tfStatPending'),
                statOngoing: document.getElementById('tfStatOngoing'),
                statCompleted: document.getElementById('tfStatCompleted'),
                dailyCountBadge: document.getElementById('tfDailyCountBadge'),
                dailyContainer: document.getElementById('tfDailyTasksContainer'),
                mainCountBadge: document.getElementById('tfMainCountBadge'),
                mainContainer: document.getElementById('tfMainTasksContainer'),
                ongoingSideCount: document.getElementById('tfOngoingSideCount'),
                ongoingSideList: document.getElementById('tfOngoingTasksList'),
                completedSideCount: document.getElementById('tfCompletedSideCount'),
                completedSideList: document.getElementById('tfCompletedTasksList'),

                // Modals
                taskModal: document.getElementById('tfTaskModal'),
                taskModalTitle: document.getElementById('tfTaskModalTitle'),
                taskModalMsg: document.getElementById('tfTaskModalMsg'),
                taskForm: document.getElementById('tfTaskForm'),
                taskId: document.getElementById('tfTaskId'),
                taskTitle: document.getElementById('tfTaskTitle'),
                taskContent: document.getElementById('tfTaskContent'),
                taskListSelect: document.getElementById('tfTaskListSelect'),
                taskImportant: document.getElementById('tfTaskImportant'),
                taskDaily: document.getElementById('tfTaskDaily'),
                dailyDurationGroup: document.getElementById('tfDailyDurationGroup'),
                taskDuration: document.getElementById('tfTaskDuration'),
                taskDueDate: document.getElementById('tfTaskDueDate'),
                saveTaskBtn: document.getElementById('tfSaveTaskSubmitBtn'),

                settingsModal: document.getElementById('tfSettingsModal'),
                settingsMsg: document.getElementById('tfSettingsMsg'),
                settingsForm: document.getElementById('tfSettingsForm'),
                settingsDisplayName: document.getElementById('tfSettingsDisplayName'),
                currentPassword: document.getElementById('tfCurrentPassword'),
                newPassword: document.getElementById('tfNewPassword'),

                avatarModal: document.getElementById('tfAvatarModal'),
                avatarMsg: document.getElementById('tfAvatarMsg'),
                avatarModalPreview: document.getElementById('tfAvatarModalPreview'),
                avatarFileInput: document.getElementById('tfAvatarFileInput'),
                avatarUrlInput: document.getElementById('tfAvatarUrlInput'),
                saveAvatarBtn: document.getElementById('tfSaveAvatarBtn'),
                removeAvatarBtn: document.getElementById('tfRemoveAvatarBtn')
            };
        }

        bindEvents() {
            // Arama
            this.el.searchInput?.addEventListener('input', (e) => {
                this.state.searchQuery = e.target.value || '';
                this.renderTasks();
            });

            // Yeni liste oluşturma
            this.el.newListForm?.addEventListener('submit', (e) => {
                e.preventDefault();
                this.handleCreateList(this.el.newListNameInput.value);
            });

            // Yeni görev modal açma butonları
            document.getElementById('tfShowAddTaskBtn')?.addEventListener('click', () => this.openTaskModal(null));
            document.getElementById('tfFabAddBtn')?.addEventListener('click', () => this.openTaskModal(null));

            // Günlük görev süresi alanı göster/gizle
            this.el.taskDaily?.addEventListener('change', () => {
                this.el.dailyDurationGroup.style.display = this.el.taskDaily.checked ? 'block' : 'none';
            });

            // Görev kaydetme (Ekle / Güncelle)
            this.el.taskForm?.addEventListener('submit', (e) => {
                e.preventDefault();
                this.handleSaveTask();
            });

            // Ayarlar & Avatar modalları
            document.getElementById('tfOpenSettingsBtn')?.addEventListener('click', () => this.openSettingsModal());
            this.el.mainAvatar?.addEventListener('click', () => this.openAvatarModal());
            document.getElementById('tfOpenAvatarModalBtn')?.addEventListener('click', () => {
                this.closeModal('tfSettingsModal');
                this.openAvatarModal();
            });

            this.el.settingsForm?.addEventListener('submit', (e) => {
                e.preventDefault();
                this.handleSaveSettings();
            });

            this.el.avatarFileInput?.addEventListener('change', (e) => this.handleAvatarFileSelected(e));
            this.el.avatarUrlInput?.addEventListener('input', (e) => this.handleAvatarUrlInput(e));
            this.el.saveAvatarBtn?.addEventListener('click', () => this.handleSaveAvatar());
            this.el.removeAvatarBtn?.addEventListener('click', () => this.handleRemoveAvatar());

            // Delegated tıklamalar (Liste seçme, düzenleme, silme, kronometre, modal kapatma vb.)
            document.addEventListener('click', (e) => this.handleDelegatedClick(e));
            document.addEventListener('change', (e) => this.handleDelegatedChange(e));

            // ESC ile açık modalı kapatma
            document.addEventListener('keydown', (e) => {
                if (e.key === 'Escape') {
                    ['tfAvatarModal', 'tfSettingsModal', 'tfTaskModal'].forEach((id) => this.closeModal(id));
                }
            });
        }

        async handleDelegatedClick(e) {
            const closeBtn = e.target.closest('[data-close-modal]');
            if (closeBtn) {
                this.closeModal(closeBtn.dataset.closeModal);
                return;
            }

            if (e.target.classList.contains('tf-modal-backdrop')) {
                e.target.classList.remove('open');
                return;
            }

            const pwdBtn = e.target.closest('[data-toggle-pwd]');
            if (pwdBtn) {
                const input = document.getElementById(pwdBtn.dataset.togglePwd);
                if (input) {
                    const isPwd = input.type === 'password';
                    input.type = isPwd ? 'text' : 'password';
                    pwdBtn.textContent = isPwd ? '🙈' : '👁️';
                }
                return;
            }

            const selectListBtn = e.target.closest('[data-select-list]');
            if (selectListBtn) {
                const key = selectListBtn.dataset.selectList;
                this.selectList(key);
                return;
            }

            const suggestionBtn = e.target.closest('[data-suggest-list]');
            if (suggestionBtn) {
                await this.handleCreateList(suggestionBtn.dataset.suggestList);
                return;
            }

            const renameListBtn = e.target.closest('[data-rename-list]');
            if (renameListBtn) {
                const listId = parseInt(renameListBtn.dataset.renameList, 10);
                await this.handleRenameList(listId);
                return;
            }

            const deleteListBtn = e.target.closest('[data-delete-list]');
            if (deleteListBtn) {
                const listId = parseInt(deleteListBtn.dataset.deleteList, 10);
                await this.handleDeleteList(listId);
                return;
            }

            const timerBtn = e.target.closest('[data-toggle-timer]');
            if (timerBtn) {
                const taskId = parseInt(timerBtn.dataset.toggleTimer, 10);
                await this.handleToggleTimer(taskId, timerBtn);
                return;
            }

            const editTaskBtn = e.target.closest('[data-edit-task]');
            if (editTaskBtn) {
                const taskId = parseInt(editTaskBtn.dataset.editTask, 10);
                const task = this.state.tasks.find((t) => t.id === taskId);
                if (task) this.openTaskModal(task);
                return;
            }

            const deleteTaskBtn = e.target.closest('[data-delete-task]');
            if (deleteTaskBtn) {
                const taskId = parseInt(deleteTaskBtn.dataset.deleteTask, 10);
                await this.handleDeleteTask(taskId);
            }
        }

        async handleDelegatedChange(e) {
            const completeCb = e.target.closest('[data-complete-task]');
            if (completeCb) {
                const taskId = parseInt(completeCb.dataset.completeTask, 10);
                await this.handleToggleCompletion(taskId, completeCb.checked);
            }
        }

        // ==================== API YARDIMCILARI ====================

        async postJson(url, payload) {
            const response = await fetch(url, {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': NightsApp.getToken()
                },
                body: JSON.stringify(payload || {})
            });
            return await response.json();
        }

        notify(message, isError = false) {
            if (window.NightsApp && typeof window.NightsApp.notify === 'function') {
                window.NightsApp.notify(message, isError);
            }
        }

        // ==================== LİSTE İŞLEMLERİ ====================

        selectList(listKey) {
            this.state.selectedListKey = String(listKey || 'all');
            this.renderLists();
            this.renderHeaderAndStats();
            this.renderTasks();

            this.postJson('/Tasniflow/SelectList', { listKey: this.state.selectedListKey }).catch(() => {});
        }

        async handleCreateList(rawName) {
            const name = (rawName || '').trim();
            if (!name) return;

            try {
                const res = await this.postJson('/Tasniflow/CreateList', { name });
                if (!res.success) {
                    this.notify(res.message || 'Liste eklenemedi.', true);
                    return;
                }
                if (res.list) {
                    this.state.lists.push(res.list);
                    this.state.selectedListKey = String(res.list.id);
                }
                if (this.el.newListNameInput) this.el.newListNameInput.value = '';
                this.renderAll();
                this.notify(res.message || 'Liste oluşturuldu.');
            } catch {
                this.notify('Sunucu ile iletişim kurulamadı.', true);
            }
        }

        async handleRenameList(listId) {
            const current = this.state.lists.find((l) => l.id === listId);
            if (!current) return;

            const promptMsg = this.isEnglish ? 'Enter new list name:' : 'Yeni liste adını girin:';
            const nextName = prompt(promptMsg, current.name);
            if (nextName === null) return;

            const trimmed = nextName.trim();
            if (!trimmed || trimmed === current.name) return;

            try {
                const res = await this.postJson('/Tasniflow/RenameList', { id: listId, name: trimmed });
                if (!res.success) {
                    this.notify(res.message || 'Liste güncellenemedi.', true);
                    return;
                }
                current.name = res.list?.name || trimmed;
                this.state.tasks.forEach((t) => {
                    if (t.listId === listId) t.listName = current.name;
                });
                this.renderAll();
                this.notify(res.message || 'Liste güncellendi.');
            } catch {
                this.notify('Sunucu hatası oluştu.', true);
            }
        }

        async handleDeleteList(listId) {
            const msg = this.isEnglish
                ? 'Are you sure you want to delete this list and all tasks inside it?'
                : 'Bu listeyi ve içindeki tüm görevleri silmek istediğinizden emin misiniz?';
            if (!confirm(msg)) return;

            try {
                const res = await this.postJson('/Tasniflow/DeleteList', { id: listId });
                if (!res.success) {
                    this.notify(res.message || 'Liste silinemedi.', true);
                    return;
                }
                this.state.lists = this.state.lists.filter((l) => l.id !== listId);
                this.state.tasks = this.state.tasks.filter((t) => t.listId !== listId);
                if (this.state.selectedListKey === String(listId)) {
                    this.state.selectedListKey = 'all';
                }
                this.renderAll();
                this.notify(res.message || 'Liste silindi.');
            } catch {
                this.notify('Sunucu hatası oluştu.', true);
            }
        }

        async handleListsReordered() {
            const items = Array.from(this.el.customListsContainer.querySelectorAll('[data-list-id]'));
            const orderedIds = items.map((li) => parseInt(li.dataset.listId, 10)).filter((n) => !Number.isNaN(n));
            if (!orderedIds.length) return;

            const orderMap = new Map(orderedIds.map((id, idx) => [id, idx]));
            this.state.lists.sort((a, b) => (orderMap.get(a.id) ?? 0) - (orderMap.get(b.id) ?? 0));

            try {
                await this.postJson('/Tasniflow/ReorderLists', { orderedIds });
            } catch {
                this.notify('Liste sıralaması kaydedilemedi.', true);
            }
        }

        // ==================== GÖREV & ZAMANLAYICI İŞLEMLERİ ====================

        openTaskModal(task) {
            this.setFormMsg(this.el.taskModalMsg, '', '');
            this.populateTaskListDropdown(task ? task.listId : this.getDefaultListIdForNewTask());

            if (task) {
                this.el.taskModalTitle.textContent = this.el.taskModalTitle.dataset.titleEdit;
                this.el.taskId.value = String(task.id);
                this.el.taskTitle.value = task.title || '';
                this.el.taskContent.value = task.content || '';
                this.el.taskImportant.checked = !!task.isImportant;
                this.el.taskDaily.checked = !!task.isDaily;
                this.el.taskDuration.value = task.dailyDuration > 0 ? String(task.dailyDuration) : '';
                this.el.dailyDurationGroup.style.display = task.isDaily ? 'block' : 'none';
                this.el.taskDueDate.value = task.dueDateIso ? this.toLocalDateTimeInput(task.dueDateIso) : '';
            } else {
                this.el.taskModalTitle.textContent = this.el.taskModalTitle.dataset.titleAdd;
                this.el.taskForm.reset();
                this.el.taskId.value = '';
                this.populateTaskListDropdown(this.getDefaultListIdForNewTask());
                if (this.state.selectedListKey === 'important') {
                    this.el.taskImportant.checked = true;
                }
                this.el.dailyDurationGroup.style.display = 'none';
            }

            this.el.taskModal.classList.add('open');
            setTimeout(() => this.el.taskTitle?.focus(), 60);
        }

        getDefaultListIdForNewTask() {
            const parsed = parseInt(this.state.selectedListKey, 10);
            return !Number.isNaN(parsed) && parsed > 0 ? parsed : null;
        }

        populateTaskListDropdown(selectedListId) {
            const noListText = this.el.taskListSelect.dataset.noListLabel || 'Genel';
            let html = `<option value="">${this.escapeHtml(noListText)}</option>`;
            this.state.lists.forEach((l) => {
                const sel = selectedListId && Number(selectedListId) === l.id ? ' selected' : '';
                html += `<option value="${l.id}"${sel}>📁 ${this.escapeHtml(l.name)}</option>`;
            });
            this.el.taskListSelect.innerHTML = html;
        }

        async handleSaveTask() {
            const idVal = this.el.taskId.value ? parseInt(this.el.taskId.value, 10) : null;
            const listVal = this.el.taskListSelect.value ? parseInt(this.el.taskListSelect.value, 10) : null;
            const durationVal = this.el.taskDaily.checked && this.el.taskDuration.value
                ? parseInt(this.el.taskDuration.value, 10)
                : 0;
            const dueVal = this.el.taskDueDate.value ? new Date(this.el.taskDueDate.value).toISOString() : null;

            const payload = {
                id: idVal,
                title: this.el.taskTitle.value.trim(),
                content: this.el.taskContent.value.trim(),
                isImportant: this.el.taskImportant.checked,
                isDaily: this.el.taskDaily.checked,
                dailyDuration: Number.isNaN(durationVal) ? 0 : durationVal,
                dueDate: dueVal,
                listId: listVal
            };

            if (!payload.title) {
                this.setFormMsg(this.el.taskModalMsg, 'Görev adı boş bırakılamaz.', 'error');
                return;
            }

            this.el.saveTaskBtn.disabled = true;
            try {
                const res = await this.postJson('/Tasniflow/SaveTask', payload);
                if (!res.success || !res.task) {
                    this.setFormMsg(this.el.taskModalMsg, res.message || 'Görev kaydedilemedi.', 'error');
                    return;
                }

                const idx = this.state.tasks.findIndex((t) => t.id === res.task.id);
                if (idx >= 0) {
                    this.state.tasks[idx] = res.task;
                } else {
                    this.state.tasks.push(res.task);
                }

                this.closeModal('tfTaskModal');
                this.renderAll();
                this.notify(res.message || 'Görev kaydedildi.');
            } catch {
                this.setFormMsg(this.el.taskModalMsg, 'Sunucuyla iletişim kurulamadı.', 'error');
            } finally {
                this.el.saveTaskBtn.disabled = false;
            }
        }

        async handleToggleCompletion(taskId, completed) {
            try {
                const res = await this.postJson('/Tasniflow/ToggleTaskCompletion', { id: taskId, completed });
                if (!res.success || !res.task) {
                    this.notify(res.message || 'Görev durumu güncellenemedi.', true);
                    this.renderAll();
                    return;
                }
                this.replaceTaskInState(res.task);
                this.renderAll();
            } catch {
                this.notify('Sunucu hatası oluştu.', true);
                this.renderAll();
            }
        }

        async handleToggleTimer(taskId, buttonEl) {
            if (buttonEl) buttonEl.disabled = true;
            try {
                const res = await this.postJson('/Tasniflow/ToggleTaskTimer', { id: taskId });
                if (!res.success || !res.task) {
                    this.notify(res.message || 'Zamanlayıcı güncellenemedi.', true);
                    return;
                }
                this.replaceTaskInState(res.task);
                this.renderAll();
            } catch {
                this.notify('Sunucu hatası oluştu.', true);
            } finally {
                if (buttonEl) buttonEl.disabled = false;
            }
        }

        async handleDeleteTask(taskId) {
            const msg = this.isEnglish
                ? 'Are you sure you want to delete this task?'
                : 'Bu görevi silmek istediğinizden emin misiniz?';
            if (!confirm(msg)) return;

            try {
                const res = await this.postJson('/Tasniflow/DeleteTask', { id: taskId });
                if (!res.success) {
                    this.notify(res.message || 'Görev silinemedi.', true);
                    return;
                }
                this.state.tasks = this.state.tasks.filter((t) => t.id !== taskId);
                this.renderAll();
                this.notify(res.message || 'Görev silindi.');
            } catch {
                this.notify('Sunucu hatası oluştu.', true);
            }
        }

        async handleTasksReordered() {
            const items = Array.from(this.el.mainContainer.querySelectorAll('[data-task-id]'));
            const orderedIds = items.map((el) => parseInt(el.dataset.taskId, 10)).filter((n) => !Number.isNaN(n));
            if (!orderedIds.length) return;

            // Görünür görevlerin kendi aralarındaki sırasını güncelle
            const idPos = new Map(orderedIds.map((id, idx) => [id, idx]));
            const subsetOrders = this.state.tasks
                .filter((t) => idPos.has(t.id))
                .map((t) => t.order)
                .sort((a, b) => a - b);

            orderedIds.forEach((id, i) => {
                const found = this.state.tasks.find((t) => t.id === id);
                if (found) found.order = subsetOrders[i] ?? i;
            });
            this.state.tasks.sort((a, b) => (a.order || 0) - (b.order || 0));

            const allOrderedIds = this.state.tasks.map((t) => t.id);
            try {
                await this.postJson('/Tasniflow/ReorderTasks', { orderedIds: allOrderedIds });
            } catch {
                this.notify('Görev sıralaması kaydedilemedi.', true);
            }
        }

        replaceTaskInState(updatedTask) {
            const idx = this.state.tasks.findIndex((t) => t.id === updatedTask.id);
            if (idx >= 0) {
                this.state.tasks[idx] = updatedTask;
            }
        }

        // ==================== PROFİL & AVATAR ====================

        openSettingsModal() {
            this.setFormMsg(this.el.settingsMsg, '', '');
            this.el.settingsDisplayName.value = this.state.displayName || '';
            this.el.currentPassword.value = '';
            this.el.newPassword.value = '';
            this.el.settingsModal.classList.add('open');
        }

        async handleSaveSettings() {
            const payload = {
                displayName: this.el.settingsDisplayName.value.trim(),
                currentPassword: this.el.currentPassword.value,
                newPassword: this.el.newPassword.value
            };

            try {
                const res = await this.postJson('/Tasniflow/UpdateSettings', payload);
                if (!res.success) {
                    this.setFormMsg(this.el.settingsMsg, res.message || 'Güncelleme başarısız.', 'error');
                    return;
                }
                this.state.displayName = res.displayName || payload.displayName;
                this.state.initials = this.computeInitials(this.state.displayName);
                this.renderAvatarAndProfile();
                this.setFormMsg(this.el.settingsMsg, res.message || 'Ayarlar kaydedildi.', 'success');
                setTimeout(() => this.closeModal('tfSettingsModal'), 900);
            } catch {
                this.setFormMsg(this.el.settingsMsg, 'Sunucu hatası oluştu.', 'error');
            }
        }

        openAvatarModal() {
            this.selectedAvatarFile = null;
            if (this.el.avatarFileInput) this.el.avatarFileInput.value = '';
            if (this.el.avatarUrlInput) this.el.avatarUrlInput.value = '';
            this.setFormMsg(this.el.avatarMsg, '', '');
            this.renderAvatarPreview(this.state.avatarUrl);
            this.el.avatarModal.classList.add('open');
        }

        handleAvatarFileSelected(e) {
            const file = e.target.files && e.target.files[0];
            if (!file) return;

            if (file.size > 5 * 1024 * 1024) {
                this.setFormMsg(this.el.avatarMsg, 'Dosya boyutu 5MB sınırını aşıyor.', 'error');
                return;
            }

            this.selectedAvatarFile = file;
            if (this.el.avatarUrlInput) this.el.avatarUrlInput.value = '';
            this.setFormMsg(this.el.avatarMsg, '', '');

            const reader = new FileReader();
            reader.onload = (ev) => this.renderAvatarPreview(ev.target.result);
            reader.readAsDataURL(file);
        }

        handleAvatarUrlInput(e) {
            const url = (e.target.value || '').trim();
            this.selectedAvatarFile = null;
            if (this.el.avatarFileInput) this.el.avatarFileInput.value = '';

            if (url && url.startsWith('https://')) {
                this.renderAvatarPreview(url);
                this.setFormMsg(this.el.avatarMsg, '', '');
            } else if (!url) {
                this.renderAvatarPreview(this.state.avatarUrl);
            }
        }

        async handleSaveAvatar() {
            const urlVal = (this.el.avatarUrlInput?.value || '').trim();
            if (!this.selectedAvatarFile && !urlVal) {
                this.setFormMsg(this.el.avatarMsg, 'Lütfen bir dosya seçin veya HTTPS resim adresi girin.', 'error');
                return;
            }

            this.el.saveAvatarBtn.disabled = true;
            try {
                let res;
                if (this.selectedAvatarFile) {
                    const fd = new FormData();
                    fd.append('file', this.selectedAvatarFile);
                    fd.append('__RequestVerificationToken', NightsApp.getToken());
                    const resp = await fetch('/Tasniflow/UploadAvatar', { method: 'POST', body: fd });
                    res = await resp.json();
                } else {
                    res = await this.postJson('/Tasniflow/UpdateAvatarUrl', { url: urlVal });
                }

                if (!res.success) {
                    this.setFormMsg(this.el.avatarMsg, res.message || 'Profil resmi güncellenemedi.', 'error');
                    return;
                }

                this.state.avatarUrl = res.avatarUrl || null;
                this.renderAvatarAndProfile();
                this.renderAvatarPreview(this.state.avatarUrl);
                this.setFormMsg(this.el.avatarMsg, res.message || 'Profil resmi güncellendi!', 'success');
                setTimeout(() => this.closeModal('tfAvatarModal'), 900);
            } catch {
                this.setFormMsg(this.el.avatarMsg, 'Sunucu hatası oluştu.', 'error');
            } finally {
                this.el.saveAvatarBtn.disabled = false;
            }
        }

        async handleRemoveAvatar() {
            const msg = this.isEnglish ? 'Remove your profile image?' : 'Profil resminizi kaldırmak istiyor musunuz?';
            if (!confirm(msg)) return;

            try {
                const res = await this.postJson('/Tasniflow/RemoveAvatar', {});
                if (!res.success) {
                    this.setFormMsg(this.el.avatarMsg, res.message || 'Kaldırılamadı.', 'error');
                    return;
                }
                this.state.avatarUrl = null;
                this.renderAvatarAndProfile();
                this.renderAvatarPreview(null);
                this.setFormMsg(this.el.avatarMsg, res.message || 'Profil resmi kaldırıldı.', 'success');
                setTimeout(() => this.closeModal('tfAvatarModal'), 800);
            } catch {
                this.setFormMsg(this.el.avatarMsg, 'Sunucu hatası oluştu.', 'error');
            }
        }

        closeModal(id) {
            document.getElementById(id)?.classList.remove('open');
        }

        // ==================== CANLI ZAMANLAYICI (1 SANİYE HASSASİYET) ====================

        startMasterClock() {
            if (this.timerInterval) clearInterval(this.timerInterval);
            this.timerInterval = setInterval(() => this.tickOngoingTimers(), 1000);
        }

        getTaskTotalElapsedMs(task) {
            let total = Number(task.elapsedTimeMs || 0);
            if (task.status === 'ongoing' && task.startTimeIso) {
                const started = new Date(task.startTimeIso).getTime();
                if (!Number.isNaN(started)) {
                    total += Math.max(0, Date.now() - started);
                }
            }
            return total;
        }

        formatDurationMs(ms) {
            const totalSec = Math.max(0, Math.floor(ms / 1000));
            const hours = Math.floor(totalSec / 3600);
            const minutes = Math.floor((totalSec % 3600) / 60);
            const seconds = totalSec % 60;

            if (hours > 0) {
                return `${String(hours).padStart(2, '0')}:${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
            }
            return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
        }

        tickOngoingTimers() {
            this.state.tasks.forEach((task) => {
                if (task.status !== 'ongoing') return;
                const formatted = this.formatDurationMs(this.getTaskTotalElapsedMs(task));

                document.querySelectorAll(`[data-live-timer="${task.id}"]`).forEach((node) => {
                    node.textContent = formatted;
                });

                if (task.isDaily && task.dailyDuration > 0) {
                    const fillEl = document.querySelector(`[data-daily-progress="${task.id}"]`);
                    if (fillEl) {
                        const targetMs = task.dailyDuration * 60 * 1000;
                        const pct = Math.min(100, Math.round((this.getTaskTotalElapsedMs(task) / targetMs) * 100));
                        fillEl.style.width = `${pct}%`;
                    }
                }
            });
        }

        // ==================== RENDER KATMANI ====================

        renderAll() {
            this.recalculateListCounts();
            this.renderAvatarAndProfile();
            this.renderLists();
            this.renderSuggestions();
            this.renderHeaderAndStats();
            this.renderTasks();
            this.renderSidebars();
            this.initDragAndDrop();
        }

        recalculateListCounts() {
            const counts = new Map();
            this.state.tasks.forEach((t) => {
                if (t.listId) {
                    counts.set(t.listId, (counts.get(t.listId) || 0) + 1);
                }
            });
            this.state.lists.forEach((l) => {
                l.taskCount = counts.get(l.id) || 0;
            });
        }

        renderTodayDate() {
            if (!this.el.todayFormatted) return;
            try {
                this.el.todayFormatted.textContent = new Date().toLocaleDateString(this.culture, {
                    weekday: 'long',
                    year: 'numeric',
                    month: 'long',
                    day: 'numeric'
                });
            } catch {
                this.el.todayFormatted.textContent = new Date().toLocaleDateString();
            }
        }

        renderAvatarAndProfile() {
            if (this.el.usernameDisplay) {
                this.el.usernameDisplay.textContent = this.state.displayName;
            }
            if (this.el.mainAvatar) {
                if (this.state.avatarUrl) {
                    this.el.mainAvatar.innerHTML = `<img src="${this.escapeAttr(this.state.avatarUrl)}" alt="${this.escapeAttr(this.state.displayName)}" />`;
                } else {
                    this.el.mainAvatar.innerHTML = `<span>${this.escapeHtml(this.state.initials)}</span>`;
                }
            }
        }

        renderAvatarPreview(url) {
            if (!this.el.avatarModalPreview) return;
            if (url) {
                this.el.avatarModalPreview.innerHTML = `<img src="${this.escapeAttr(url)}" alt="Önizleme" />`;
            } else {
                this.el.avatarModalPreview.innerHTML = `<span>${this.escapeHtml(this.state.initials)}</span>`;
            }
        }

        renderLists() {
            // Sabit filtre aktifliği ve sayıları
            const nonDailyCount = this.state.tasks.length;
            const importantCount = this.state.tasks.filter((t) => t.isImportant).length;
            if (this.el.countAll) this.el.countAll.textContent = String(nonDailyCount);
            if (this.el.countImportant) this.el.countImportant.textContent = String(importantCount);

            this.el.staticLists?.querySelectorAll('[data-static-key]').forEach((li) => {
                li.classList.toggle('active', li.dataset.staticKey === this.state.selectedListKey);
            });

            if (!this.el.customListsContainer) return;

            if (this.state.lists.length === 0) {
                const emptyText = this.isEnglish ? 'No custom lists yet.' : 'Henüz özel liste oluşturmadınız.';
                this.el.customListsContainer.innerHTML = `<li class="tf-empty-box" style="padding: 0.75rem;">${emptyText}</li>`;
                return;
            }

            this.el.customListsContainer.innerHTML = this.state.lists.map((list) => {
                const isActive = this.state.selectedListKey === String(list.id);
                return `
                    <li class="tf-list-item ${isActive ? 'active' : ''}" data-list-id="${list.id}">
                        <button type="button" class="tf-list-btn" data-select-list="${list.id}">
                            <span class="tf-list-btn-label">📁 <span>${this.escapeHtml(list.name)}</span></span>
                            <span class="tf-count-pill">${list.taskCount || 0}</span>
                        </button>
                        <div class="tf-list-row-actions">
                            <button type="button" class="tf-icon-btn" data-rename-list="${list.id}" title="Adı Değiştir" aria-label="Liste adını değiştir">✎</button>
                            <button type="button" class="tf-icon-btn danger" data-delete-list="${list.id}" title="Listeyi Sil" aria-label="Listeyi sil">🗑️</button>
                        </div>
                    </li>
                `;
            }).join('');
        }

        renderSuggestions() {
            if (!this.el.suggestionsContainer) return;
            const existingLower = new Set(this.state.lists.map((l) => l.name.toLowerCase()));
            const unused = this.state.listSuggestions.filter((s) => !existingLower.has(s.toLowerCase())).slice(0, 4);

            if (unused.length === 0 || this.state.lists.length >= 8) {
                this.el.suggestionsContainer.innerHTML = '';
                return;
            }

            this.el.suggestionsContainer.innerHTML = unused.map((name) =>
                `<button type="button" class="tf-suggestion-chip" data-suggest-list="${this.escapeAttr(name)}">+ ${this.escapeHtml(name)}</button>`
            ).join('');
        }

        renderHeaderAndStats() {
            const total = this.state.tasks.length;
            const completed = this.state.tasks.filter((t) => t.completed).length;
            const ongoing = this.state.tasks.filter((t) => t.status === 'ongoing').length;
            const pending = this.state.tasks.filter((t) => !t.completed && t.status !== 'ongoing').length;
            const rate = total > 0 ? Math.round((completed / total) * 100) : 0;

            if (this.el.completionLabel) this.el.completionLabel.textContent = `%${rate}`;
            if (this.el.completionFraction) this.el.completionFraction.textContent = `${completed} / ${total}`;
            if (this.el.completionBar) this.el.completionBar.style.width = `${rate}%`;

            if (this.el.statPending) this.el.statPending.textContent = String(pending);
            if (this.el.statOngoing) this.el.statOngoing.textContent = String(ongoing);
            if (this.el.statCompleted) this.el.statCompleted.textContent = String(completed);

            if (this.el.currentViewTitle) {
                if (this.state.selectedListKey === 'all') {
                    this.el.currentViewTitle.textContent = this.isEnglish ? 'All Tasks' : 'Tüm Görevler';
                } else if (this.state.selectedListKey === 'important') {
                    this.el.currentViewTitle.textContent = this.isEnglish ? '⭐ Important Tasks' : '⭐ Önemli Görevler';
                } else {
                    const found = this.state.lists.find((l) => String(l.id) === this.state.selectedListKey);
                    this.el.currentViewTitle.textContent = found ? `📁 ${found.name}` : (this.isEnglish ? 'All Tasks' : 'Tüm Görevler');
                }
            }
        }

        matchesCurrentFilter(task) {
            if (this.state.selectedListKey === 'important' && !task.isImportant) {
                return false;
            } else if (this.state.selectedListKey !== 'all' && this.state.selectedListKey !== 'important') {
                const targetListId = parseInt(this.state.selectedListKey, 10);
                if (!Number.isNaN(targetListId) && task.listId !== targetListId) {
                    return false;
                }
            }

            if (this.state.searchQuery) {
                const q = this.state.searchQuery.toLowerCase();
                const inTitle = (task.title || '').toLowerCase().includes(q);
                const inContent = (task.content || '').toLowerCase().includes(q);
                if (!inTitle && !inContent) return false;
            }
            return true;
        }

        renderTasks() {
            // 1. Günlük Görevler Şeridi
            const dailyTasks = this.state.tasks.filter((t) => t.isDaily && this.matchesCurrentFilter(t));
            if (this.el.dailyCountBadge) this.el.dailyCountBadge.textContent = String(dailyTasks.length);

            if (dailyTasks.length === 0) {
                const msg = this.isEnglish ? 'No daily tasks in this view.' : 'Bu görünümde günlük görev bulunmuyor.';
                this.el.dailyContainer.innerHTML = `<div class="tf-empty-box" style="grid-column: 1 / -1; min-width: 260px;">${msg}</div>`;
            } else {
                this.el.dailyContainer.innerHTML = dailyTasks.map((task) => this.buildDailyCardHtml(task)).join('');
            }

            // 2. Ana Görev Listesi
            const mainTasks = this.state.tasks.filter((t) => !t.isDaily && this.matchesCurrentFilter(t));
            if (this.el.mainCountBadge) this.el.mainCountBadge.textContent = String(mainTasks.length);

            if (mainTasks.length === 0) {
                const msg = this.isEnglish
                    ? 'No tasks found here yet. Click "+ New Task" to add one.'
                    : 'Burada henüz görev bulunmuyor. "+ Yeni Görev" butonuyla ekleyebilirsiniz.';
                this.el.mainContainer.innerHTML = `<div class="tf-empty-box">${msg}</div>`;
            } else {
                this.el.mainContainer.innerHTML = mainTasks.map((task) => this.buildMainTaskHtml(task)).join('');
            }
        }

        buildDailyCardHtml(task) {
            const isOngoing = task.status === 'ongoing';
            const elapsedMs = this.getTaskTotalElapsedMs(task);
            const timeStr = this.formatDurationMs(elapsedMs);
            const btnLabel = isOngoing
                ? (this.isEnglish ? '⏸ Pause' : '⏸ Durdur')
                : (this.isEnglish ? '▶ Start' : '▶ Başlat');

            let progressHtml = '';
            if (task.dailyDuration > 0) {
                const targetMs = task.dailyDuration * 60 * 1000;
                const pct = Math.min(100, Math.round((elapsedMs / targetMs) * 100));
                progressHtml = `
                    <div class="tf-progress-track" title="Hedef: ${task.dailyDuration} dk">
                        <div class="tf-progress-fill" data-daily-progress="${task.id}" style="width: ${pct}%;"></div>
                    </div>
                `;
            }

            return `
                <article class="tf-daily-card ${task.completed ? 'completed' : ''} ${isOngoing ? 'ongoing' : ''}">
                    <div>
                        <div class="tf-daily-top">
                            <span class="tf-daily-title">
                                ${this.escapeHtml(task.title)}
                                ${task.isImportant ? '<span class="tf-star">⭐</span>' : ''}
                            </span>
                            <div style="display: inline-flex; gap: 0.15rem;">
                                <button type="button" class="tf-icon-btn" data-edit-task="${task.id}" title="Düzenle" aria-label="Görevi düzenle">✎</button>
                                <button type="button" class="tf-icon-btn danger" data-delete-task="${task.id}" title="Sil" aria-label="Görevi sil">🗑️</button>
                            </div>
                        </div>
                        ${task.content ? `<p class="tf-daily-desc" style="margin-top: 0.35rem;">${this.escapeHtml(task.content)}</p>` : ''}
                    </div>
                    ${progressHtml}
                    <div class="tf-daily-footer">
                        <div style="display: inline-flex; align-items: center; gap: 0.45rem;">
                            <input type="checkbox" class="tf-checkbox" style="margin-top: 0;" data-complete-task="${task.id}" ${task.completed ? 'checked' : ''} />
                            ${task.dailyDuration > 0 ? `<span class="tf-meta-badge">⏱ ${task.dailyDuration} dk</span>` : ''}
                        </div>
                        <div style="display: inline-flex; align-items: center; gap: 0.4rem;">
                            <button type="button" class="tf-timer-btn ${isOngoing ? 'is-running' : ''}" data-toggle-timer="${task.id}" aria-label="${isOngoing ? 'Zamanlayıcıyı duraklat' : 'Zamanlayıcıyı başlat'}">${btnLabel}</button>
                            <span class="tf-timer-readout" data-live-timer="${task.id}">${timeStr}</span>
                        </div>
                    </div>
                </article>
            `;
        }

        buildMainTaskHtml(task) {
            const isOngoing = task.status === 'ongoing';
            const elapsedMs = this.getTaskTotalElapsedMs(task);
            const showTimer = isOngoing || elapsedMs > 0;
            const timeStr = this.formatDurationMs(elapsedMs);
            const btnLabel = isOngoing
                ? (this.isEnglish ? '⏸ Pause' : '⏸ Durdur')
                : (this.isEnglish ? '▶ Start' : '▶ Başlat');

            let dueBadge = '';
            if (task.dueDateIso) {
                const dueDate = new Date(task.dueDateIso);
                const isOverdue = !task.completed && dueDate.getTime() < Date.now();
                const formattedDue = dueDate.toLocaleDateString(this.culture, {
                    day: '2-digit',
                    month: 'short',
                    hour: '2-digit',
                    minute: '2-digit'
                });
                dueBadge = `<span class="tf-meta-badge ${isOverdue ? 'overdue' : ''}">📅 ${this.escapeHtml(formattedDue)}</span>`;
            }

            const listBadge = task.listName
                ? `<span class="tf-meta-badge">📁 ${this.escapeHtml(task.listName)}</span>`
                : '';

            return `
                <div class="tf-task-item ${task.completed ? 'completed' : ''} ${task.isImportant ? 'important' : ''} ${isOngoing ? 'ongoing' : ''}" data-task-id="${task.id}">
                    <div class="tf-task-left">
                        <span class="tf-drag-handle" title="Sıralamak için sürükle">⋮⋮</span>
                        <input type="checkbox" class="tf-checkbox" data-complete-task="${task.id}" ${task.completed ? 'checked' : ''} />
                        <div class="tf-task-body">
                            <div class="tf-task-title">
                                ${this.escapeHtml(task.title)}
                                ${task.isImportant ? '<span class="tf-star">⭐</span>' : ''}
                            </div>
                            ${task.content ? `<div class="tf-task-content">${this.escapeHtml(task.content)}</div>` : ''}
                            <div class="tf-task-meta">
                                ${listBadge}
                                ${dueBadge}
                                ${showTimer ? `<span class="tf-timer-readout" data-live-timer="${task.id}">${timeStr}</span>` : ''}
                            </div>
                        </div>
                    </div>
                    <div class="tf-task-actions">
                        <button type="button" class="tf-timer-btn ${isOngoing ? 'is-running' : ''}" data-toggle-timer="${task.id}" aria-label="${isOngoing ? 'Zamanlayıcıyı duraklat' : 'Zamanlayıcıyı başlat'}">${btnLabel}</button>
                        <button type="button" class="tf-icon-btn" data-edit-task="${task.id}" title="Düzenle" aria-label="Görevi düzenle">✎</button>
                        <button type="button" class="tf-icon-btn danger" data-delete-task="${task.id}" title="Sil" aria-label="Görevi sil">🗑️</button>
                    </div>
                </div>
            `;
        }

        renderSidebars() {
            // Devam Eden Görevler
            const ongoing = this.state.tasks.filter((t) => t.status === 'ongoing');
            if (this.el.ongoingSideCount) this.el.ongoingSideCount.textContent = String(ongoing.length);

            if (ongoing.length === 0) {
                const msg = this.isEnglish ? 'No active timer running.' : 'Aktif çalışan görev yok.';
                this.el.ongoingSideList.innerHTML = `<li class="tf-empty-box">${msg}</li>`;
            } else {
                this.el.ongoingSideList.innerHTML = ongoing.map((task) => {
                    const timeStr = this.formatDurationMs(this.getTaskTotalElapsedMs(task));
                    return `
                        <li class="tf-side-item ongoing">
                            <span class="tf-side-item-title" title="${this.escapeAttr(task.title)}">${this.escapeHtml(task.title)}</span>
                            <span class="tf-timer-readout" data-live-timer="${task.id}">${timeStr}</span>
                            <button type="button" class="tf-icon-btn danger" data-toggle-timer="${task.id}" title="Duraklat" aria-label="Görevi duraklat">⏸</button>
                        </li>
                    `;
                }).join('');
            }

            // Biten Görevler
            const completed = this.state.tasks.filter((t) => t.completed);
            if (this.el.completedSideCount) this.el.completedSideCount.textContent = String(completed.length);

            if (completed.length === 0) {
                const msg = this.isEnglish ? 'No completed tasks yet.' : 'Henüz tamamlanan görev yok.';
                this.el.completedSideList.innerHTML = `<li class="tf-empty-box">${msg}</li>`;
            } else {
                this.el.completedSideList.innerHTML = completed.map((task) => {
                    const elapsedMs = this.getTaskTotalElapsedMs(task);
                    const durationBadge = elapsedMs > 0
                        ? `<span class="tf-count-pill">${this.formatDurationMs(elapsedMs)}</span>`
                        : '';
                    return `
                        <li class="tf-side-item">
                            <span class="tf-side-item-title" title="${this.escapeAttr(task.title)}">✅ ${this.escapeHtml(task.title)}</span>
                            ${durationBadge}
                        </li>
                    `;
                }).join('');
            }
        }

        initDragAndDrop() {
            if (!window.Sortable) return;

            if (this.listSortable) {
                this.listSortable.destroy();
                this.listSortable = null;
            }
            if (this.taskSortable) {
                this.taskSortable.destroy();
                this.taskSortable = null;
            }

            if (this.el.customListsContainer && this.state.lists.length > 1) {
                this.listSortable = new window.Sortable(this.el.customListsContainer, {
                    animation: 150,
                    ghostClass: 'tf-sortable-ghost',
                    onEnd: () => this.handleListsReordered()
                });
            }

            if (this.el.mainContainer && this.el.mainContainer.querySelectorAll('[data-task-id]').length > 1) {
                this.taskSortable = new window.Sortable(this.el.mainContainer, {
                    animation: 150,
                    handle: '.tf-drag-handle',
                    ghostClass: 'tf-sortable-ghost',
                    onEnd: () => this.handleTasksReordered()
                });
            }
        }

        // ==================== YARDIMCI METOTLAR ====================

        setFormMsg(el, text, type) {
            if (!el) return;
            el.textContent = text || '';
            el.className = text ? `tf-form-msg ${type}` : 'tf-form-msg';
        }

        computeInitials(name) {
            const clean = (name || '').trim();
            if (!clean) return 'TF';
            const parts = clean.split(/[\s._-]+/).filter(Boolean);
            if (parts.length >= 2) {
                return (parts[0][0] + parts[1][0]).toUpperCase();
            }
            return clean.substring(0, 2).toUpperCase();
        }

        toLocalDateTimeInput(isoStr) {
            const d = new Date(isoStr);
            if (Number.isNaN(d.getTime())) return '';
            const pad = (n) => String(n).padStart(2, '0');
            return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
        }

        escapeHtml(str) {
            return String(str ?? '')
                .replace(/&/g, '&amp;')
                .replace(/</g, '&lt;')
                .replace(/>/g, '&gt;')
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        escapeAttr(str) {
            return this.escapeHtml(str);
        }
    }

    document.addEventListener('DOMContentLoaded', () => {
        const dataScript = document.getElementById('tasniflow-initial-data');
        const rootEl = document.getElementById('tasniflowApp');
        if (!dataScript || !rootEl) return;

        try {
            const initialData = JSON.parse(dataScript.textContent || '{}');
            const app = new TasniflowWorkspace(initialData, rootEl.dataset.culture);
            app.init();
        } catch (err) {
            console.error('[Tasniflow] Başlatma hatası:', err);
        }
    });
})();
