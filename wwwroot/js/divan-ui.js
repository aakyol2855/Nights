/**
 * DİVAN - Arayüz, Tema ve Etkileşim Modülü
 * Sıfır Inline Script & Modüler Yapı
 */

document.addEventListener('DOMContentLoaded', () => {
    // 1. Tema Yönetimi (Karanlık / Aydınlık Mod Değişimi)
    const initThemeToggle = () => {
        const toggleButtons = document.querySelectorAll('#themeToggleBtn, .divan-theme-toggle');
        if (!toggleButtons.length) return;

        // Mevcut temayı oku veya varsayılan koyu temayı uygula
        const currentTheme = document.documentElement.getAttribute('data-theme') || localStorage.getItem('divan-theme') || 'dark';
        document.documentElement.setAttribute('data-theme', currentTheme);

        toggleButtons.forEach(btn => {
            btn.addEventListener('click', (e) => {
                e.preventDefault();
                const activeTheme = document.documentElement.getAttribute('data-theme') || 'dark';
                const nextTheme = activeTheme === 'dark' ? 'light' : 'dark';

                document.documentElement.setAttribute('data-theme', nextTheme);
                localStorage.setItem('divan-theme', nextTheme);
            });
        });
    };

    // 2. Kullanıcı Profil Menüsü Dropdown
    const initUserDropdown = () => {
        const userBtn = document.getElementById('userMenuToggleBtn');
        const userDropdown = document.getElementById('userMenuDropdown');

        if (userBtn && userDropdown) {
            userBtn.addEventListener('click', (e) => {
                e.stopPropagation();
                userBtn.setAttribute('aria-expanded', userDropdown.classList.toggle('show'));
            });

            // Sayfa dışına tıklandığında menüyü kapat
            document.addEventListener('click', (e) => {
                if (!userDropdown.contains(e.target) && !userBtn.contains(e.target)) {
                    userDropdown.classList.remove('show');
                    userBtn.setAttribute('aria-expanded', 'false');
                }
            });

            // ESC tuşuna basıldığında kapat
            document.addEventListener('keydown', (e) => {
                if (e.key === 'Escape') {
                    userDropdown.classList.remove('show');
                    userBtn.setAttribute('aria-expanded', 'false');
                }
            });
        }
    };

    // 3. Mobil Menü Aç/Kapat
    const initMobileMenu = () => {
        const mobileBtn = document.querySelector('[data-divan-toggle]');
        const menu = document.querySelector('.divan-menu');
        if (mobileBtn && menu) {
            mobileBtn.addEventListener('click', () => {
                mobileBtn.setAttribute('aria-expanded', menu.classList.toggle('show'));
            });
        }
    };

    // 4. Duyuru çubuğu: kapatılan duyuru, yönetici yenisini yazana kadar geri gelmez
    const initAnnouncement = () => {
        const bar = document.querySelector('[data-announcement]');
        if (!bar) return;
        const key = 'divan-announcement-closed';
        if (localStorage.getItem(key) === bar.dataset.announcement) bar.hidden = true;
        bar.querySelector('[data-announcement-close]')?.addEventListener('click', () => {
            localStorage.setItem(key, bar.dataset.announcement);
            bar.hidden = true;
        });
    };

    // Tüm modülleri başlat
    initThemeToggle();
    initUserDropdown();
    initMobileMenu();
    initAnnouncement();

    // 5. Parola Göster / Gizle Butonları (Giriş & Kayıt Ekranı)
    const initPasswordToggles = () => {
        const toggleBtns = document.querySelectorAll('[data-toggle-password]');
        toggleBtns.forEach(btn => {
            btn.addEventListener('click', () => {
                const targetId = btn.getAttribute('data-toggle-password');
                const input = document.getElementById(targetId);
                if (!input) return;

                const isPassword = input.getAttribute('type') === 'password';
                input.setAttribute('type', isPassword ? 'text' : 'password');
                btn.classList.toggle('active', isPassword);
            });
        });
    };
    initPasswordToggles();
});
