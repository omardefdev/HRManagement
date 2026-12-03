// PLAN-61 (§1): a separation form offers the types the chosen employee's service regime allows, each with its notice, its evidence and its
// legal status, read from <div data-hr-separation-types="<url>">?employeeId=<id>. The chosen type shows its evidence field, the death's
// date, the notice exception's reason when the date is shorter than the notice, and the rule's legal status. The server checks it all again.
(function () {
    'use strict';

    var rules = {};

    function show(el, visible) {
        if (el) el.hidden = !visible;
    }

    function addDays(iso, days) {
        var d = new Date(iso + 'T00:00:00Z');
        d.setUTCDate(d.getUTCDate() + days);
        return d.toISOString().substring(0, 10);
    }

    // Damascus is UTC+3 all year: its date is the UTC date three hours on.
    function todayInDamascus() {
        return new Date(Date.now() + 3 * 3600 * 1000).toISOString().substring(0, 10);
    }

    function refresh(box) {
        var select = box.querySelector('[data-hr-separation-type]');
        var date = box.querySelector('[data-hr-separation-date]');
        var rule = select ? rules[select.value] : null;
        var evidence = box.querySelector('[data-hr-separation-evidence]');
        var evidenceDate = box.querySelector('[data-hr-separation-evidence-date]');
        var noticeReason = box.querySelector('[data-hr-separation-notice-reason]');
        var notice = box.querySelector('[data-hr-separation-notice]');
        var ruleBox = box.querySelector('[data-hr-separation-rule]');
        if (!rule) {
            show(evidence, false);
            show(evidenceDate, false);
            show(noticeReason, false);
            show(ruleBox, false);
            if (notice) notice.textContent = '';
            return;
        }
        show(evidence, !!rule.evidence);
        var label = box.querySelector('[data-hr-separation-evidence-label]');
        if (label && rule.evidenceLabel) label.textContent = rule.evidenceLabel;
        show(evidenceDate, rule.evidence === 'death_certificate');
        var shortNotice = false;
        if (notice) {
            if (rule.noticeDays > 0) {
                var earliest = addDays(box.getAttribute('data-hr-request-date') || todayInDamascus(), rule.noticeDays);
                notice.textContent = 'مهلة الإشعار ' + rule.noticeDays + ' يوماً: أقرب تاريخ نفاذ دون استثناء ' + earliest + '.';
                shortNotice = !!(date && date.value && date.value < earliest);
            } else {
                notice.textContent = 'لا مهلة إشعار لهذا النوع.';
            }
        }
        show(noticeReason, shortNotice);
        show(ruleBox, true);
        var status = box.querySelector('[data-hr-separation-status]');
        if (status) status.textContent = rule.legalStatusLabel;
        var source = box.querySelector('[data-hr-separation-source]');
        if (source) source.textContent = rule.source;
        var article = box.querySelector('[data-hr-separation-article]');
        if (article) article.textContent = rule.article;
    }

    function load(box, employeeId) {
        var select = box.querySelector('[data-hr-separation-type]');
        var regime = box.querySelector('[data-hr-separation-regime]');
        if (!select || !employeeId) {
            refresh(box);
            return;
        }
        var url = box.getAttribute('data-hr-separation-types');
        fetch(url + '?employeeId=' + encodeURIComponent(employeeId), {
            credentials: 'same-origin',
            headers: { Accept: 'application/json' }
        })
            .then(function (r) { return r.ok ? r.json() : null; })
            .then(function (answer) {
                if (!answer) return;
                if (!answer.ok) {
                    if (regime) regime.textContent = answer.error || '';
                    return;
                }
                var current = select.value;
                rules = {};
                select.innerHTML = '';
                (answer.types || []).forEach(function (t) {
                    rules[t.type] = t;
                    var option = document.createElement('option');
                    option.value = t.type;
                    option.textContent = t.name;
                    if (t.type === current) option.selected = true;
                    select.appendChild(option);
                });
                if (regime) regime.textContent = 'نظام الخدمة: ' + (answer.regimeName || '');
                refresh(box);
            })
            .catch(function () { /* the server checks the type on submit */ });
    }

    document.addEventListener('DOMContentLoaded', function () {
        document.querySelectorAll('[data-hr-separation-types]').forEach(function (box) {
            var source = document.getElementById(box.getAttribute('data-hr-employee-source') || 'EmployeeId');
            var select = box.querySelector('[data-hr-separation-type]');
            var date = box.querySelector('[data-hr-separation-date]');
            if (select) select.addEventListener('change', function () { refresh(box); });
            if (date) date.addEventListener('change', function () { refresh(box); });
            if (source) {
                source.addEventListener('change', function () { load(box, source.value); });
                if (source.value) load(box, source.value);
            }
        });
    });
})();
