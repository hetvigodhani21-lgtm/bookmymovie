// Seat selection: enforces the seat limit and keeps the summary bar up to date.
// Without JavaScript the checkboxes still submit normally and the server validates everything.
(() => {
    const form = document.getElementById('seat-form');
    if (!form) return;

    const maxSeats = parseInt(form.dataset.maxSeats, 10) || 10;
    const inputs = Array.from(form.querySelectorAll('input.seat-input'));
    const labels = document.getElementById('selected-seats');
    const total = document.getElementById('selected-total');
    const submit = document.getElementById('seat-submit');
    if (!labels || !total || !submit) return;

    const money = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 2, minimumFractionDigits: 0 });
    let warningTimer;

    const warn = (message) => {
        labels.textContent = message;
        labels.classList.add('text-danger');
        clearTimeout(warningTimer);
        warningTimer = setTimeout(() => { labels.classList.remove('text-danger'); update(); }, 2200);
    };

    const update = () => {
        const selected = inputs.filter((input) => input.checked);
        const sum = selected.reduce((acc, input) => acc + parseFloat(input.dataset.price), 0);
        labels.textContent = selected.length
            ? `${selected.length} ${selected.length === 1 ? 'seat' : 'seats'}: ${selected.map((input) => input.dataset.label).join(', ')}`
            : 'No seats selected';
        total.textContent = money.format(sum);
        submit.disabled = selected.length === 0;
        submit.textContent = selected.length ? `Proceed · ${money.format(sum)}` : 'Proceed';
    };

    inputs.forEach((input) => input.addEventListener('change', () => {
        if (input.checked && inputs.filter((i) => i.checked).length > maxSeats) {
            input.checked = false;
            warn(`You can select up to ${maxSeats} seats.`);
            return;
        }
        update();
    }));

    form.addEventListener('submit', () => {
        submit.disabled = true;
        submit.textContent = 'Holding your seats…';
    });

    update();
})();
