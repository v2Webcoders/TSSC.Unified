// NAPS dashboard. Reads the saved upload from the page and draws every tab.
(() => {
    'use strict';
    const root = document.getElementById('naps');
    if (!root) return;

    const $ = q => root.querySelector(q);
    const read = id => JSON.parse(document.getElementById(id).textContent);
    const uploads = read('naps-uploads'), first = read('naps-report');

    const months = 'Apr May Jun Jul Aug Sep Oct Nov Dec Jan Feb Mar'.split(' ');
    const fields = ['SNo', 'JoiningDate', 'EstablishmentName', 'CompanyType', 'CompanySPOC', 'ContactNo', 'Email', 'State',
        'CompanyStatus', 'TotalEmployees', 'ContractsGenerated', 'Verified', 'JobRole', 'TSSC_BH', 'TPAName', 'ContractType'];
    const tabs = ['Overview', 'Contract status', 'Monthly AOP', 'Central industries', 'State industries'];
    const HISTORY = 5, COMPARE = 6;
    const navy = '#1f3f78', orange = '#ee8a2e';

    // ---------- helpers ----------
    const esc = v => String(v).replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');
    const fmt = v => v == null || v === '' ? '-' : typeof v === 'number' ? v.toLocaleString('en-IN') : esc(v);
    const pct = (a, b) => b ? (100 * a / b).toFixed(2) + '%' : '-';
    const sum = (list, get) => list.reduce((n, x) => n + get(x), 0);
    const html = s => ({ html: s });
    const same = (a, b) => String(a ?? '').trim().toLowerCase() === String(b ?? '').trim().toLowerCase();
    const day = s => s ? new Date(s + 'T00:00:00').toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }) : null;
    const field = (r, i) => i === 1 ? day(r[1]) : r[i];

    const paths = ['M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z', 'M5 3h14v18H5z M9 8h6M9 12h6M9 16h3',
        'M3 5h18v16H3z M3 10h18M8 3v4M16 3v4M7 15h2M14 15h2', 'M2 21h20M5 21V3h10v18M15 9h5v12M9 7h2M9 11h2M9 15h2',
        'M12 2v13m-5-5 5 5 5-5M4 16v5h16v-5', 'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M8 12l3 3 5-6', 'M3 18l6-6 4 3 8-10M15 5h6v6',
        'M2 20v-2a5 5 0 0 1 5-5h3a5 5 0 0 1 5 5v2M12 7a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0M16 4q6 3 0 7M17 14q5 1 5 6'];
    const icon = i => `<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${paths[i]}"/></svg>`;

    // ---------- figures ----------
    // Generated and verified come from the Industries sheet, matched by TSSC_BH and ContractType.
    // Targets, companies, TPAs and months come from the Teams sheet.
    function build(report) {
        const blank = name => ({ name, target: 0, cc: 0, sc: 0, tpa: 0, active: 0, months: Array(12).fill(0), cg: 0, cv: 0, sg: 0, sv: 0 });
        const teams = report.teams.map(t => Object.assign(blank(t[0]),
            { target: t[1], cc: t[2], sc: t[3], tpa: t[4], active: t[5], months: t.slice(6) }));
        const byName = new Map(teams.map(t => [t.name.trim().toLowerCase(), t]));
        const other = blank('Not assigned');
        let missing = 0, noType = 0;
        for (const r of report.companies) {
            let team = byName.get(String(r[13] ?? '').trim().toLowerCase());
            if (!team) { team = other; missing++; }
            if (r[15] === 'Central') { team.cg += r[10]; team.cv += r[11]; }
            else if (r[15] === 'State') { team.sg += r[10]; team.sv += r[11]; }
            else noType++;
        }
        if (missing) teams.push(other);
        teams.forEach(t => { t.gen = t.cg + t.sg; t.ver = t.cv + t.sv; });

        const last = months.reduce((n, _, i) => teams.some(t => t.months[i]) ? i + 1 : n, 0);
        const statuses = report.statuses.map(s => ({ name: s[0], c: s[1], s: s[2] }));

        const notes = [];
        if (missing) notes.push(`${fmt(missing)} industry records have a TSSC_BH that is not on the Teams sheet. They are shown as "Not assigned".`);
        if (noType) notes.push(`${fmt(noType)} industry records have no ContractType, so their contracts are not counted.`);
        const differ = teams.filter(t => t !== other && last && sum(t.months, x => x) !== t.gen).map(t => t.name);
        if (differ.length) notes.push('Monthly figures differ from the industry total for ' + differ.join(', ') + '.');
        if (statuses.some(s => s.c || s.s) && (sum(statuses, s => s.c) + sum(teams, t => t.cv) !== sum(teams, t => t.cg) || sum(statuses, s => s.s) + sum(teams, t => t.sv) !== sum(teams, t => t.sg)))
            notes.push('Verified contracts plus the Status sheet counts differ from generated contracts.');
        return { teams, statuses, last, companies: report.companies, notes: notes.join(' ') };
    }

    const label = i => 'V' + (i + 1);
    const at = uploads.findIndex(u => u.id === first?.id);
    const cache = new Map();
    if (first) cache.set(first.id, build(first));
    const data = first && cache.get(first.id);

    let page = 0, team = '', cum = false, q = '', bh = '', state = '', pg = 0, sort = -1, dir = 1, rows = [], csv = [];
    let to = at, from = Math.max(0, at - 1);
    if (from === to && uploads.length > 1) to = from + 1;

    // ---------- building blocks ----------
    const cards = list => '<div class="n-cards">' + list.map(([title, value, sub, ic], i) =>
        `<div class="n-card"><div class="n-label"><span class="n-ic" style="background:${['#e3ebf9', '#e0f3e9', '#ede5f9', '#fde8d3'][i]};color:${['#1f3f78', '#2e9e6b', '#5b32a3', '#b9560a'][i]}">${icon(ic)}</span>${title}</div><span class="n-num">${fmt(value)}</span><small>${sub}</small></div>`).join('') + '</div>';

    const panel = (title, body, right = '') =>
        `<div class="n-panel"><div class="n-pad n-row"><h2>${title}</h2>${right}</div>${body}</div>`;

    function table(head, body, left = [1], cls = '') {
        const c = i => left.includes(i) ? 'n-left' + (i === left[0] ? ' n-name' : '') : '';
        return `<div class="n-scroll"><table class="${cls}"><thead><tr>` +
            head.map((h, i) => `<th class="${left.includes(i) ? 'n-left' : ''}">${h?.html ?? fmt(h)}</th>`).join('') + '</tr></thead><tbody>' +
            body.map((r, j) => `<tr${cls === 'n-wide' ? ` data-act="detail" data-v="${j}"` : ''}${r.total ? ' class="n-total"' : ''}>` +
                r.map((v, i) => `<td class="${c(i)}">${v?.html ?? fmt(v)}</td>`).join('') + '</tr>').join('') + '</tbody></table></div>';
    }
    const total = r => Object.assign(r, { total: true });
    const btn = (act, text, v = '', cls = '', extra = '') => `<button type="button" class="${cls}" data-act="${act}" data-v="${v}" ${extra}>${text}</button>`;
    const exportBtn = () => btn('csv', icon(4) + ' Export CSV', '', 'n-primary');

    function trend(vals) {
        if (!vals.length) return '<div class="n-card"><h2>Contracts generated</h2><p>Enter monthly figures (Apr to Mar) on the Teams sheet to display the chart.</p></div>';
        const v = cum ? vals.map((_, i) => sum(vals.slice(0, i + 1), x => x)) : vals;
        const top = Math.max(1, ...v), unit = Math.max(1, 10 ** Math.floor(Math.log10(top / 4))), step = Math.ceil(top / 4 / unit) * unit;
        const pts = v.map((n, i) => [52 + i * 540 / Math.max(1, v.length - 1), 165 - n / step * 35]), line = pts.map(p => p.join(' ')).join(' L');
        return `<div class="n-card"><div class="n-row"><h2>Contracts generated</h2><div class="n-seg">${['Monthly', 'Cumulative'].map((s, i) => btn('cum', s, i, +cum === i ? 'n-on' : '')).join('')}</div></div>
<svg class="n-chart" viewBox="0 0 640 200" font-size="12" fill="#5f6c85" role="img" aria-label="Contracts generated by month"><defs><linearGradient id="naps-g" x2="0" y2="1"><stop stop-color="${navy}" stop-opacity=".27"/><stop offset="1" stop-color="${navy}" stop-opacity=".02"/></linearGradient></defs>
${[0, 1, 2, 3, 4].map(i => `<path d="M52 ${165 - i * 35}h540" stroke="#e3e8f1" stroke-dasharray="4 4"/><text x="42" y="${169 - i * 35}" text-anchor="end">${fmt(step * i)}</text>`).join('')}
<path d="M${line} V165 H52 Z" fill="url(#naps-g)"/><path d="M${line}" fill="none" stroke="${navy}" stroke-width="3"/>
${pts.map(([x, y], i) => `<circle cx="${x}" cy="${y}" r="5" fill="white" stroke="${navy}" stroke-width="3"/><text x="${x}" y="${y - 11}" text-anchor="middle" fill="#12213c" font-weight="600">${fmt(v[i])}</text><text x="${x}" y="190" text-anchor="middle">${months[i]}</text>`).join('')}</svg></div>`;
    }

    const ring = (c, s) => `<div class="n-card"><div class="n-row"><h2>Contract mix</h2>${btn('go', 'View status →', 1, 'n-link')}</div><div class="n-ring">
<div class="n-circle" style="background:${c + s ? `conic-gradient(${navy} 0 ${pct(c, c + s)},${orange} 0)` : '#e5eaf4'}"><div class="n-hole"><span class="n-num">${fmt(c + s)}</span><small>Contracts</small></div></div>
<div class="n-legend">${[c, s].map((n, i) => `<div><span class="n-dot" style="background:${i ? orange : navy}"></span>${i ? 'State' : 'Central'}<br><b>${fmt(n)}</b><small>${pct(n, c + s)}</small></div>`).join('')}</div></div></div>`;

    // ---------- pages ----------
    function options(sel) {
        return uploads.map((u, i) => `<option value="${i}"${i === sel ? ' selected' : ''}>${label(i)} · FY ${esc(u.financialYear)} · ${esc(u.uploadedOn.split(',')[0])}${i === uploads.length - 1 ? ' · Current' : ''}</option>`).reverse().join('');
    }

    function render() {
        const up = uploads[at];
        $('.n-reportbar').innerHTML = `<div class="n-flex"><span class="n-badge">Saved report</span><label for="naps-version">Report</label><select id="naps-version" data-change="version">${options(at)}</select>${at !== uploads.length - 1 ? btn('open', 'Back to current', uploads.length - 1, 'n-link') : ''}</div><small>${fmt(up.uploadedBy)} · ${esc(up.uploadedOn)} IST · ${esc(up.fileName)}</small>`;
        $('.n-actions').innerHTML = btn('go', `Upload history (${uploads.length})`, HISTORY, page === HISTORY ? 'n-on' : '') + btn('go', 'Compare reports', COMPARE, page === COMPARE ? 'n-on' : '');
        $('.n-nav').innerHTML = tabs.map((n, i) => btn('go', icon(Math.min(i, 3)) + n, i, i === page ? 'n-on' : '')).join('');
        $('.n-notice').textContent = data.notes;
        $('.n-notice').hidden = !data.notes || page >= HISTORY;
        if (page === HISTORY) { $('.n-main').innerHTML = historyPage(); return; }
        if (page === COMPARE) { comparePage(); return; }

        const list = data.teams.filter(t => !team || t.name === team);
        const c = sum(list, t => t.cg), s = sum(list, t => t.sg), gen = c + s, target = sum(list, t => t.target), ver = sum(list, t => t.ver);
        const vals = months.slice(0, data.last).map((_, i) => sum(list, t => t.months[i]));
        const no = t => data.teams.indexOf(t) + 1;

        let out = `<div class="n-row"><div><h1>${['Performance overview', 'Contract status', 'Monthly achievements', 'Central industries', 'State industries'][page]}</h1><p>Optional trades　·　FY ${esc(up.financialYear)}　·　${label(at)}</p></div><div class="n-flex">` +
            (page === 0 || page === 2 ? `<select aria-label="Business team" data-change="team"><option value="">All business teams</option>${data.teams.map(t => `<option value="${esc(t.name)}"${t.name === team ? ' selected' : ''}>${esc(t.name)}</option>`).join('')}</select>` : '') + exportBtn() + '</div></div>';

        if (page === 0) {
            const head = ['S.No.', 'Business team', 'Target', 'Generated', 'Achievement', 'Central companies', 'State companies', 'Total TPAs', 'Active TPAs'];
            const body = list.map(t => [no(t), t.name, t.target, t.gen, pct(t.gen, t.target), t.cc, t.sc, t.tpa, t.active]);
            if (!team) body.push(total([null, 'Total', target, gen, pct(gen, target), sum(list, t => t.cc), sum(list, t => t.sc), sum(list, t => t.tpa), sum(list, t => t.active)]));
            csv = [head, ...body];
            const shown = body.map(r => Object.assign(r.map((v, i) => i === 4 && v !== '-' ? html(`<span class="n-track"><i style="width:${Math.min(100, parseFloat(v))}%"></i></span>${v}`) : v), { total: r.total }));
            out += cards([['Total contracts', gen, `of ${fmt(target)} annual target`, 1], ['Verified contracts', ver, `<span class="n-green">${pct(ver, gen)}</span> verified`, 5],
            ['Target achieved', pct(gen, target), `${fmt(target - gen)} remaining`, 6], ['Active TPAs', sum(list, t => t.active), `of ${fmt(sum(list, t => t.tpa))} total TPAs`, 7]]) +
                '<div class="n-charts">' + trend(vals) + ring(c, s) + '</div>' + panel('Business team performance', table(head, shown), btn('go', 'Monthly breakdown →', 2, 'n-link'));
        }
        if (page === 1) {
            const cv = sum(list, t => t.cv), sv = sum(list, t => t.sv), signed = data.statuses.find(x => same(x.name, 'Candidate signed'));
            const head = ['Status', 'Central', 'State', 'Combined'];
            const body = [['Total contracts', c, s, gen], ['Verified', cv, sv, ver], ...data.statuses.map(x => [x.name, x.c, x.s, x.c + x.s])];
            const head2 = ['S.No.', 'Business team', 'Central generated', 'Central verified', 'State generated', 'State verified'];
            const body2 = [...list.map(t => [no(t), t.name, t.cg, t.cv, t.sg, t.sv]), total([null, 'Total', c, cv, s, sv])];
            csv = [head, ...body, [], head2, ...body2];
            out += cards([['Central contracts', c, fmt(cv) + ' verified', 1], ['State contracts', s, fmt(sv) + ' verified', 1], ['Verified', ver, pct(ver, gen) + ' of all contracts', 5], ['Candidate signed', signed ? signed.c + signed.s : null, 'Central and State', 7]]) +
                panel('Status by contract type', table(head, body, [0]), '<small>All business teams</small>') + panel('Generated and verified by team', table(head2, body2));
        }
        if (page === 2) {
            const show = get => months.map((_, i) => i < data.last ? get(i) : null);
            const head = ['S.No.', 'Business team', 'FY target', 'Balance', ...months, 'Generated'];
            const body = list.map(t => [no(t), t.name, t.target, t.target - t.gen, ...show(i => t.months[i]), t.gen]);
            if (!team) body.push(total([null, 'Total', target, target - gen, ...show(i => vals[i]), gen]));
            csv = [head, ...body];
            out += cards([['Annual target', target, 'Central and State', 1], [months[data.last - 1] || 'Latest month', vals.at(-1), 'Contracts generated', 6], ['Generated', gen, 'Since April', 1], ['Balance', target - gen, 'Annual target less generated', 5]]) +
                panel('Month-on-month performance', table(head, body, [1], 'n-aop')) + '<div class="n-charts">' + trend(vals) + ring(c, s) + '</div>';
        }
        if (page >= 3) {
            const all = industries(), pick = (i, text, key) => `<select aria-label="${text}" data-change="${key}"><option value="">${text}</option>${[...new Map(all.map(r => String(r[i] ?? '').trim() || '-').map(n => [n.toLowerCase(), n])).values()].sort().map(n => `<option>${esc(n)}</option>`).join('')}</select>`;
            out += `<div class="n-flex n-tools"><input type="search" aria-label="Search records" placeholder="Search all fields…">${pick(13, 'All TSSC heads', 'bh')}${pick(7, 'All states', 'state')}${btn('go', 'Reset', page)}</div><div class="n-results"></div>`;
        }
        $('.n-main').innerHTML = out;
        if (page >= 3) list2();
    }

    const industries = () => data.companies.filter(r => r[15] === (page === 3 ? 'Central' : 'State'));
    const order = [0, 2, 10, 11, 7, 13, 14, 12, 1, 3, 8, 9, 4, 5, 6, 15];
    const titles = ['No.', 'Establishment', 'Generated', 'Verified', 'State', 'TSSC BH', 'TPA', 'Job role', 'Date of joining', 'Company type', 'Status', 'Employees', 'Company SPOC', 'Contact no.', 'Email', 'Contract type'];

    function list2() {
        const has = (r, i, want) => !want || same(String(r[i] ?? '').trim() || '-', want);
        rows = industries().filter(r => has(r, 13, bh) && has(r, 7, state) && r.map((_, i) => field(r, i) ?? '').join(' ').toLowerCase().includes(q.trim().toLowerCase()));
        if (sort >= 0) rows.sort((a, b) => dir * String(a[sort] ?? '').localeCompare(String(b[sort] ?? ''), 'en', { numeric: true }));
        csv = [fields, ...rows.map(r => r.map((_, i) => field(r, i)))];
        const n = rows.length, g = sum(rows, r => r[10]), v = sum(rows, r => r[11]);
        const controls = `<div class="n-flex"><small>${n ? pg * 20 + 1 : 0}–${Math.min(pg * 20 + 20, n)} of ${fmt(n)}</small>${btn('page', 'Previous', -1, '', pg ? '' : 'disabled')}${btn('page', 'Next', 1, '', (pg + 1) * 20 >= n ? 'disabled' : '')}</div>`;
        $('.n-results').innerHTML = cards([['Industry records', n, 'Matching rows', 3], ['Generated', g, 'Contracts', 1], ['Verified', v, 'Contracts', 5], ['Verification rate', pct(v, g), 'Verified / generated', 6]]) +
            panel('Establishment details', table(titles.map((t, i) => html(btn('sort', t + (sort === order[i] ? (dir === 1 ? ' ↑' : ' ↓') : ''), order[i], 'n-link'))),
                rows.slice(pg * 20, pg * 20 + 20).map((r, j) => order.map(i => i === 2 ? html(btn('detail', fmt(r[2]), j, 'n-link')) : field(r, i))), [1, 4, 5, 6, 7, 8, 9, 10, 12, 13, 14, 15], 'n-wide') +
                (n ? '' : '<p class="n-pad">No matching records.</p>') + `<div class="n-row n-pad"><small>Open a row for all 16 fields.</small>${controls}</div>`, controls);
    }

    function detail(j) {
        const r = rows[pg * 20 + j], d = $('dialog');
        d.innerHTML = `<div class="n-row"><h2>Establishment record</h2>${btn('close', 'Close ×')}</div><dl>${fields.map((h, i) => `<dt>${h}</dt><dd>${fmt(field(r, i))}</dd>`).join('')}</dl>`;
        d.showModal();
    }

    function historyPage() {
        return '<div><h1>Upload history</h1><p>Every upload stays saved. Open or compare any report.</p></div>' +
            panel('Report versions', table(['Version', 'Financial year', 'Excel file', 'Uploaded by', 'Uploaded (IST)', 'Status', 'Actions'],
                uploads.map((u, i) => [label(i), u.financialYear, u.fileName, u.uploadedBy, u.uploadedOn,
                i === uploads.length - 1 ? html('<span class="n-badge">Current</span>') : 'Previous', html(btn('open', 'View', i, 'n-link'))]).reverse(), [0, 1, 2, 3, 4, 5, 6]),
                btn('go', 'Compare reports →', COMPARE, 'n-link'));
    }

    // Each metric: name, value, and true when it is a rate
    function metrics(d) {
        const t = d.teams, all = k => sum(t, x => x[k]), gen = all('gen'), target = all('target');
        return [
            ['Performance', [['Generated contracts', gen], ['Verified contracts', all('ver')], ['Achievement', target ? gen / target : null, true], ['Verification rate', gen ? all('ver') / gen : null, true],
            ['Annual target', target], ['Balance to achieve', target - gen], ['Central generated', all('cg')], ['State generated', all('sg')], ['Central verified', all('cv')], ['State verified', all('sv')],
            ['Central companies', all('cc')], ['State companies', all('sc')], ['Total TPAs', all('tpa')], ['Active TPAs', all('active')]]],
            ['Contract status', d.statuses.map(s => [s.name, s.c + s.s])],
            ['Generated by team', t.map(x => [x.name, x.gen])],
            ['Generated by month', months.map((m, i) => [m, i < d.last ? sum(t, x => x.months[i]) : null])]
        ];
    }

    async function load(i) {
        const id = uploads[i].id;
        if (!cache.has(id)) {
            const res = await fetch(root.dataset.reportUrl + '?id=' + id);
            if (!res.ok || res.redirected) throw new Error();
            cache.set(id, build(await res.json()));
        }
        return cache.get(id);
    }

    async function comparePage() {
        const title = '<h1>Compare reports</h1><p>Change equals the second report minus the first. Rate changes are in percentage points.</p>';
        if (uploads.length < 2) { $('.n-main').innerHTML = title + '<div class="n-card n-tools">Two reports are needed for comparison.</div>'; return; }
        const a = from, b = to;
        let l, r;
        try { [l, r] = (await Promise.all([load(a), load(b)])).map(metrics); }
        catch { if (page === COMPARE) $('.n-main').innerHTML = title + '<div class="n-card n-tools">The reports could not be loaded. Refresh the page and try again.</div>'; return; }
        if (page !== COMPARE || a !== from || b !== to) return;   // the user has moved on

        const head = ['Metric', label(a), label(b), 'Change'];
        csv = [head];
        const panels = l.map(([name, left], k) => {
            const right = r[k][1], find = (list, n) => list.find(x => same(x[0], n));
            const names = [...left, ...right.filter(x => !find(left, x[0]))];
            const body = names.map(([n, , rate]) => {
                const x = find(left, n)?.[1], y = find(right, n)?.[1], show = z => z == null ? '-' : rate ? pct(z, 1) : z, diff = y - x;
                return [n, show(x), show(y), x == null || y == null ? '-' : (diff > 0 ? '+' : '') + (rate ? (100 * diff).toFixed(2) + ' pts' : diff.toLocaleString('en-IN'))];
            });
            csv.push(...body);
            return panel(name, table(head, body, [0]));
        });
        $('.n-main').innerHTML = title + `<div class="n-flex n-tools">First <select aria-label="First report" data-change="from">${options(a)}</select>${btn('swap', 'Swap')} Second <select aria-label="Second report" data-change="to">${options(b)}</select>${exportBtn()}</div>` +
            (a === b ? '<p>Choose two different reports to see changes.</p>' : '') + panels.join('');
    }

    function download() {
        const cell = v => '"' + (typeof v === 'number' ? String(v) : String(v ?? '').replace(/^(\s*[=+@-])(?=.)/, "'$1")).replaceAll('"', '""') + '"';
        const a = document.createElement('a');
        a.href = URL.createObjectURL(new Blob(['\ufeff' + csv.map(r => r.map(cell).join(',')).join('\r\n')], { type: 'text/csv;charset=utf-8' }));
        a.download = `NAPS_${page === COMPARE ? `Comparison_${label(from)}_${label(to)}` : `${tabs[page].replaceAll(' ', '_')}_${label(at)}`}.csv`;
        a.click();
        setTimeout(() => URL.revokeObjectURL(a.href), 2000);
    }

    // ---------- events ----------
    const open = i => { location.href = root.dataset.pageUrl + '?uploadId=' + uploads[i].id; };
    const actions = {
        go(v) { if (+v !== 0 && +v !== 2) team = ''; page = +v; pg = 0; q = bh = state = ''; sort = -1; dir = 1; render(); },
        open: v => open(+v),
        cum(v) { cum = v === '1'; render(); },
        sort(v) { dir = sort === +v ? -dir : 1; sort = +v; pg = 0; list2(); },
        page(v) { pg += +v; list2(); },
        detail: v => detail(+v),
        close: () => $('dialog').close(),
        swap() { [from, to] = [to, from]; render(); },
        csv: download
    };
    const changes = {
        version: v => open(+v),
        team(v) { team = v; render(); },
        bh(v) { bh = v; pg = 0; list2(); },
        state(v) { state = v; pg = 0; list2(); },
        from(v) { from = +v; render(); },
        to(v) { to = +v; render(); }
    };
    root.addEventListener('click', e => {
        const el = e.target.closest('[data-act]');
        if (el && root.contains(el)) actions[el.dataset.act](el.dataset.v);
    });
    root.addEventListener('change', e => { const k = e.target.dataset.change; if (k) changes[k](e.target.value); });
    root.addEventListener('input', e => { if (e.target.type === 'search') { q = e.target.value; pg = 0; list2(); } });

    if (data) render();
    else {
        $('.n-top').hidden = true;
        $('.n-main').innerHTML = '<div class="n-card"><h1>No reports yet</h1><p>Use Upload Excel to add the first report.</p></div>';
    }
})();
