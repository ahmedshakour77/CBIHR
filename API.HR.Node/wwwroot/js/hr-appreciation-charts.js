// CBI HR - Appreciation Letters Executive Analytics & Multi-Chart Suite (ApexCharts Integration)
(function () {
    'use strict';

    window.HrAppreciationCharts = window.HrAppreciationCharts || {};
    var chartInstances = {};
    var lastPayload = null;

    function isDarkMode() {
        return document.documentElement.getAttribute('data-theme') === 'dark' ||
            (!document.documentElement.getAttribute('data-theme') &&
                window.matchMedia &&
                window.matchMedia('(prefers-color-scheme: dark)').matches);
    }

    function resolveColor(token, fallback) {
        try {
            var probe = document.createElement('span');
            probe.style.display = 'none';
            probe.style.color = 'var(' + token + ', ' + fallback + ')';
            document.body.appendChild(probe);
            var value = getComputedStyle(probe).color;
            probe.remove();
            return value || fallback;
        } catch (e) {
            return fallback;
        }
    }

    function prefersReducedMotion() {
        return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

    function getPalette() {
        var dark = isDarkMode();
        var s = function (n, fb) { return resolveColor('--series-' + n, fb); };
        return {
            mode: dark ? 'dark' : 'light',
            bg: 'transparent',
            text: resolveColor('--text', dark ? '#e2e8f0' : '#1e293b'),
            muted: resolveColor('--text-muted', dark ? '#94a3b8' : '#64748b'),
            grid: resolveColor('--line-soft', dark ? 'rgba(255,255,255,0.08)' : 'rgba(15,23,42,0.08)'),
            surface: resolveColor('--surface', dark ? '#1e1b2e' : '#ffffff'),
            ok: resolveColor('--ok', '#10b981'),
            warn: resolveColor('--warn', '#f59e0b'),
            danger: resolveColor('--danger', '#ef4444'),
            accent: resolveColor('--accent', '#6366f1'),
            series: [
                s(1, '#4f46e5'),
                s(2, '#0ea5e9'),
                s(3, '#10b981'),
                s(4, '#f59e0b'),
                s(5, '#ec4899'),
                s(6, '#8b5cf6'),
                '#14b8a6',
                '#f97316'
            ]
        };
    }

    function destroyChart(id) {
        if (chartInstances[id]) {
            try {
                chartInstances[id].destroy();
            } catch (e) { }
            delete chartInstances[id];
        }
    }

    window.HrAppreciationCharts.destroyAll = function () {
        Object.keys(chartInstances).forEach(destroyChart);
    };

    window.HrAppreciationCharts.renderAll = function (payload) {
        lastPayload = payload;
        if (!window.ApexCharts || !payload) return;

        var p = getPalette();
        var baseAnim = {
            enabled: !prefersReducedMotion(),
            easing: 'easeinout',
            speed: 500
        };

        var unitLabel = payload.metricMode === 'seniority' ? 'شهر قِدم' : 'كتاب شكر';
        var unitSuffix = payload.metricMode === 'seniority' ? ' شهر' : ' كتاب';
        var mainChartType = payload.chartStyle || 'area';

        // 1. Timeline Curve / Bar / Line Chart by Title / Category
        var timelineEl = document.getElementById('hr-appreciation-timeline-chart');
        if (timelineEl && payload.timeline) {
            destroyChart('hr-appreciation-timeline-chart');
            var isBar = mainChartType === 'bar';
            var timelineOptions = {
                chart: {
                    type: isBar ? 'bar' : (mainChartType === 'line' ? 'line' : 'area'),
                    height: 340,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    stacked: isBar,
                    toolbar: {
                        show: true,
                        tools: {
                            download: true,
                            selection: true,
                            zoom: true,
                            zoomin: true,
                            zoomout: true,
                            pan: true,
                            reset: true
                        }
                    },
                    animations: baseAnim
                },
                colors: p.series,
                series: payload.timeline.series || [],
                xaxis: {
                    categories: payload.timeline.categories || [],
                    labels: {
                        style: { colors: p.muted, fontSize: '11px', fontWeight: 600 },
                        rotate: -25,
                        hideOverlappingLabels: true
                    },
                    axisBorder: { color: p.grid },
                    axisTicks: { color: p.grid }
                },
                yaxis: {
                    opposite: true,
                    labels: {
                        style: { colors: p.muted, fontSize: '11px' },
                        formatter: function (v) { return Math.round(v || 0).toLocaleString(); }
                    },
                    title: {
                        text: unitLabel,
                        style: { color: p.muted, fontSize: '11px', fontWeight: 600 }
                    }
                },
                plotOptions: {
                    bar: {
                        borderRadius: 5,
                        columnWidth: '55%'
                    }
                },
                stroke: {
                    curve: 'smooth',
                    width: isBar ? 1 : 3
                },
                fill: {
                    type: mainChartType === 'area' ? 'gradient' : 'solid',
                    gradient: {
                        shadeIntensity: 1,
                        opacityFrom: 0.38,
                        opacityTo: 0.04,
                        stops: [0, 95, 100]
                    }
                },
                dataLabels: {
                    enabled: payload.timeline.categories && payload.timeline.categories.length <= 12
                },
                markers: {
                    size: !isBar && payload.timeline.categories && payload.timeline.categories.length <= 20 ? 4 : 0,
                    hover: { size: 6 }
                },
                grid: {
                    borderColor: p.grid,
                    strokeDashArray: 4,
                    padding: { left: 12, right: 12 }
                },
                legend: {
                    position: 'top',
                    horizontalAlign: 'right',
                    labels: { colors: p.text },
                    fontSize: '12px',
                    fontWeight: 600,
                    markers: { radius: 8 }
                },
                tooltip: {
                    theme: p.mode,
                    shared: true,
                    intersect: false,
                    y: {
                        formatter: function (val) {
                            return (val || 0).toLocaleString() + ' ' + unitLabel;
                        }
                    }
                }
            };
            chartInstances['hr-appreciation-timeline-chart'] = new ApexCharts(timelineEl, timelineOptions);
            chartInstances['hr-appreciation-timeline-chart'].render();
        }

        // 2. Donut Chart: Distribution by Title / Issuer
        var titleEl = document.getElementById('hr-appreciation-title-chart');
        if (titleEl && payload.byTitle) {
            destroyChart('hr-appreciation-title-chart');
            var titleOptions = {
                chart: {
                    type: 'donut',
                    height: 320,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    animations: baseAnim
                },
                colors: p.series,
                labels: payload.byTitle.labels || [],
                series: payload.byTitle.values || [],
                stroke: { width: 2, colors: [p.surface] },
                plotOptions: {
                    pie: {
                        donut: {
                            size: '66%',
                            labels: {
                                show: true,
                                name: { show: true, fontSize: '12px', color: p.muted },
                                value: {
                                    show: true,
                                    fontSize: '19px',
                                    fontWeight: 800,
                                    color: p.text,
                                    formatter: function (v) { return Number(v || 0).toLocaleString() + unitSuffix; }
                                },
                                total: {
                                    show: true,
                                    showAlways: true,
                                    label: payload.metricMode === 'seniority' ? 'إجمالي القِدم' : 'إجمالي الكتب',
                                    fontSize: '12px',
                                    fontWeight: 600,
                                    color: p.muted,
                                    formatter: function (w) {
                                        var sum = w.globals.seriesTotals.reduce(function (a, b) { return a + b; }, 0);
                                        return sum.toLocaleString() + unitSuffix;
                                    }
                                }
                            }
                        }
                    }
                },
                dataLabels: {
                    enabled: true,
                    formatter: function (val) { return val >= 4 ? Math.round(val) + '%' : ''; }
                },
                legend: { position: 'bottom', labels: { colors: p.text }, fontSize: '11.5px' },
                tooltip: {
                    theme: p.mode,
                    y: { formatter: function (v) { return Number(v || 0).toLocaleString() + unitSuffix; } }
                }
            };
            chartInstances['hr-appreciation-title-chart'] = new ApexCharts(titleEl, titleOptions);
            chartInstances['hr-appreciation-title-chart'].render();
        }

        // 3. By Years Combo Chart (Columns: Total Letters + Line: Total Seniority Months + Honored Employees)
        var yearsEl = document.getElementById('hr-appreciation-years-chart');
        if (yearsEl && payload.byYears) {
            destroyChart('hr-appreciation-years-chart');
            var yearsOptions = {
                chart: {
                    type: 'line',
                    height: 300,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.series[0], p.ok, p.warn],
                series: [
                    { name: 'إجمالي كتب الشكر', type: 'column', data: payload.byYears.letters || [] },
                    { name: 'أشهر القِدم المكتسب', type: 'line', data: payload.byYears.seniority || [] },
                    { name: 'عدد الموظفين المكرمين', type: 'column', data: payload.byYears.employees || [] }
                ],
                stroke: { width: [0, 3, 0], curve: 'smooth' },
                plotOptions: {
                    bar: {
                        borderRadius: 5,
                        columnWidth: '52%'
                    }
                },
                markers: { size: [0, 5, 0] },
                dataLabels: {
                    enabled: true,
                    style: { fontSize: '9.5px' }
                },
                xaxis: {
                    categories: payload.byYears.labels || [],
                    labels: { style: { colors: p.muted, fontSize: '11px', fontWeight: 700 } }
                },
                yaxis: {
                    opposite: true,
                    labels: { style: { colors: p.muted, fontSize: '11px' } }
                },
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: { theme: p.mode, shared: true, intersect: false }
            };
            chartInstances['hr-appreciation-years-chart'] = new ApexCharts(yearsEl, yearsOptions);
            chartInstances['hr-appreciation-years-chart'].render();
        }

        // 4. By Formations Horizontal Bar Chart (التوزيع حسب التشكيلات الإدارية)
        var formEl = document.getElementById('hr-appreciation-formation-chart');
        if (formEl && payload.byFormation) {
            destroyChart('hr-appreciation-formation-chart');
            var formOptions = {
                chart: {
                    type: 'bar',
                    height: 300,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.series[1], p.ok],
                series: [
                    { name: 'إجمالي كتب الشكر', data: payload.byFormation.letters || [] },
                    { name: 'عدد الموظفين المكرمين', data: payload.byFormation.employees || [] }
                ],
                plotOptions: {
                    bar: {
                        horizontal: true,
                        borderRadius: 4,
                        barHeight: '66%'
                    }
                },
                dataLabels: {
                    enabled: true,
                    style: { fontSize: '9.5px', colors: ['#fff'] },
                    formatter: function (v) { return v > 0 ? v.toLocaleString() : ''; }
                },
                xaxis: {
                    categories: payload.byFormation.labels || [],
                    labels: { style: { colors: p.muted, fontSize: '11px' } }
                },
                yaxis: {
                    labels: {
                        style: { colors: p.text, fontSize: '11px', fontWeight: 600 },
                        maxWidth: 185
                    }
                },
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: { theme: p.mode, shared: true, intersect: false }
            };
            chartInstances['hr-appreciation-formation-chart'] = new ApexCharts(formEl, formOptions);
            chartInstances['hr-appreciation-formation-chart'].render();
        }

        // 5. Top Honored Employees Leaderboard (حسب الأشخاص / الموظفين الأعلى تكريماً)
        var empEl = document.getElementById('hr-appreciation-employees-chart');
        if (empEl && payload.byEmployees) {
            destroyChart('hr-appreciation-employees-chart');
            var empOptions = {
                chart: {
                    type: 'bar',
                    height: 295,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.series[0], p.warn],
                series: [
                    { name: 'إجمالي كتب الشكر', data: payload.byEmployees.letters || [] },
                    { name: 'أشهر القِدم التراكمي', data: payload.byEmployees.seniority || [] }
                ],
                plotOptions: {
                    bar: {
                        horizontal: true,
                        borderRadius: 4,
                        barHeight: '68%'
                    }
                },
                dataLabels: {
                    enabled: true,
                    style: { fontSize: '9.5px', colors: ['#fff'] },
                    formatter: function (v) { return v > 0 ? v.toLocaleString() : ''; }
                },
                xaxis: {
                    categories: payload.byEmployees.names || [],
                    labels: { style: { colors: p.muted, fontSize: '11px' } }
                },
                yaxis: {
                    labels: {
                        style: { colors: p.text, fontSize: '11px', fontWeight: 600 },
                        maxWidth: 175
                    }
                },
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: { theme: p.mode, shared: true, intersect: false }
            };
            chartInstances['hr-appreciation-employees-chart'] = new ApexCharts(empEl, empOptions);
            chartInstances['hr-appreciation-employees-chart'].render();
        }

        // 6. By Grades Distribution Chart (توزيع كتب الشكر حسب الدرجات الوظيفية)
        var gradeEl = document.getElementById('hr-appreciation-grades-chart');
        if (gradeEl && payload.byGrades) {
            destroyChart('hr-appreciation-grades-chart');
            var gradeOptions = {
                chart: {
                    type: 'bar',
                    height: 295,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.series[3], p.series[5]],
                series: [
                    { name: 'عدد كتب الشكر', data: payload.byGrades.letters || [] },
                    { name: 'عدد الموظفين المكرمين', data: payload.byGrades.employees || [] }
                ],
                plotOptions: {
                    bar: {
                        borderRadius: 5,
                        columnWidth: '54%'
                    }
                },
                dataLabels: {
                    enabled: true,
                    style: { fontSize: '9.5px', colors: [p.text] },
                    offsetY: -16,
                    formatter: function (v) { return v > 0 ? v.toLocaleString() : ''; }
                },
                xaxis: {
                    categories: payload.byGrades.labels || [],
                    labels: { style: { colors: p.muted, fontSize: '11px', fontWeight: 600 } }
                },
                yaxis: {
                    opposite: true,
                    labels: { style: { colors: p.muted, fontSize: '11px' } }
                },
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: { theme: p.mode, shared: true, intersect: false }
            };
            chartInstances['hr-appreciation-grades-chart'] = new ApexCharts(gradeEl, gradeOptions);
            chartInstances['hr-appreciation-grades-chart'].render();
        }
    };

    function redrawOnThemeChange() {
        if (!lastPayload || Object.keys(chartInstances).length === 0) return;
        if (!document.getElementById('hr-appreciation-timeline-chart')) return;
        window.HrAppreciationCharts.renderAll(lastPayload);
    }

    new MutationObserver(redrawOnThemeChange).observe(document.documentElement, {
        attributes: true,
        attributeFilter: ['data-theme', 'data-brand']
    });
})();

