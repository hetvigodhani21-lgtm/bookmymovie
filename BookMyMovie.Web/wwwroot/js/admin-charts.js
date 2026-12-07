// Hover / keyboard-focus tooltip for the dashboard column chart. Each column (the full-height
// slot, larger than the painted bar) is the hit target; values also live in the table view.
(() => {
    document.querySelectorAll('.viz-card').forEach((card) => {
        const tooltip = card.querySelector('.viz-tooltip');
        if (!tooltip) return;
        const value = tooltip.querySelector('strong');
        const label = tooltip.querySelector('.viz-tooltip-label');

        const show = (column) => {
            value.textContent = column.dataset.value ?? '';
            label.textContent = `${column.dataset.title ?? ''} · ${column.dataset.detail ?? ''}`;
            tooltip.hidden = false;

            const cardBox = card.getBoundingClientRect();
            const columnBox = column.getBoundingClientRect();
            const bar = column.querySelector('.viz-bar');
            const barTop = bar && bar.offsetHeight > 0 ? bar.getBoundingClientRect().top : columnBox.bottom;
            const half = tooltip.offsetWidth / 2;
            const centre = columnBox.left + columnBox.width / 2 - cardBox.left;
            tooltip.style.left = `${Math.min(Math.max(centre, half + 8), card.clientWidth - half - 8)}px`;
            tooltip.style.top = `${Math.max(barTop - cardBox.top - 10, tooltip.offsetHeight + 8)}px`;
        };

        const hide = () => { tooltip.hidden = true; };

        card.querySelectorAll('.viz-col').forEach((column) => {
            column.addEventListener('pointerenter', () => show(column));
            column.addEventListener('focus', () => show(column));
            column.addEventListener('pointerleave', hide);
            column.addEventListener('blur', hide);
        });
    });
})();
