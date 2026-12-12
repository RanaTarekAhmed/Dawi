(function () {
    'use strict';

    var bellRoot = document.getElementById('notifBell');
    if (!bellRoot) return;

    var badge = document.getElementById('notifBadge');
    var pulseDot = document.getElementById('notifPulseDot');
    var bellIcon = document.getElementById('notifBellIcon');
    var list = document.getElementById('notifList');
    var toggle = document.getElementById('notifToggle');
    var markAll = document.getElementById('notifMarkAll');
    var toastContainer = document.getElementById('dawyToastContainer');
    var tokenInput = document.querySelector('#notifTokenForm input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : '';
    var hasLoadedDropdown = false;

    // Routes whose content is kept live via SignalR-driven in-place refresh.
    var LIVE_REFRESH_ROUTES = [
        '/admin',
        '/admin/products',
        '/admin/pharmacies',
        '/admin/aidrequests',
        '/admin/finance',
        '/inspection',
        '/collection',
        '/request/pharmacyrequests',
        '/request/myrequests',
        '/donation',
        '/payment',
        '/category'
    ];
    var LIVE_REFRESH_DEBOUNCE_MS = 600;
    var refreshTimer = null;
    var refreshInFlight = false;
    var refreshQueued = false;
    var refreshToastEl = null;

    function esc(s) {
        var d = document.createElement('div');
        d.textContent = s == null ? '' : String(s);
        return d.innerHTML;
    }

    function safeLocalLink(link) {
        if (typeof link !== 'string') return '';
        var trimmed = link.trim();
        if (!trimmed || trimmed[0] !== '/' || trimmed.indexOf('//') === 0) return '';
        return trimmed;
    }

    function formatDisplayDate(value) {
        if (!value) return '';
        if (typeof value === 'string' && /^\d{4}\/\d{2}\/\d{2}/.test(value)) {
            return value;
        }
        var d = new Date(value);
        if (isNaN(d.getTime())) return String(value);
        var pad = function (n) { return n < 10 ? '0' + n : String(n); };
        return d.getFullYear() + '/' + pad(d.getMonth() + 1) + '/' + pad(d.getDate()) +
               ' ' + pad(d.getHours()) + ':' + pad(d.getMinutes());
    }

    function normalizePath(path) {
        var p = (path || '/').toLowerCase();
        if (p.length > 1) p = p.replace(/\/+$/, '');
        return p || '/';
    }

    function isLiveRefreshRoute() {
        var path = normalizePath(window.location.pathname);
        for (var i = 0; i < LIVE_REFRESH_ROUTES.length; i++) {
            var route = LIVE_REFRESH_ROUTES[i];
            if (path === route || path.indexOf(route + '/') === 0) return true;
        }
        return false;
    }

    function isUserEngaged() {
        // Never overwrite a page while a dialog is open.
        if (document.querySelector('.modal.show') || document.querySelector('.modal-backdrop.show')) {
            return true;
        }

        var active = document.activeElement;
        if (!active || active === document.body || active === document.documentElement) {
            return false;
        }

        if (active.isContentEditable) return true;

        var tag = (active.tagName || '').toUpperCase();
        if (tag !== 'INPUT' && tag !== 'TEXTAREA' && tag !== 'SELECT') return false;
        return !!active.closest('form');
    }

    function getMainElement(root) {
        if (!root || !root.querySelector) return null;
        return root.querySelector('main[role="main"]') || root.querySelector('main');
    }

    function revealRefreshButton(toastEl) {
        if (!toastEl) return;
        var btn = toastEl.querySelector('.js-toast-refresh');
        if (btn) btn.classList.remove('d-none');
    }

    function restoreScrollPosition(x, y) {
        var docEl = document.documentElement;
        var previousBehavior = docEl.style.scrollBehavior;
        docEl.style.scrollBehavior = 'auto';

        window.scrollTo(x, y);
        requestAnimationFrame(function () {
            window.scrollTo(x, y);
            requestAnimationFrame(function () {
                docEl.style.scrollBehavior = previousBehavior;
            });
        });
    }

    function initBootstrapComponents(root) {
        if (!root || typeof bootstrap === 'undefined') return;

        if (bootstrap.Tooltip) {
            root.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(function (el) {
                if (!bootstrap.Tooltip.getInstance(el)) new bootstrap.Tooltip(el);
            });
        }

        if (bootstrap.Popover) {
            root.querySelectorAll('[data-bs-toggle="popover"]').forEach(function (el) {
                if (!bootstrap.Popover.getInstance(el)) new bootstrap.Popover(el);
            });
        }
    }

    function reapplyValidation(root) {
        try {
            if (window.jQuery && window.jQuery.validator && window.jQuery.validator.unobtrusive) {
                window.jQuery.validator.unobtrusive.parse(root);
            }
        } catch (e) { }
    }

    function collectPageScripts(doc) {
        var anchor = doc.getElementById('dawyPageScriptsAnchor');
        if (!anchor) return [];

        var scripts = doc.querySelectorAll('script');
        var pageScripts = [];
        for (var i = 0; i < scripts.length; i++) {
            // Node.DOCUMENT_POSITION_FOLLOWING === 4
            if (anchor.compareDocumentPosition(scripts[i]) & 4) {
                pageScripts.push(scripts[i]);
            }
        }
        return pageScripts;
    }

    function replayPageScripts(nextDoc) {
        var scripts = collectPageScripts(nextDoc);
        if (!scripts.length) return;

        // Drop previously replayed inline scripts so the DOM does not grow on
        // every refresh. Their side effects (listeners on the old markup) went
        // away with the swapped <main>.
        document.querySelectorAll('script[data-dawy-replayed="1"]').forEach(function (el) {
            el.remove();
        });

        scripts.forEach(function (source) {
            // External libraries were already loaded on the initial page load.
            if (source.getAttribute('src')) return;

            var script = document.createElement('script');
            script.setAttribute('data-dawy-replayed', '1');
            for (var i = 0; i < source.attributes.length; i++) {
                var attr = source.attributes[i];
                script.setAttribute(attr.name, attr.value);
            }
            script.text = source.text;
            document.body.appendChild(script);
        });
    }

    function performLiveRefresh(force) {
        return new Promise(function (resolve) {
            var currentMain = getMainElement(document);
            if (!currentMain) {
                resolve(false);
                return;
            }

            if (!force && (!isLiveRefreshRoute() || isUserEngaged())) {
                resolve(false);
                return;
            }

            var href = window.location.href;
            var scrollX = window.pageXOffset || document.documentElement.scrollLeft || 0;
            var scrollY = window.pageYOffset || document.documentElement.scrollTop || 0;

            fetch(href, {
                method: 'GET',
                credentials: 'same-origin',
                cache: 'no-store',
                headers: {
                    'X-Requested-With': 'XMLHttpRequest',
                    'Accept': 'text/html'
                }
            }).then(function (response) {
                if (!response.ok || response.redirected) throw new Error('Live refresh failed');
                return response.text();
            }).then(function (html) {
                if (window.location.href !== href) {
                    resolve(false);
                    return;
                }

                // The user may have started typing while the request was in flight.
                if (!force && (!isLiveRefreshRoute() || isUserEngaged())) {
                    resolve(false);
                    return;
                }

                var nextDoc = new DOMParser().parseFromString(html, 'text/html');
                var nextMain = getMainElement(nextDoc);
                var targetMain = getMainElement(document);
                if (!nextMain || !targetMain) {
                    resolve(false);
                    return;
                }

                var imported = document.importNode(nextMain, true);
                var animate = !document.hidden;
                try {
                    animate = animate && !window.matchMedia('(prefers-reduced-motion: reduce)').matches;
                } catch (e) { }

                if (animate) imported.classList.add('dawy-live-main-enter');

                targetMain.replaceWith(imported);

                if (animate) {
                    var markReady = function () {
                        imported.classList.add('dawy-live-main-ready');
                    };
                    requestAnimationFrame(markReady);
                    setTimeout(markReady, 80);
                }

                restoreScrollPosition(scrollX, scrollY);
                replayPageScripts(nextDoc);
                initBootstrapComponents(imported);
                reapplyValidation(imported);

                if (window.DawyMotion && typeof window.DawyMotion.refresh === 'function') {
                    window.DawyMotion.refresh();
                }

                try {
                    document.dispatchEvent(new CustomEvent('dawy:content-refreshed', {
                        detail: { root: imported }
                    }));
                } catch (e) { }

                resolve(true);
            }).catch(function () {
                // Fail silently: the notification toast/link remains usable.
                resolve(false);
            });
        });
    }

    function runQueuedRefresh() {
        if (!isLiveRefreshRoute()) return;

        if (isUserEngaged()) {
            revealRefreshButton(refreshToastEl);
            return;
        }

        if (refreshInFlight) {
            refreshQueued = true;
            return;
        }

        refreshInFlight = true;
        performLiveRefresh(false).then(function (ok) {
            refreshInFlight = false;

            if (!ok && isUserEngaged()) {
                revealRefreshButton(refreshToastEl);
            }

            if (refreshQueued) {
                refreshQueued = false;
                scheduleLiveRefresh(refreshToastEl);
            }
        });
    }

    function scheduleLiveRefresh(toastEl) {
        if (!isLiveRefreshRoute()) return;

        refreshToastEl = toastEl || refreshToastEl;

        if (isUserEngaged()) {
            revealRefreshButton(refreshToastEl);
            return;
        }

        clearTimeout(refreshTimer);
        refreshTimer = setTimeout(function () {
            refreshTimer = null;
            runQueuedRefresh();
        }, LIVE_REFRESH_DEBOUNCE_MS);
    }

    function readJson(response) {
        if (!response.ok) return Promise.reject(new Error(response.status));
        return response.json();
    }

    function post(url, body) {
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/x-www-form-urlencoded',
                'X-Requested-With': 'XMLHttpRequest',
                'RequestVerificationToken': token
            },
            body: body || ''
        });
    }

    function setBadgeCount(count) {
        var num = Math.max(0, parseInt(count, 10) || 0);
        if (num > 0) {
            badge.textContent = num > 99 ? '99+' : String(num);
            badge.classList.remove('d-none');
            badge.classList.add('dawy-notif-pulse');
            if (pulseDot) pulseDot.classList.remove('d-none');
        } else {
            badge.textContent = '0';
            badge.classList.add('d-none');
            badge.classList.remove('dawy-notif-pulse');
            if (pulseDot) pulseDot.classList.add('d-none');
        }
    }

    function triggerBellRing() {
        if (!bellIcon) return;
        bellIcon.classList.remove('dawy-bell-ring');
        void bellIcon.offsetWidth;
        bellIcon.classList.add('dawy-bell-ring');
    }

    if (bellIcon) {
        bellIcon.addEventListener('animationend', function () {
            bellIcon.classList.remove('dawy-bell-ring');
        });
    }

    function buildNotificationHtml(n, isLive) {
        var link = safeLocalLink(n.link);
        var dateText = formatDisplayDate(n.date || n.createdAt);
        var unreadClasses = n.isRead ? '' : 'bg-teal-light fw-bold';
        var liveClass = isLive ? ' dawy-notif-new-item' : '';

        return '<a href="#" class="dropdown-item border-bottom py-2 notif-item ' + unreadClasses + liveClass + '"' +
               ' data-id="' + esc(n.id) + '" data-link="' + esc(link) + '">' +
               '<div class="fw-bold small">' + esc(n.title) + '</div>' +
               '<div class="text-wrap small">' + esc(n.message) + '</div>' +
               '<small class="text-muted">' + esc(dateText) + '</small></a>';
    }

    function prependLiveNotification(payload) {
        if (!list) return;

        var emptyPlaceholder = list.querySelector('[data-notif-empty="1"]');
        if (emptyPlaceholder) {
            list.innerHTML = '';
        }

        // Remove any loading text if dropdown hadn't loaded yet
        if (!hasLoadedDropdown && !list.querySelector('.notif-item')) {
            list.innerHTML = '';
        }

        var existing = list.querySelector('.notif-item[data-id="' + String(payload.id) + '"]');
        if (existing) {
            existing.remove();
        }

        var wrapper = document.createElement('div');
        wrapper.innerHTML = buildNotificationHtml({
            id: payload.id,
            title: payload.title,
            message: payload.message,
            link: payload.link,
            isRead: false,
            createdAt: payload.createdAt
        }, true);

        if (wrapper.firstElementChild) {
            list.insertBefore(wrapper.firstElementChild, list.firstChild);
        }

        var items = list.querySelectorAll('.notif-item');
        if (items.length > 8) {
            for (var i = 8; i < items.length; i++) {
                items[i].remove();
            }
        }
    }

    function showLiveToast(payload, canManualRefresh) {
        if (!toastContainer || typeof bootstrap === 'undefined' || !bootstrap.Toast) return null;

        var link = safeLocalLink(payload.link);
        var toastEl = document.createElement('div');
        toastEl.className = 'toast dawy-live-toast';
        toastEl.setAttribute('role', 'alert');
        toastEl.setAttribute('aria-live', 'assertive');
        toastEl.setAttribute('aria-atomic', 'true');
        toastEl.setAttribute('dir', 'rtl');

        var actions = [];
        if (link) {
            actions.push('<a href="' + esc(link) + '" class="btn btn-teal btn-sm px-3 js-toast-open" data-id="' + esc(payload.id) + '">عرض التفاصيل</a>');
        }
        if (canManualRefresh) {
            actions.push('<button type="button" class="btn btn-outline-teal btn-sm px-3 js-toast-refresh d-none">تحديث البيانات الآن</button>');
        }

        var actionHtml = actions.length
            ? '<div class="mt-2 pt-2 border-top d-flex justify-content-end flex-wrap gap-2">' +
              actions.join('') +
              '</div>'
            : '';

        toastEl.innerHTML =
            '<div class="toast-header d-flex align-items-center justify-content-between gap-2">' +
                '<div class="d-flex align-items-center gap-2">' +
                    '<i class="bi bi-bell-fill text-teal"></i>' +
                    '<strong class="small">' + esc(payload.title) + '</strong>' +
                '</div>' +
                '<button type="button" class="btn-close m-0" data-bs-dismiss="toast" aria-label="إغلاق"></button>' +
            '</div>' +
            '<div class="toast-body small">' +
                '<div>' + esc(payload.message) + '</div>' +
                actionHtml +
            '</div>';

        var openBtn = toastEl.querySelector('.js-toast-open');
        if (openBtn) {
            openBtn.addEventListener('click', function (e) {
                e.preventDefault();
                var notifId = openBtn.getAttribute('data-id');
                var targetLink = openBtn.getAttribute('href');
                if (notifId) {
                    post('/Notification/MarkAsRead', 'id=' + encodeURIComponent(notifId))
                        .finally(function () {
                            if (targetLink) window.location.href = targetLink;
                        });
                } else if (targetLink) {
                    window.location.href = targetLink;
                }
            });
        }

        var refreshBtn = toastEl.querySelector('.js-toast-refresh');
        if (refreshBtn) {
            refreshBtn.addEventListener('click', function (e) {
                e.preventDefault();
                e.stopPropagation();

                refreshBtn.disabled = true;
                var originalLabel = refreshBtn.innerHTML;
                refreshBtn.innerHTML = '<span class="spinner-border spinner-border-sm ms-1" role="status" aria-hidden="true"></span> جاري التحديث...';

                performLiveRefresh(true).then(function (ok) {
                    if (!ok) {
                        refreshBtn.disabled = false;
                        refreshBtn.innerHTML = originalLabel;
                        window.location.reload();
                        return;
                    }

                    var toastInstance = bootstrap.Toast.getInstance(toastEl);
                    if (toastInstance) {
                        toastInstance.hide();
                    } else {
                        toastEl.remove();
                    }
                });
            });
        }

        toastContainer.appendChild(toastEl);
        var instance = new bootstrap.Toast(toastEl, { delay: 6500, autohide: true });
        toastEl.addEventListener('hidden.bs.toast', function () {
            toastEl.remove();
        });
        instance.show();
        return toastEl;
    }

    function refreshCount() {
        fetch('/Notification/UnreadCount', { credentials: 'same-origin' })
            .then(readJson)
            .then(function (d) {
                var count = typeof d === 'number' ? d : (d && d.count) || 0;
                setBadgeCount(count);
            })
            .catch(function () { });
    }

    function loadLatest() {
        fetch('/Notification/Latest', { credentials: 'same-origin' })
            .then(readJson)
            .then(function (items) {
                hasLoadedDropdown = true;
                if (!items.length) {
                    list.innerHTML = '<div class="text-center text-muted py-3" data-notif-empty="1">لا توجد إشعارات حتى الآن</div>';
                    return;
                }
                list.innerHTML = items.map(function (n) {
                    return buildNotificationHtml(n, false);
                }).join('');
            })
            .catch(function () {
                list.innerHTML = '<div class="text-center text-danger py-3">تعذر تحميل الإشعارات</div>';
            });
    }

    list.addEventListener('click', function (e) {
        var item = e.target.closest('.notif-item');
        if (!item) return;
        e.preventDefault();
        var link = safeLocalLink(item.getAttribute('data-link'));
        post('/Notification/MarkAsRead', 'id=' + encodeURIComponent(item.getAttribute('data-id')))
            .then(readJson)
            .then(function (res) {
                if (res && typeof res.unreadCount === 'number') {
                    setBadgeCount(res.unreadCount);
                }
                item.classList.remove('bg-teal-light', 'fw-bold');
            })
            .catch(function () { })
            .finally(function () {
                if (link) {
                    window.location.href = link;
                } else {
                    refreshCount();
                }
            });
    });

    if (markAll) {
        markAll.addEventListener('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            post('/Notification/MarkAllAsRead')
                .then(readJson)
                .then(function (res) {
                    setBadgeCount(res && typeof res.unreadCount === 'number' ? res.unreadCount : 0);
                    loadLatest();
                })
                .catch(function () { });
        });
    }

    if (toggle) {
        toggle.addEventListener('show.bs.dropdown', loadLatest);
    }

    // Initial persisted unread count on page load (handles offline missed alerts)
    refreshCount();

    // SignalR Real-Time Connection
    function startSignalR() {
        if (typeof signalR === 'undefined' || !signalR.HubConnectionBuilder) {
            return;
        }

        var connection = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/notifications')
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        connection.on('ReceiveNotification', function (payload) {
            if (!payload) return;
            if (typeof payload.unreadCount === 'number') {
                setBadgeCount(payload.unreadCount);
            } else {
                var current = parseInt(badge.textContent, 10) || 0;
                setBadgeCount(current + 1);
            }
            triggerBellRing();
            prependLiveNotification(payload);

            var canRefresh = isLiveRefreshRoute();
            var toastEl = showLiveToast(payload, canRefresh);
            if (canRefresh) {
                scheduleLiveRefresh(toastEl);
            }
        });

        connection.on('UnreadCountUpdated', function (payload) {
            if (!payload || typeof payload.unreadCount !== 'number') return;
            setBadgeCount(payload.unreadCount);
        });

        connection.onreconnected(function () {
            refreshCount();
        });

        function connectWithRetry() {
            connection.start().catch(function () {
                setTimeout(connectWithRetry, 5000);
            });
        }

        connectWithRetry();
    }

    startSignalR();
})();
