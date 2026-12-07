// Checkout: hold countdown, creating a payment order and driving the Razorpay window
// (or the development payment simulator when the fake gateway is active).
(() => {
    const root = document.getElementById('checkout');
    if (!root) return;

    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';
    const payButton = document.getElementById('pay-button');
    const message = document.getElementById('payment-message');
    const timerEl = document.getElementById('hold-timer');
    const fakePanel = document.getElementById('fake-panel');
    const expiredActions = document.getElementById('expired-actions');
    const deadline = Date.now() + (parseInt(root.dataset.remainingSeconds, 10) || 0) * 1000;
    let currentOrder = null;
    let expired = false;

    const post = (url, body) => fetch(url, {
        method: 'POST',
        credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token },
        body: body ? JSON.stringify(body) : null,
    });

    const readJson = (response) => response.json().catch(() => ({}));

    const show = (text, kind) => {
        message.textContent = text;
        message.className = `alert alert-${kind} small`;
        message.hidden = !text;
    };

    // Countdown -----------------------------------------------------------
    const tick = () => {
        const left = Math.max(0, Math.round((deadline - Date.now()) / 1000));
        timerEl.textContent = `${Math.floor(left / 60)}:${String(left % 60).padStart(2, '0')}`;
        timerEl.classList.toggle('text-danger', left <= 60);
        if (left === 0 && !expired) {
            expired = true;
            payButton.disabled = true;
            if (fakePanel) fakePanel.hidden = true;
            show('Your seat hold has expired. Please select your seats again.', 'warning');
            if (expiredActions) expiredActions.hidden = false;
        }
    };
    tick();
    setInterval(tick, 1000);

    // Payment ---------------------------------------------------------------
    const finish = (data) => {
        if (data.redirectUrl && (data.success || data.outcome === 'Refunded')) {
            window.location.assign(data.redirectUrl);
            return;
        }
        show(data.message || 'The payment could not be completed. Please try again.', data.success ? 'success' : 'danger');
        payButton.disabled = expired;
    };

    const verify = async (payload) => {
        show('Confirming your payment…', 'info');
        const response = await post(root.dataset.verifyUrl, payload);
        finish(await readJson(response));
    };

    const openRazorpay = (order) => {
        if (typeof window.Razorpay !== 'function') {
            show('Could not load Razorpay. Check your internet connection and try again.', 'danger');
            payButton.disabled = false;
            return;
        }

        const checkout = new window.Razorpay({
            key: order.key,
            amount: order.amount,
            currency: order.currency,
            name: order.name,
            description: order.description,
            order_id: order.orderId,
            prefill: {
                name: order.prefill.name,
                email: order.prefill.email,
                contact: order.prefill.contact || undefined,
            },
            theme: { color: order.themeColor },
            timeout: order.timeoutSeconds,
            modal: {
                confirm_close: true,
                ondismiss: () => { payButton.disabled = expired; },
            },
            handler: (response) => verify({
                orderId: order.orderId,
                paymentId: response.razorpay_payment_id,
                signature: response.razorpay_signature,
            }),
        });

        checkout.on('payment.failed', (response) => {
            const description = response?.error?.description || response?.error?.reason || 'Payment failed';
            show(`${description}. You can try again.`, 'danger');
            post(root.dataset.failedUrl, { orderId: order.orderId, description });
        });

        checkout.open();
    };

    payButton.addEventListener('click', async () => {
        payButton.disabled = true;
        show('', 'info');

        const response = await post(root.dataset.orderUrl);
        const data = await readJson(response);
        if (!response.ok) {
            show(data.error || 'Could not start the payment. Please try again.', 'danger');
            if (data.reload) setTimeout(() => window.location.reload(), 2500);
            else payButton.disabled = expired;
            return;
        }

        currentOrder = data;
        if (data.provider === 'Fake') {
            fakePanel.hidden = false;
            return;
        }
        openRazorpay(data);
    });

    document.querySelectorAll('[data-fake-outcome]').forEach((button) => button.addEventListener('click', async () => {
        if (!currentOrder) return;
        fakePanel.hidden = true;
        show('Processing…', 'info');
        const response = await post(root.dataset.fakeUrl, {
            orderId: currentOrder.orderId,
            succeed: button.dataset.fakeOutcome === 'success',
        });
        finish(await readJson(response));
    }));
})();
