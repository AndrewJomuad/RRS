/* RRS — shared front-end behaviour */
(function () {
    'use strict';

    // ---- Guest nav toggle ----
    var navToggle = document.getElementById('navToggle');
    var siteNav = document.getElementById('siteNav');
    if (navToggle && siteNav) {
        navToggle.addEventListener('click', function () {
            var open = siteNav.classList.toggle('open');
            navToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
        });
    }

    // ---- Staff sidebar ----
    var sidebar = document.getElementById('sidebar');
    var sidebarToggle = document.getElementById('sidebarToggle');
    var scrim = document.getElementById('scrim');
    function closeSidebar() {
        if (!sidebar) return;
        sidebar.classList.remove('open');
        if (scrim) scrim.classList.remove('show');
        if (sidebarToggle) sidebarToggle.setAttribute('aria-expanded', 'false');
    }
    if (sidebarToggle && sidebar) {
        sidebarToggle.addEventListener('click', function () {
            var open = sidebar.classList.toggle('open');
            if (scrim) scrim.classList.toggle('show', open);
            sidebarToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
        });
    }
    if (scrim) scrim.addEventListener('click', closeSidebar);
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') closeSidebar();
    });

    // ---- Date input guards: check-out must follow check-in ----
    document.querySelectorAll('[data-date-pair]').forEach(function (group) {
        var ci = group.querySelector('[data-checkin]');
        var co = group.querySelector('[data-checkout]');
        if (!ci || !co) return;

        function sync() {
            if (!ci.value) return;
            var min = new Date(ci.value);
            min.setDate(min.getDate() + 1);
            var minStr = min.toISOString().slice(0, 10);
            co.min = minStr;
            if (co.value && co.value <= ci.value) co.value = minStr;
        }
        ci.addEventListener('change', sync);
        sync();
    });

    // ---- Confirm dialogs ----
    document.querySelectorAll('form[data-confirm]').forEach(function (form) {
        form.addEventListener('submit', function (e) {
            if (!window.confirm(form.getAttribute('data-confirm'))) {
                e.preventDefault();
            }
        });
    });

    // ---- Submit-once guard ----
    document.querySelectorAll('form[data-once]').forEach(function (form) {
        form.addEventListener('submit', function () {
            var btn = form.querySelector('button[type="submit"]');
            if (btn && !btn.disabled) {
                btn.dataset.originalText = btn.innerHTML;
                btn.disabled = true;
                btn.innerHTML = '<span class="spinner"></span> Working…';
            }
        });
    });

    // ---- Auto-dismiss flash messages ----
    document.querySelectorAll('.alert[role="status"]').forEach(function (el) {
        setTimeout(function () {
            el.style.transition = 'opacity .4s ease';
            el.style.opacity = '0';
            setTimeout(function () { el.remove(); }, 420);
        }, 6000);
    });

    // ---- Countdown timers ----
    document.querySelectorAll('[data-countdown]').forEach(function (el) {
        var target = new Date(el.getAttribute('data-countdown')).getTime();
        var label = el.querySelector('[data-countdown-label]') || el;

        function tick() {
            var remaining = Math.max(0, Math.floor((target - Date.now()) / 1000));
            var m = Math.floor(remaining / 60);
            var s = remaining % 60;
            label.textContent = m + ':' + (s < 10 ? '0' : '') + s;
            el.classList.toggle('urgent', remaining <= 120);
            if (remaining <= 0) {
                clearInterval(timer);
                el.dispatchEvent(new CustomEvent('countdown:expired'));
            }
        }
        tick();
        var timer = setInterval(tick, 1000);
    });

    // ---- Room board polling (<= 30s) ----
    var board = document.querySelector('[data-board-poll]');
    if (board) {
        var interval = Math.min(30000, parseInt(board.getAttribute('data-board-poll'), 10) || 20000);
        setInterval(function () {
            if (document.hidden) return;
            fetch(window.location.href, { headers: { 'X-Requested-With': 'fetch' } })
                .then(function (r) { return r.ok ? r.text() : null; })
                .then(function (html) {
                    if (!html) return;
                    var doc = new DOMParser().parseFromString(html, 'text/html');
                    var fresh = doc.querySelector('[data-board-body]');
                    var current = document.querySelector('[data-board-body]');
                    if (fresh && current) current.innerHTML = fresh.innerHTML;
                })
                .catch(function () { /* silent — polling must never break the page */ });
        }, interval);
    }

    // ---- Copy to clipboard ----
    document.querySelectorAll('[data-copy]').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var text = btn.getAttribute('data-copy');
            navigator.clipboard.writeText(text).then(function () {
                var old = btn.innerHTML;
                btn.innerHTML = '<i class="bi bi-check2"></i> Copied';
                setTimeout(function () { btn.innerHTML = old; }, 1800);
            });
        });
    });
})();
