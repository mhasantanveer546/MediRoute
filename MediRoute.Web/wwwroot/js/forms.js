/* Small helpers for every form. The server still validates everything again. */

// Inputs marked data-digits accept digits only (phone numbers, quantities).
document.addEventListener('input', e => {
    const t = e.target;
    if (t instanceof HTMLInputElement && t.hasAttribute('data-digits')) {
        const cleaned = t.value.replace(/\D+/g, '');
        if (cleaned !== t.value) t.value = cleaned;
    }
});

// Forms marked data-once cannot be submitted twice by double clicking.
document.addEventListener('submit', e => {
    const form = e.target;
    if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-once')) return;
    setTimeout(() => {
        if (e.defaultPrevented) return;   // blocked by validation: leave the button usable
        form.querySelectorAll('[type=submit]').forEach(b => b.disabled = true);
    }, 0);
});

// "Show password" checkboxes: <input type="checkbox" data-show-password="#Password">
document.addEventListener('change', e => {
    const t = e.target;
    if (t instanceof HTMLInputElement && t.dataset.showPassword) {
        document.querySelectorAll(t.dataset.showPassword).forEach(i => { i.type = t.checked ? 'text' : 'password'; });
    }
});

// A "Failed" button needs a reason: <button data-needs-reason> next to <select name="reason">.
document.addEventListener('click', e => {
    const b = e.target instanceof Element ? e.target.closest('button[data-needs-reason]') : null;
    if (!b || !b.form) return;
    const select = b.form.querySelector('select[name=reason]');
    if (select && !select.value) {
        e.preventDefault();
        select.classList.add('input-validation-error');
        select.focus();
    }
});
