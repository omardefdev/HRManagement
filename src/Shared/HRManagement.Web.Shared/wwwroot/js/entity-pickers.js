window.hrSharedUi = window.hrSharedUi || {};

(function (ui) {
    'use strict';

    function lookupBase() {
        return document.body.getAttribute('data-lookup-base') || '/ui/hr-core';
    }

    function formatOption(item) {
        if (!item.sublabel) return item.label;
        return item.label + ' — ' + item.sublabel;
    }

    function escapeHtml(value) {
        return ui.escapeHtml ? ui.escapeHtml(value) : String(value == null ? '' : value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    /**
     * PLAN-85 (P-4): every picker of a record or a code is this one. What it offers, what it follows and what it says are attributes, written
     * by the <hr-picker> tag helper from the same declaration the server's check reads:
     *   data-hr-picker       the source: a name of SOURCES below;
     *   data-hr-kind         the kind of the reference (source "reference");
     *   data-hr-as-of        the name of the date field on which a code must be in force; today when absent or empty;
     *   data-hr-in-service   "true": people in service only;
     *   data-hr-depends-on   the name of the parent field (a hidden field of that name wins over a disabled one: a locked scope), or the
     *                        data-hr-field of a parent that is not posted;
     *   data-hr-param        the query parameter that carries the parent's value on every load;
     *   data-hr-empty-parent the text shown while the parent has no value (the picker is disabled meanwhile);
     *   data-hr-none         the text shown when the parent has a value and nothing fits it;
     *   data-hr-not-same-as  the name of the field whose value is not offered here;
     *   data-hr-choose-single "true": the one option that fits is chosen at once;
     *   data-hr-fills        the name of a text field that takes the chosen name (a picker that posts nothing);
     *   data-exclude-code    a value that is never offered.
     * When the parent changes, the picker drops its value and its loaded options and loads again (PLAN-84). A page rendered with both values
     * (after a post that failed) keeps the picker's value. The server checks the choice again, whatever happens here.
     */
    var OLD_VALUE = 'قيمة قديمة';
    // The text the server writes for a value whose name it does not read (HrPickerTagHelper.StoredValue).
    var STORED_VALUE = 'قيمة محفوظة';
    var UNREACHABLE = 'تعذّر تحميل الاسم، والقيمة محفوظة';
    var MORE_RESULTS = 'توجد نتائج أخرى: اكتب كلمة أخرى من الاسم';

    // min: the letters a search needs (0: the list opens by itself). one: the address of a single value. whole: the list is never cut, so a
    // value it does not hold is an old one.
    var SOURCES = {
        'employee': {
            path: '/api/lookup/employees', one: byId, min: 1,
            placeholder: 'ابحث عن موظف بالاسم...', empty: 'اكتب للبحث عن موظف...'
        },
        'org-unit': {
            path: '/api/lookup/org-units', one: byId, min: 2, opens: true,
            placeholder: 'ابحث عن وحدة تنظيمية...', empty: 'اكتب حرفين على الأقل للبحث عن وحدة...'
        },
        'job-catalog': {
            path: '/api/lookup/job-catalog', one: byId, min: 2, opens: true,
            placeholder: 'ابحث في دليل الوظائف...', empty: 'اكتب حرفين على الأقل للبحث في دليل الوظائف...'
        },
        'reference': {
            path: '/api/lookup/reference-data', one: referenceCode, min: 2, opens: true, code: true, dated: true,
            placeholder: 'ابحث في المرجع الوطني...', empty: 'اكتب حرفين على الأقل للبحث...'
        },
        'funded-position': {
            path: '/api/lookup/funded-positions', min: 2, opens: true, code: true,
            placeholder: 'ابحث برمز المنصب أو الوظيفة...', empty: 'لا منصب مطابقاً'
        },
        'regime-transition': {
            path: '/api/lookup/regime-transitions', min: 0, opens: true, whole: true,
            placeholder: 'اختر النظام الهدف...', empty: 'لا نظام يُسمح بالانتقال إليه'
        },
        'contract': {
            path: '/api/lookup/contracts', base: '/ui/hr-contracts', min: 0, opens: true, whole: true,
            placeholder: 'اختر العقد...', empty: 'لا عقد مطابقاً'
        },
        'issued-card': {
            path: '/api/lookup/issued-cards', base: '/ui/idcard', min: 0, opens: true, whole: true,
            placeholder: 'اختر البطاقة...', empty: 'لا بطاقة مطابقة'
        },
        // PLAN-85 (P-10): the grades of the scales in force on the change's day, from Payroll.
        'pay-grade': {
            path: '/api/lookup/pay-grades', base: '/ui/payroll', min: 0, opens: true, whole: true, dated: true,
            placeholder: 'اختر الدرجة...', empty: 'لا درجة في سلّم نافذ في هذا التاريخ'
        },
        // PLAN-81 (P-12): it asks Records.Archive itself, through the gateway; the page renders the item chosen so far.
        'archive-item': {
            path: '/api/lookup/archive-items', base: '/ui/records-archive', min: 1, opens: true,
            placeholder: 'ابحث بالمرجع أو العنوان...', empty: 'لا عنصر بهذا المرجع أو العنوان'
        }
    };

    // The names pages used before the kind had an attribute of its own.
    var REFERENCE_NAMES = { 'reference-grade': 'Grade', 'reference-job-classification': 'JobClassification' };

    function byId(selectEl, value) {
        return '/' + encodeURIComponent(value);
    }

    function referenceCode(selectEl, value) {
        return '/' + encodeURIComponent(kindOf(selectEl)) + '/' + encodeURIComponent(value) +
            '?asOf=' + encodeURIComponent(dayOf(selectEl)) + '&includeEnded=true';
    }

    function kindOf(selectEl) {
        return selectEl.getAttribute('data-hr-kind') || REFERENCE_NAMES[selectEl.getAttribute('data-hr-picker')] || '';
    }

    function sourceOf(selectEl) {
        var name = selectEl.getAttribute('data-hr-picker') || '';
        return SOURCES[REFERENCE_NAMES[name] ? 'reference' : name] || null;
    }

    /** The enabled field of a name wins; a field that is not posted is found by its data-hr-field. */
    function fieldOf(selectEl, name) {
        if (!name || !selectEl || !selectEl.form) return null;
        var quoted = name.replace(/\\/g, '\\\\').replace(/"/g, '\\"');
        var candidates = Array.prototype.slice.call(
            selectEl.form.querySelectorAll('[name="' + quoted + '"], [data-hr-field="' + quoted + '"]'));
        return candidates.filter(function (el) { return !el.disabled; })[0] || candidates[0] || null;
    }

    /** The day a code must be in force: the form's own date, else today on this clock. */
    function dayOf(selectEl) {
        var field = fieldOf(selectEl, selectEl.getAttribute('data-hr-as-of'));
        var day = field ? String(field.value || '').slice(0, 10) : '';
        if (/^\d{4}-\d{2}-\d{2}$/.test(day)) return day;
        var now = new Date();
        return now.getFullYear() + '-' + String(now.getMonth() + 1).padStart(2, '0') + '-' + String(now.getDate()).padStart(2, '0');
    }

    function dependencyOf(selectEl) {
        var name = selectEl ? selectEl.getAttribute('data-hr-depends-on') : null;
        var parent = fieldOf(selectEl, name);
        if (!parent) return null;
        return {
            parent: parent,
            param: selectEl.getAttribute('data-hr-param') || name,
            emptyText: selectEl.getAttribute('data-hr-empty-parent') || '',
            value: function () { return (parent.value || '').trim(); }
        };
    }

    function dependencyQuery(selectEl) {
        var dep = dependencyOf(selectEl);
        if (!dep) return '';
        return '&' + encodeURIComponent(dep.param) + '=' + encodeURIComponent(dep.value());
    }

    function dependencyMissing(selectEl) {
        var dep = dependencyOf(selectEl);
        return !!dep && !dep.value();
    }

    /** What the closed field says while it holds nothing (the search box stands in the list, so both are written). */
    function showPlaceholder(ts, text) {
        if (ts.control_input) ts.control_input.setAttribute('placeholder', text);
        var shown = ts.control ? ts.control.querySelector('.items-placeholder') : null;
        if (shown) shown.setAttribute('placeholder', text);
    }

    ui.bindDependentPicker = function (selectEl, ts) {
        var dep = dependencyOf(selectEl);
        if (!dep || !ts) return;
        var placeholder = selectEl.getAttribute('data-placeholder') || ts.settings.placeholder || '';

        // What the answer told beside the field (the present regime) belongs to the parent that was asked about.
        var told = document.getElementById(selectEl.getAttribute('data-hr-present') || '');
        var untold = told ? told.textContent : '';

        function sync() {
            if (told && !dep.value()) told.textContent = untold;
            // A closed field is not posted: one that holds an old value stays open, so that a save which leaves it alone keeps it.
            if (dep.value() || ts.getValue()) {
                ts.enable();
                showPlaceholder(ts, placeholder);
            } else {
                ts.disable();
                showPlaceholder(ts, dep.emptyText);
            }
        }

        dep.parent.addEventListener('change', function () {
            // Not silent when it held something: a field that follows this one follows the change too.
            ts.clear(!ts.getValue());
            forgetAnswers(ts);
            sync();
            if (dep.value()) ts.load('');
        });
        sync();
    };

    /** Drops what was loaded; the chosen value stays. */
    function forgetAnswers(ts) {
        ts.hrAnswers = {};
        ts.clearOptions();
        ts.loadedSearches = {};
    }

    /** The last line of an open list: there is more than it shows. */
    function sayMore(ts, more) {
        if (!ts || !ts.dropdown) return;
        var line = ts.dropdown.querySelector('.hr-picker-more');
        if (!line) {
            line = document.createElement('div');
            line.className = 'hr-picker-more text-muted small border-top px-2 py-1 d-none';
            line.setAttribute('aria-live', 'polite');
            line.textContent = MORE_RESULTS;
            ts.dropdown.appendChild(line);
        }
        line.classList.toggle('d-none', !more);
    }

    function getJson(url) {
        return fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } });
    }

    function optionOf(item, isCode) {
        return {
            value: isCode && item.code ? item.code : item.id,
            label: item.label,
            sublabel: [item.sublabel, item.above].filter(Boolean).join(' — '),
            text: formatOption(item)
        };
    }

    function renderers(source, noneText) {
        return {
            option: function (data, escape) {
                return '<div><span>' + escape(data.label || data.text) + '</span>' +
                    (data.sublabel ? ' <small class="text-muted">' + escape(data.sublabel) + '</small>' : '') +
                    '</div>';
            },
            item: function (data, escape) {
                return '<div>' + escape(data.shown || data.text || data.value) + '</div>';
            },
            no_results: function () {
                return '<div class="no-results px-2 py-1">' + escapeHtml(noneText()) + '</div>';
            }
        };
    }

    function getSelectedOptionText(selectEl) {
        if (!selectEl || selectEl.selectedIndex < 0) return '';
        var opt = selectEl.options[selectEl.selectedIndex];
        if (!opt) return '';
        return (opt.textContent || opt.text || opt.value || '').trim();
    }

    function normalizeEmptyOption(selectEl) {
        var emptyOpt = selectEl.querySelector('option[value=""]');
        if (emptyOpt) emptyOpt.textContent = '';
    }

    /** Whether the page wrote a name for the value, and not the value itself or the neutral text. */
    function named(text, value) {
        return !!text && text !== value && text !== STORED_VALUE;
    }

    /** Writes how the chosen value reads, without choosing again. */
    function showSelected(ts, value, text) {
        if (ts.getValue() !== value) return;
        var option = ts.options[value];
        ts.updateOption(value, {
            value: value, text: text, shown: text,
            label: option && option.label ? option.label : text, sublabel: option ? option.sublabel : ''
        });
    }

    /**
     * What a page was rendered with: its name; «قيمة قديمة» when it names nothing; the name with the mark when it is no longer in force or
     * the person has left. When it cannot be asked, the page says so and keeps the value.
     */
    function describeSelected(selectEl, ts, source) {
        var value = ts.getValue();
        if (!value || !source.one) return;
        var rendered = getSelectedOptionText(selectEl);
        getJson((source.base || lookupBase()) + source.path + source.one(selectEl, value))
            .then(function (r) {
                if (r.status === 404) {
                    showSelected(ts, value, source.code ? value + ' — ' + OLD_VALUE : OLD_VALUE);
                    return null;
                }
                if (!r.ok) throw new Error('lookup failed');
                return r.json();
            })
            .then(function (item) {
                if (!item) return;
                var old = item.inForce === false ||
                    (item.inService === false && selectEl.getAttribute('data-hr-in-service') === 'true');
                var text = source.code ? item.label : formatOption(item);
                showSelected(ts, value, old ? item.label + ' — ' + OLD_VALUE : text);
            })
            .catch(function () {
                showSelected(ts, value, named(rendered, value) ? rendered : UNREACHABLE);
            });
    }

    /** The general picker. extra: settings of the one that needs more (the job's). */
    ui.initPicker = function (selectEl, extra) {
        if (!selectEl || selectEl.tomselect || typeof TomSelect === 'undefined') return;
        var source = sourceOf(selectEl);
        if (!source) return;
        normalizeEmptyOption(selectEl);
        var placeholder = selectEl.getAttribute('data-placeholder') || source.placeholder;
        var excluded = (selectEl.getAttribute('data-exclude-code') || '').trim().toLowerCase();
        var rendered = getSelectedOptionText(selectEl);
        var renderedValue = selectEl.value;
        var ts;

        function noneText() {
            var dep = dependencyOf(selectEl);
            return (dep && dep.value() && selectEl.getAttribute('data-hr-none')) || source.empty;
        }

        function addressOf(query) {
            var url = (source.base || lookupBase()) + source.path + '?q=' + encodeURIComponent(query || '') + '&page=1&pageSize=30';
            if (source.path === SOURCES.reference.path)
                url += '&kind=' + encodeURIComponent(kindOf(selectEl));
            if (source.dated) url += '&asOf=' + encodeURIComponent(dayOf(selectEl));
            if (selectEl.getAttribute('data-hr-in-service') === 'true') url += '&inService=true';
            if (selectEl.getAttribute('data-hr-include-ended') === 'true') url += '&includeEnded=true';
            return url + dependencyQuery(selectEl);
        }

        function fits(option) {
            var other = fieldOf(selectEl, selectEl.getAttribute('data-hr-not-same-as'));
            var value = String(option.value || '').toLowerCase();
            return value !== excluded && !(other && other.value && other.value.toLowerCase() === value);
        }

        function showMore() {
            if (!ts || !ts.dropdown) return;
            var answer = (ts.hrAnswers || {})[ts.lastValue || ''];
            sayMore(ts, !!(answer && answer.more));
        }

        function load(query, callback) {
            var self = this;
            if (dependencyMissing(selectEl)) {
                callback([]);
                return;
            }
            var asked = addressOf(query);
            getJson(asked)
                .then(function (r) {
                    if (!r.ok) throw new Error('lookup failed');
                    return r.json();
                })
                .then(function (data) {
                    // The parent or the date changed while this was on its way: its answer is of no use.
                    if (asked !== addressOf(query)) {
                        callback([]);
                        return;
                    }
                    var options = (data.items || []).map(function (x) { return optionOf(x, source.code); }).filter(fits);
                    var held = {};
                    options.forEach(function (o) { held[o.value] = true; });
                    self.hrAnswers = self.hrAnswers || {};
                    self.hrAnswers[query || ''] = { held: held, more: data.hasMore === true };
                    callback(options);
                    showMore();
                    if (!query) settle(self, options, data);
                })
                .catch(function () {
                    ui.handleAjaxError({ status: 0 });
                    callback();
                });
        }

        /** After the whole first list: the single option that fits, or the sentence that says there is none, or the old value's mark. */
        function settle(self, options, data) {
            var present = selectEl.getAttribute('data-hr-present');
            var shown = present ? document.getElementById(present) : null;
            if (shown) shown.textContent = data.presentRegime || shown.getAttribute('data-hr-none') || '';
            var value = self.getValue();
            if (value) {
                if (source.whole && !data.hasMore && !(self.hrAnswers[''].held[value])) {
                    // The name the page wrote, or the one this list gave when it was chosen from it on another day.
                    var option = self.options[value];
                    var name = named(rendered, value) && renderedValue === value ? rendered : option && option.label;
                    showSelected(self, value, named(name, value) && name.indexOf(OLD_VALUE) < 0 ? name + ' — ' + OLD_VALUE : OLD_VALUE);
                }
                return;
            }
            var none = selectEl.getAttribute('data-hr-none');
            if (dependencyOf(selectEl)) showPlaceholder(self, options.length === 0 && none ? none : placeholder);
            if (selectEl.getAttribute('data-hr-choose-single') !== 'true' || data.hasMore) return;
            if (options.length === 1) self.setValue(options[0].value);
        }

        var config = {
            valueField: 'value',
            labelField: 'text',
            searchField: ['text', 'label', 'sublabel'],
            placeholder: placeholder,
            allowEmptyOption: true,
            maxOptions: 50,
            plugins: ['dropdown_input'],
            preload: source.opens ? true : false,
            load: load,
            shouldLoad: function (query) {
                return query.length === 0 ? !!source.opens : query.length >= source.min;
            },
            // What the server answered to a search is what the search shows: it knows the letters that are written in more than one way.
            score: function (query) {
                var answer = (this.hrAnswers || {})[query];
                if (answer) return function (item) { return answer.held[item.value] ? 1 : 0; };
                return this.sifter.getScoreFunction(query, this.getSearchOptions());
            },
            render: renderers(source, noneText),
            onType: showMore,
            onDropdownOpen: function () {
                var input = this.dropdown.querySelector('.dropdown-input');
                if (input) {
                    input.setAttribute('placeholder', placeholder);
                    input.focus();
                }
                showMore();
            }
        };
        Object.keys(extra || {}).forEach(function (key) { config[key] = extra[key]; });
        ts = new TomSelect(selectEl, config);

        var fills = selectEl.getAttribute('data-hr-fills');
        if (fills) {
            ts.on('change', function (value) {
                var field = fieldOf(selectEl, fills);
                if (!field || !value || !ts.options[value]) return;
                field.value = ts.options[value].label;
                field.dispatchEvent(new Event('input', { bubbles: true }));
                field.dispatchEvent(new Event('change', { bubbles: true }));
            });
        }

        describeSelected(selectEl, ts, source);
        ui.bindDependentPicker(selectEl, ts);

        // The list is another one on another day, and without the value another field took.
        [fieldOf(selectEl, selectEl.getAttribute('data-hr-as-of')), fieldOf(selectEl, selectEl.getAttribute('data-hr-not-same-as'))]
            .filter(Boolean)
            .forEach(function (field) {
                field.addEventListener('change', function () {
                    forgetAnswers(ts);
                    describeSelected(selectEl, ts, source);
                    if (source.opens && !dependencyMissing(selectEl)) ts.load('');
                });
            });
        return ts;
    };

    /** Chooses a value a script knows, and lets the picker read its name. */
    ui.setPickerValue = function (selectEl, value) {
        if (!selectEl || !value) return;
        if (!selectEl.tomselect) {
            selectEl.value = value;
            return;
        }
        var ts = selectEl.tomselect;
        if (!ts.options[value]) ts.addOption({ value: value, text: value, label: value });
        ts.setValue(value);
        describeSelected(selectEl, ts, sourceOf(selectEl) || {});
    };

    // The names the pages' own scripts call.
    ui.initEmployeePicker = function (selectEl) { return ui.initPicker(selectEl); };
    ui.initOrgUnitPicker = function (selectEl) { return ui.initPicker(selectEl); };
    ui.initArchiveItemPicker = function (selectEl) { return ui.initPicker(selectEl); };
    ui.initReferenceDataPicker = function (selectEl, kind) {
        if (selectEl && kind && !selectEl.getAttribute('data-hr-kind')) selectEl.setAttribute('data-hr-kind', kind);
        return ui.initPicker(selectEl);
    };

    /**
     * PLAN-84 (P-4): under the grade, the grade's name once a job is chosen — or, when the reference refuses the grade, the server's own
     * sentence in the form's error style, before any post. The elements are optional: a form without them is unchanged.
     */
    function showGradeStatus(form, item) {
        if (!form) return;
        var nameEl = form.querySelector('[data-hr-grade-name]');
        var issueEl = form.querySelector('[data-hr-grade-issue]');
        var issue = item && item.gradeIssue ? String(item.gradeIssue) : '';
        var name = item && !issue && item.gradeNameAr ? String(item.gradeNameAr) : '';
        if (nameEl) nameEl.textContent = name ? 'الدرجة: ' + name : '';
        if (issueEl) {
            issueEl.textContent = issue;
            issueEl.classList.toggle('d-none', !issue);
        }
    }

    /** The field of the grade beside a job: the one of the same prefix («NewLine.JobCatalogEntryId», «NewLine.GradeCode»). */
    function gradeFieldOf(selectEl) {
        var name = selectEl.getAttribute('name') || '';
        var prefix = name.indexOf('.') < 0 ? '' : name.slice(0, name.lastIndexOf('.') + 1);
        return fieldOf(selectEl, prefix + 'GradeCode');
    }

    ui.initJobCatalogPicker = function (selectEl) {
        if (!selectEl || selectEl.tomselect || typeof TomSelect === 'undefined') return;
        var form = selectEl.form;
        var gradeInput = gradeFieldOf(selectEl);

        function readJob(value, then) {
            getJson(lookupBase() + '/api/lookup/job-catalog/' + encodeURIComponent(value))
                .then(function (r) { return r.ok ? r.json() : null; })
                .then(then)
                .catch(function () { /* the server checks the job and its grade at the save */ });
        }

        var ts = ui.initPicker(selectEl, {
            onChange: function (value) {
                if (!gradeInput) return;
                if (!value) {
                    // A grade that is the job's alone goes with it; one the form lets a person choose stays.
                    if (gradeInput.readOnly) gradeInput.value = '';
                    showGradeStatus(form, null);
                    return;
                }
                readJob(value, function (item) {
                    if (item && item.gradeCode) ui.setPickerValue(gradeInput, item.gradeCode);
                    showGradeStatus(form, item);
                });
            }
        });
        if (selectEl.value && gradeInput) {
            readJob(selectEl.value, function (item) {
                if (item && item.gradeCode && !gradeInput.value) ui.setPickerValue(gradeInput, item.gradeCode);
                showGradeStatus(form, item);
            });
        }
        return ts;
    };

    /** A search box over the options of the page, in the order the server gave them. */
    ui.initSelectPicker = function (selectEl) {
        if (!selectEl || selectEl.tomselect || typeof TomSelect === 'undefined') return;
        var placeholder = selectEl.getAttribute('data-placeholder') || '';
        var isRtl = document.documentElement.getAttribute('dir') === 'rtl';
        var plugins = { dropdown_input: {} };
        if (selectEl.multiple) plugins.remove_button = { title: 'إزالة' };
        return new TomSelect(selectEl, {
            allowEmptyOption: !selectEl.multiple,
            create: false,
            maxOptions: null,
            placeholder: placeholder,
            plugins: plugins,
            dir: isRtl ? 'rtl' : 'ltr'
        });
    };

    function defaultJobTitle(option) {
        if (!option) return '';
        if (option.jobTitle) return option.jobTitle;
        return option.gradeCode || '';
    }

    function formatVacantPosition(p) {
        var title = p.jobTitle || p.gradeCode || '';
        return p.positionCode + ' — ' + title + ' (' + (p.orgUnitName || '—') + ')';
    }

    function vacantPositionsUrl(budgetYear, query, includeId, orgUnitId) {
        var url = lookupBase() + '/api/recruitment/vacant-positions?budgetYear=' + encodeURIComponent(budgetYear || new Date().getFullYear());
        url += '&orgUnitId=' + encodeURIComponent(orgUnitId || '');
        if (query) url += '&q=' + encodeURIComponent(query);
        if (includeId) url += '&includeId=' + encodeURIComponent(includeId);
        return url;
    }

    ui.initVacantPositionPicker = function (selectEl) {
        if (!selectEl || selectEl.tomselect || typeof TomSelect === 'undefined') return;
        normalizeEmptyOption(selectEl);
        var placeholder = selectEl.getAttribute('data-placeholder') || 'ابحث عن منصب شاغر...';
        var isRtl = document.documentElement.getAttribute('dir') === 'rtl';
        var budgetYearInput = selectEl.form ? selectEl.form.querySelector('[name="BudgetYear"]') : null;
        var scopeSelect = selectEl.form ? selectEl.form.querySelector('[name="ScopeOrgUnitId"]') : null;
        var jobTitleInput = selectEl.form ? selectEl.form.querySelector('[name="JobTitle"]') : null;
        var includeId = selectEl.getAttribute('data-include-id') || selectEl.value || '';

        function readBudgetYear() {
            return budgetYearInput ? budgetYearInput.value : String(new Date().getFullYear());
        }

        function readScopeOrgUnitId() {
            return scopeSelect ? scopeSelect.value : '';
        }

        function mapVacantOption(p) {
            return {
                value: p.id,
                text: formatVacantPosition(p),
                jobTitle: p.jobTitle || '',
                gradeCode: p.gradeCode || ''
            };
        }

        function loadVacantPositions(query, callback) {
            var orgUnitId = readScopeOrgUnitId();
            if (!orgUnitId) {
                callback([]);
                return;
            }

            fetch(vacantPositionsUrl(readBudgetYear(), query, includeId, orgUnitId), {
                credentials: 'same-origin',
                headers: { Accept: 'application/json' }
            })
                .then(function (r) {
                    if (!r.ok) throw new Error('vacant-positions failed');
                    sayMore(ts, r.headers.get('X-Has-More') === 'true');
                    return r.json();
                })
                .then(function (data) {
                    callback((data || []).map(mapVacantOption));
                })
                .catch(function () {
                    ui.handleAjaxError({ status: 0 });
                    callback();
                });
        }

        function resetPositionPicker() {
            includeId = '';
            ts.clearOptions();
            ts.clear(true);
            if (jobTitleInput) jobTitleInput.value = '';
        }

        function syncPositionPickerState() {
            if (readScopeOrgUnitId()) {
                ts.enable();
            } else {
                ts.disable();
                resetPositionPicker();
            }
        }

        var ts = new TomSelect(selectEl, {
            valueField: 'value',
            labelField: 'text',
            searchField: ['text'],
            placeholder: placeholder,
            allowEmptyOption: true,
            maxOptions: 50,
            plugins: ['dropdown_input'],
            preload: true,
            dir: isRtl ? 'rtl' : 'ltr',
            load: function (query, callback) {
                loadVacantPositions(query, callback);
            },
            shouldLoad: function () {
                return !!readScopeOrgUnitId();
            },
            render: {
                option: function (data, escape) {
                    return '<div>' + escape(data.text) + '</div>';
                },
                no_results: function () {
                    if (!readScopeOrgUnitId()) {
                        return '<div class="no-results px-2 py-1">حدّد الفرع أو المركزية أولاً</div>';
                    }
                    return '<div class="no-results px-2 py-1">لا توجد مناصب شاغرة مطابقة</div>';
                }
            },
            onChange: function (value) {
                if (!jobTitleInput) return;
                if (!value) {
                    jobTitleInput.value = '';
                    return;
                }
                var option = this.options[value];
                jobTitleInput.value = defaultJobTitle(option);
            },
            onDropdownOpen: function () {
                if (readScopeOrgUnitId()) {
                    this.load('');
                }
                var input = this.dropdown.querySelector('.dropdown-input');
                if (input) {
                    input.setAttribute('placeholder', readScopeOrgUnitId() ? placeholder : 'حدّد الفرع أو المركزية أولاً');
                    input.focus();
                }
            }
        });

        syncPositionPickerState();

        if (selectEl.value && readScopeOrgUnitId()) {
            loadVacantPositions('', function (options) {
                options.forEach(function (opt) {
                    ts.addOption(opt);
                });
                ts.setValue(selectEl.value, true);
            });
        }

        if (scopeSelect && !scopeSelect.disabled) {
            scopeSelect.addEventListener('change', function () {
                resetPositionPicker();
                syncPositionPickerState();
                if (readScopeOrgUnitId()) {
                    ts.load('');
                }
            });
        }

        if (budgetYearInput && !budgetYearInput.readOnly) {
            budgetYearInput.addEventListener('change', function () {
                resetPositionPicker();
                if (readScopeOrgUnitId()) {
                    ts.load('');
                }
            });
        }

        return ts;
    };

    ui.initOrgUnitTreeModal = function () {
        var modal = document.getElementById('orgUnitTreeModal');
        if (!modal) return;

        var targetInput = null;
        var treeContainer = document.getElementById('orgUnitTreePickerBody');

        modal.addEventListener('show.bs.modal', function (event) {
            var button = event.relatedTarget;
            if (!button) return;
            targetInput = document.getElementById(button.getAttribute('data-target-input'));
            var labelEl = document.getElementById(button.getAttribute('data-target-label'));
            if (labelEl) labelEl.textContent = button.getAttribute('data-picker-label') || 'الوحدة التنظيمية';

            if (treeContainer && !treeContainer.dataset.loaded) {
                fetch(lookupBase() + '/api/lookup/org-units/tree', { credentials: 'same-origin' })
                    .then(function (r) { return r.json(); })
                    .then(function (nodes) {
                        mountTree(treeContainer, nodes);
                        treeContainer.dataset.loaded = '1';
                        bindTreeSelection(treeContainer, targetInput, modal);
                    })
                    .catch(function () { ui.handleAjaxError({ status: 0 }); });
            } else if (treeContainer) {
                bindTreeSelection(treeContainer, targetInput, modal);
            }
        });
    };

    /** UX-001: build tree with DOM APIs — no unescaped innerHTML. */
    function mountTree(container, nodes) {
        container.textContent = '';
        if (!nodes || !nodes.length) {
            var empty = document.createElement('p');
            empty.className = 'text-muted text-center';
            empty.textContent = 'لا توجد وحدات تنظيمية';
            container.appendChild(empty);
            return;
        }
        container.appendChild(buildTreeUl(nodes));
    }

    function buildTreeUl(nodes) {
        var ul = document.createElement('ul');
        ul.className = 'list-unstyled hr-org-tree';
        nodes.forEach(function (n) {
            ul.appendChild(buildTreeLi(n));
        });
        return ul;
    }

    function buildTreeLi(node) {
        var li = document.createElement('li');
        li.className = 'hr-org-tree-item';

        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'btn btn-link tree-select-btn';
        btn.setAttribute('data-id', String(node.id == null ? '' : node.id));
        var label = String(node.code == null ? '' : node.code) + ' — ' + String(node.nameAr == null ? '' : node.nameAr);
        btn.setAttribute('data-label', label);

        var icon = document.createElement('i');
        icon.className = 'fas fa-folder-open text-warning';
        btn.appendChild(icon);
        btn.appendChild(document.createTextNode(' '));

        var strong = document.createElement('strong');
        strong.textContent = node.code == null ? '' : String(node.code);
        btn.appendChild(strong);
        btn.appendChild(document.createTextNode(' — ' + (node.nameAr == null ? '' : String(node.nameAr))));
        li.appendChild(btn);

        if (node.children && node.children.length) {
            var childUl = document.createElement('ul');
            childUl.className = 'list-unstyled ps-3';
            childUl.style.marginInlineStart = '0.75rem';
            node.children.forEach(function (c) {
                childUl.appendChild(buildTreeLi(c));
            });
            li.appendChild(childUl);
        }
        return li;
    }

    // Exported for XSS corpus / unit checks
    ui._mountOrgUnitTreeForTest = mountTree;
    ui._escapeHtml = escapeHtml;

    function bindTreeSelection(container, targetInput, modal) {
        container.querySelectorAll('.tree-select-btn').forEach(function (btn) {
            btn.onclick = function () {
                if (!targetInput) return;
                var id = btn.getAttribute('data-id');
                var label = btn.getAttribute('data-label');
                targetInput.value = id;
                var display = document.getElementById(targetInput.getAttribute('data-display-for'));
                if (display) display.textContent = label;
                var select = document.querySelector('select[name="' + targetInput.name + '"]');
                if (select && select.tomselect) {
                    select.tomselect.addOption({ value: id, text: label });
                    // Not silent: a field that follows the unit follows this choice too.
                    select.tomselect.setValue(id);
                }
                bootstrap.Modal.getInstance(modal).hide();
            };
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        document.querySelectorAll('[data-hr-picker]').forEach(function (el) {
            switch (el.getAttribute('data-hr-picker')) {
                case 'job-catalog': ui.initJobCatalogPicker(el); break;
                case 'vacant-position': ui.initVacantPositionPicker(el); break;
                case 'select': ui.initSelectPicker(el); break;
                default: ui.initPicker(el); break;
            }
        });
        ui.initOrgUnitTreeModal();
    });

})(window.hrSharedUi);
