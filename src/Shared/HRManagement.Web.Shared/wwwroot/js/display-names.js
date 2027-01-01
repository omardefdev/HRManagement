(function (ui) {
    'use strict';

    var guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
    var maxBatch = 50;

    function lookupBase() {
        return document.body.getAttribute('data-lookup-base') || '/ui/hr-core';
    }

    function isGuid(text) {
        return guidPattern.test((text || '').trim());
    }

    function applyLabel(item, elements) {
        if (!item || !item.label) return;
        var text = item.sublabel ? item.label + ' — ' + item.sublabel : item.label;
        elements.forEach(function (el) { el.textContent = text; });
    }

    function groupElements(selector, attr) {
        var groups = new Map();
        document.querySelectorAll(selector).forEach(function (el) {
            var id = el.getAttribute(attr);
            if (!id) return;
            var key = id.toLowerCase();
            if (!groups.has(key)) groups.set(key, []);
            groups.get(key).push(el);
        });
        return groups;
    }

    function chunkIds(ids, size) {
        var chunks = [];
        for (var i = 0; i < ids.length; i += size) {
            chunks.push(ids.slice(i, i + size));
        }
        return chunks;
    }

    // PLAN-67 (D-67-3): user names come from the gateway (its own origin), not from HR.Core's lookup base.
    function userNamesBase() {
        return document.body.getAttribute('data-user-names-base') || '';
    }

    function applyUserName(item, elements) {
        if (!item || !item.label) return;
        elements.forEach(function (el) {
            el.textContent = item.label;
            el.removeAttribute('title');
        });
    }

    var loadingText = 'جاري التحميل...';
    var unavailableText = 'غير متاح';
    var oldValueText = 'قيمة قديمة';

    // PLAN-85 (P-8): what still says «loading» when the answer has come says that there is none, not «loading» for ever.
    function markUnavailable(id, elements) {
        elements.forEach(function (el) {
            var text = (el.textContent || '').trim();
            if (!text || isGuid(text) || text === loadingText) el.textContent = unavailableText;
        });
    }

    // Answers the ids the source does not hold; they are marked by «missing». No answer at all is null, and is marked as unavailable.
    function fetchBatch(path, ids, groups, options) {
        var headers = {
            Accept: 'application/json',
            'Content-Type': 'application/json'
        };
        if (options.token) headers.RequestVerificationToken = options.token;

        return fetch((options.base === undefined ? lookupBase() : options.base) + path, {
            method: 'POST',
            credentials: 'same-origin',
            headers: headers,
            body: JSON.stringify({ ids: ids })
        })
            .then(function (r) { return r.ok ? r.json() : null; })
            .catch(function () { return null; })
            .then(function (data) {
                if (!data || !data.items) {
                    ids.forEach(function (id) { (options.failed || markUnavailable)(id, groups.get(id)); });
                    return [];
                }
                var found = new Set();
                data.items.forEach(function (item) {
                    var key = String(item.id).toLowerCase();
                    var els = groups.get(key);
                    if (!els) return;
                    found.add(key);
                    (options.apply || applyLabel)(item, els);
                });
                var absent = ids.filter(function (id) { return !found.has(id); });
                absent.forEach(function (id) { (options.missing || markUnavailable)(id, groups.get(id)); });
                return absent;
            });
    }

    // The ids no source batch holds, all together.
    function hydrateBatch(path, groups, options) {
        var ids = Array.from(groups.keys());
        if (ids.length === 0) return Promise.resolve([]);
        return Promise.all(chunkIds(ids, maxBatch).map(function (chunk) {
            return fetchBatch(path, chunk, groups, options || {});
        })).then(function (absent) { return [].concat.apply([], absent); });
    }

    function leaveAsIs() { }

    // PLAN-67: the gateway's lookup is a POST that takes its antiforgery token, fetched once per page (same policy).
    function hydrateUserNames(groups, options) {
        if (groups.size === 0) return Promise.resolve([]);
        var base = userNamesBase();
        return fetch(base + '/api/user-names/token', { credentials: 'same-origin', headers: { Accept: 'application/json' } })
            .then(function (r) { return r.ok ? r.json() : null; })
            .catch(function () { return null; })
            .then(function (data) {
                return hydrateBatch('/api/user-names/by-ids', groups, {
                    base: base, apply: applyUserName, missing: options.missing, failed: options.failed, token: data && data.token
                });
            });
    }

    // An id of the old rows, of nobody any more: it says so, and its id is in the tooltip.
    function markOldValue(id, elements) {
        elements.forEach(function (el) {
            el.textContent = oldValueText;
            el.setAttribute('title', id);
        });
    }

    // PLAN-85 (P-8): a person of a form is an employee; the rows written before hold the id of a login.
    function hydratePersons(groups) {
        return hydrateBatch('/api/lookup/employees/by-ids', groups, { missing: leaveAsIs }).then(function (absent) {
            var logins = new Map();
            absent.forEach(function (id) { logins.set(id, groups.get(id)); });
            return hydrateUserNames(logins, { missing: markOldValue, failed: markUnavailable });
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        Promise.all([
            hydrateBatch('/api/lookup/employees/by-ids', groupElements('[data-hr-employee-id]', 'data-hr-employee-id')),
            hydrateBatch('/api/lookup/org-units/by-ids', groupElements('[data-hr-org-unit-id]', 'data-hr-org-unit-id')),
            hydratePersons(groupElements('[data-hr-person-id]', 'data-hr-person-id')),
            // An id the registry does not know keeps «مستخدم غير معروف» and its tooltip.
            hydrateUserNames(groupElements('[data-hr-user-id]', 'data-hr-user-id'), { missing: leaveAsIs, failed: leaveAsIs })
        ]);
    });
})(window.hrSharedUi || {});

