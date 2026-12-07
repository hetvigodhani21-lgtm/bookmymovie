// Small progressive enhancements shared by all pages.
(() => {
    const root = document.documentElement;

    // Dark / light theme toggle (the saved choice is applied in <head> before first paint).
    document.querySelectorAll('[data-theme-toggle]').forEach((button) => button.addEventListener('click', () => {
        const next = root.getAttribute('data-bs-theme') === 'light' ? 'dark' : 'light';
        root.setAttribute('data-bs-theme', next);
        try { localStorage.setItem('bmm-theme', next); } catch { /* private mode: theme just isn't remembered */ }
    }));

    // <form data-confirm="Are you sure?"> asks before submitting.
    document.addEventListener('submit', (event) => {
        const form = event.target;
        if (form instanceof HTMLFormElement && form.dataset.confirm && !window.confirm(form.dataset.confirm)) {
            event.preventDefault();
        }
    });

    // <button data-print> prints the page (the print stylesheet keeps only the ticket).
    document.addEventListener('click', (event) => {
        if (event.target instanceof Element && event.target.closest('[data-print]')) {
            window.print();
        }
    });

    // Home hero: keep the poster thumbnails in sync and respect reduced-motion preferences.
    const hero = document.getElementById('hero-carousel');
    if (hero && window.bootstrap) {
        const thumbs = Array.from(document.querySelectorAll('[data-hero-thumb]'));
        hero.addEventListener('slide.bs.carousel', (event) => {
            thumbs.forEach((thumb, index) => thumb.classList.toggle('active', index === event.to));
        });
        if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
            window.bootstrap.Carousel.getOrCreateInstance(hero).pause();
        }
    }
})();
