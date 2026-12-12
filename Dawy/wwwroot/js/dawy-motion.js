(function () {
    'use strict';

    var prefersReducedMotion = false;
    try {
        prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    } catch (e) { }

    document.documentElement.classList.add('dawy-motion-ready');

    function highlightActiveNav() {
        var path = (window.location.pathname || '/').toLowerCase();
        var navLinks = document.querySelectorAll('.dawy-navbar .navbar-nav .nav-link[href]');
        var bestMatch = null;
        var bestLen = -1;

        navLinks.forEach(function (link) {
            var href = link.getAttribute('href');
            if (!href || href === '#') return;
            var clean = href.split('?')[0].toLowerCase();
            if (clean === '/') {
                if (path === '/' && bestLen < 1) {
                    bestMatch = link;
                    bestLen = 1;
                }
            } else if (path === clean || path.indexOf(clean + '/') === 0) {
                if (clean.length > bestLen) {
                    bestMatch = link;
                    bestLen = clean.length;
                }
            }
        });

        if (bestMatch) {
            bestMatch.classList.add('active');
            bestMatch.setAttribute('aria-current', 'page');
        }
    }

    function initRevealAnimations() {
        var candidates = [];
        var selectors = [
            '.dawy-hero-wrapper',
            '.dawy-features-bar',
            '.dawy-support-hero',
            '.dawy-feature-col',
            '.catalog-product-card',
            '.gate-card',
            '.dawy-stat-card',
            '.dawy-stats-strip',
            '.row > [class*="col-"] > .dawy-card'
        ];

        var seen = new Set();
        selectors.forEach(function (sel) {
            document.querySelectorAll(sel).forEach(function (el) {
                if (seen.has(el)) return;
                if (el.id === 'pharmacyMapCard') return;
                if (el.closest('.modal') || el.closest('.dropdown-menu')) return;
                seen.add(el);
                candidates.push(el);
            });
        });

        if (!candidates.length) return;

        candidates.forEach(function (el, idx) {
            el.classList.add('dawy-reveal');
            var delayMs = Math.min(idx % 6, 5) * 45;
            el.style.setProperty('--dawy-stagger', delayMs + 'ms');
        });

        if (prefersReducedMotion || typeof IntersectionObserver === 'undefined') {
            candidates.forEach(function (el) { el.classList.add('is-visible'); });
            return;
        }

        var observer = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (!entry.isIntersecting) return;
                entry.target.classList.add('is-visible');
                observer.unobserve(entry.target);
            });
        }, {
            rootMargin: '0px 0px 80px 0px',
            threshold: 0.01
        });

        candidates.forEach(function (el) {
            var rect = el.getBoundingClientRect();
            if (rect.top < window.innerHeight + 60) {
                el.classList.add('is-visible');
            } else {
                observer.observe(el);
            }
        });

        // Safety fallback so no card remains hidden on dynamic layout shifts
        setTimeout(function () {
            candidates.forEach(function (el) {
                var rect = el.getBoundingClientRect();
                if (rect.top < window.innerHeight + 120) {
                    el.classList.add('is-visible');
                }
            });
        }, 700);
    }

    function animateCounter(el) {
        if (el.dataset.dawyCounted === '1') return;
        el.dataset.dawyCounted = '1';

        var raw = (el.textContent || '').trim();
        var numeric = parseFloat(raw.replace(/[^\d.-]/g, ''));
        if (isNaN(numeric) || numeric <= 0 || prefersReducedMotion) {
            return;
        }

        var isInt = /^\d+$/.test(raw);
        var duration = 600;
        var start = null;

        function tick(ts) {
            if (start === null) start = ts;
            var elapsed = ts - start;
            var progress = Math.min(elapsed / duration, 1);
            var eased = 1 - Math.pow(1 - progress, 3);
            var current = numeric * eased;

            el.textContent = isInt ? Math.round(current).toString() : current.toFixed(2);

            if (progress < 1) {
                requestAnimationFrame(tick);
            } else {
                el.textContent = raw;
            }
        }

        el.textContent = isInt ? '0' : '0.00';
        requestAnimationFrame(tick);
    }

    function initKpiCounters() {
        var counters = document.querySelectorAll('[data-dawy-counter]');
        if (!counters.length) return;

        if (prefersReducedMotion || typeof IntersectionObserver === 'undefined') {
            return;
        }

        var observer = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (!entry.isIntersecting) return;
                animateCounter(entry.target);
                observer.unobserve(entry.target);
            });
        }, { threshold: 0.15 });

        counters.forEach(function (el) {
            observer.observe(el);
        });
    }

    function resetSubmitButtons() {
        document.querySelectorAll('form[data-dawy-submitting="1"]').forEach(function (form) {
            delete form.dataset.dawySubmitting;
        });
        document.querySelectorAll('.dawy-submit-spinner').forEach(function (sp) {
            sp.remove();
        });
        document.querySelectorAll('button[data-dawy-locked="1"]').forEach(function (btn) {
            btn.disabled = false;
            delete btn.dataset.dawyLocked;
        });
    }

    function initSmartFormFeedback() {
        document.addEventListener('submit', function (e) {
            var form = e.target;
            if (!form || form.tagName !== 'FORM') return;
            if (e.defaultPrevented) return;
            if ((form.getAttribute('method') || 'get').toLowerCase() !== 'post') return;
            if (form.hasAttribute('data-no-spinner')) return;

            if (!form.noValidate && typeof form.checkValidity === 'function' && !form.checkValidity()) {
                return;
            }

            if (window.jQuery && typeof window.jQuery.fn.valid === 'function') {
                var $form = window.jQuery(form);
                if ($form.data('validator') && !$form.valid()) {
                    return;
                }
            }

            if (form.dataset.dawySubmitting === '1') {
                e.preventDefault();
                return;
            }

            var btn = e.submitter && form.contains(e.submitter)
                ? e.submitter
                : form.querySelector('button[type="submit"].btn-teal, button[type="submit"].btn-success, button[type="submit"].btn-danger, button[type="submit"]:not([disabled])');

            form.dataset.dawySubmitting = '1';

            if (btn && btn.tagName === 'BUTTON' && !btn.disabled) {
                btn.dataset.dawyLocked = '1';
                if (!btn.querySelector('.dawy-submit-spinner')) {
                    var spinner = document.createElement('span');
                    spinner.className = 'spinner-border spinner-border-sm ms-2 dawy-submit-spinner';
                    spinner.setAttribute('role', 'status');
                    spinner.setAttribute('aria-hidden', 'true');
                    btn.insertBefore(spinner, btn.firstChild);
                }
                setTimeout(function () {
                    btn.disabled = true;
                }, 0);
            }
        });

        window.addEventListener('pageshow', resetSubmitButtons);
    }

    function refreshDynamicContent() {
        highlightActiveNav();
        initRevealAnimations();
        initKpiCounters();
    }

    // Exposed so SignalR-driven in-place page refreshes can re-arm motion
    // observers/counters on freshly swapped markup without a full reload.
    window.DawyMotion = window.DawyMotion || {};
    window.DawyMotion.refresh = refreshDynamicContent;

    document.addEventListener('DOMContentLoaded', function () {
        refreshDynamicContent();
        initSmartFormFeedback();
    });
})();
