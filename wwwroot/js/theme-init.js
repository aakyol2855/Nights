(function () {
    try {
        var saved = localStorage.getItem('divan-theme') || 'dark';
        document.documentElement.setAttribute('data-theme', saved);
    } catch (e) {
        document.documentElement.setAttribute('data-theme', 'dark');
    }
})();
