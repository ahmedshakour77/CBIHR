// CBI HR - Leaves Executive Analytics & Multi-Chart Suite (ApexCharts Integration)
(function () {
    'use strict';

    window.HrLeavesCharts = window.HrLeavesCharts || {};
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

    window.HrLeavesCharts.destroyAll = function () {
        Object.keys(chartInstances).forEach(destroyChart);
    };

    window.HrLeavesCharts.renderAll = function (payload) {
        lastPayload = payload;
        if (!window.ApexCharts || !payload) return;

        var p = getPalette();
        var baseAnim = {
            enabled: !prefersReducedMotion(),
            easing: 'easeinout',
            speed: 500
        };

        var unitLabel = payload.metricMode === 'count' ? 'طلب إجازة' : 'يوم إجازة';
        var unitSuffix = payload.metricMode === 'count' ? ' طلب' : ' يوم';
        var mainChartType = payload.chartStyle || 'area'; // 'area', 'bar', 'line'

        // 1. Timeline Chart (Area / Stacked Column / Smooth Line) by Leave Type
        var timelineEl = document.getElementById('hr-leaves-timeline-chart');
        if (timelineEl && payload.timeline) {
            destroyChart('hr-leaves-timeline-chart');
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
            chartInstances['hr-leaves-timeline-chart'] = new ApexCharts(timelineEl, timelineOptions);
            chartInstances['hr-leaves-timeline-chart'].render();
        }

        // 2. Donut Chart: Distribution by Leave Type
        var typeEl = document.getElementById('hr-leaves-type-chart');
        if (typeEl && payload.byType) {
            destroyChart('hr-leaves-type-chart');
            var typeOptions = {
                chart: {
                    type: 'donut',
                    height: 320,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    animations: baseAnim
                },
                colors: p.series,
                labels: payload.byType.labels || [],
                series: payload.byType.values || [],
                stroke: {
                    width: 2,
                    colors: [p.surface]
                },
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
                                    label: payload.metricMode === 'count' ? 'إجمالي الطلبات' : 'إجمالي الأيام',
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
                legend: {
                    position: 'bottom',
                    labels: { colors: p.text },
                    fontSize: '11.5px'
                },
                tooltip: {
                    theme: p.mode,
                    y: {
                        formatter: function (v) { return Number(v || 0).toLocaleString() + unitSuffix; }
                    }
                }
            };
            chartInstances['hr-leaves-type-chart'] = new ApexCharts(typeEl, typeOptions);
            chartInstances['hr-leaves-type-chart'].render();
        }

        // 3. Duration Brackets Combo Chart (Bars: Requests Count + Smooth Line: Total Days)
        var durEl = document.getElementById('hr-leaves-duration-chart');
        if (durEl && payload.byDuration) {
            destroyChart('hr-leaves-duration-chart');
            var durOptions = {
                chart: {
                    type: 'line',
                    height: 300,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.series[0], p.series[2]],
                series: [
                    { name: 'عدد أوامر الإجازة', type: 'column', data: payload.byDuration.counts || [] },
                    { name: 'مجموع الأيام المستهلكة', type: 'line', data: payload.byDuration.days || [] }
                ],
                stroke: {
                    width: [0, 3],
                    curve: 'smooth'
                },
                plotOptions: {
                    bar: {
                        borderRadius: 6,
                        columnWidth: '48%'
                    }
                },
                markers: {
                    size: [0, 5]
                },
                dataLabels: {
                    enabled: true,
                    enabledOnSeries: [0, 1],
                    style: { fontSize: '10px' }
                },
                xaxis: {
                    categories: payload.byDuration.labels || [],
                    labels: { style: { colors: p.muted, fontSize: '11px', fontWeight: 600 } }
                },
                yaxis: [
                    {
                        title: { text: 'عدد الأوامر', style: { color: p.muted, fontSize: '11px' } },
                        labels: { style: { colors: p.muted, fontSize: '11px' } }
                    },
                    {
                        opposite: true,
                        title: { text: 'مجموع الأيام', style: { color: p.muted, fontSize: '11px' } },
                        labels: { style: { colors: p.muted, fontSize: '11px' } }
                    }
                ],
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: { theme: p.mode, shared: true, intersect: false }
            };
            chartInstances['hr-leaves-duration-chart'] = new ApexCharts(durEl, durOptions);
            chartInstances['hr-leaves-duration-chart'].render();
        }

        // 4. Stacked Horizontal Bar: Top Formations Breakdown by Leave Type (اعتيادية / مرضية / أخرى)
        var formEl = document.getElementById('hr-leaves-formation-chart');
        if (formEl && payload.byFormation) {
            destroyChart('hr-leaves-formation-chart');
            var formOptions = {
                chart: {
                    type: 'bar',
                    height: 300,
                    stacked: true,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.ok, p.warn, p.series[0]],
                series: [
                    { name: 'أيام اعتيادية', data: payload.byFormation.regularDays || [] },
                    { name: 'أيام مرضية', data: payload.byFormation.sickDays || [] },
                    { name: 'أيام دراسية وأخرى', data: payload.byFormation.otherDays || [] }
                ],
                plotOptions: {
                    bar: {
                        horizontal: true,
                        borderRadius: 4,
                        barHeight: '62%'
                    }
                },
                dataLabels: {
                    enabled: true,
                    style: { fontSize: '10px', colors: ['#fff'] },
                    formatter: function (v) { return v >= 5 ? v.toLocaleString() : ''; }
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
                tooltip: {
                    theme: p.mode,
                    shared: true,
                    intersect: false,
                    y: { formatter: function (v) { return (v || 0).toLocaleString() + ' يوم'; } }
                }
            };
            chartInstances['hr-leaves-formation-chart'] = new ApexCharts(formEl, formOptions);
            chartInstances['hr-leaves-formation-chart'].render();
        }

        // 5. Monthly Seasonality Chart (توزيع الذروة الموسمية للأشهر 1–12)
        var seasonEl = document.getElementById('hr-leaves-seasonality-chart');
        if (seasonEl && payload.bySeasonality) {
            destroyChart('hr-leaves-seasonality-chart');
            var seasonOptions = {
                chart: {
                    type: 'bar',
                    height: 290,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.series[1], p.series[4]],
                series: [
                    { name: 'مجموع الأيام في الشهر', data: payload.bySeasonality.days || [] },
                    { name: 'عدد الإجازات في الشهر', data: payload.bySeasonality.counts || [] }
                ],
                plotOptions: {
                    bar: {
                        borderRadius: 5,
                        columnWidth: '55%'
                    }
                },
                dataLabels: {
                    enabled: true,
                    style: { fontSize: '9.5px', colors: [p.text] },
                    offsetY: -16,
                    formatter: function (v) { return v > 0 ? v.toLocaleString() : ''; }
                },
                xaxis: {
                    categories: payload.bySeasonality.labels || [],
                    labels: { style: { colors: p.muted, fontSize: '10.5px', fontWeight: 600 } }
                },
                yaxis: {
                    opposite: true,
                    labels: { style: { colors: p.muted, fontSize: '11px' } }
                },
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: { theme: p.mode, shared: true, intersect: false }
            };
            chartInstances['hr-leaves-seasonality-chart'] = new ApexCharts(seasonEl, seasonOptions);
            chartInstances['hr-leaves-seasonality-chart'].render();
        }

        // 6. Top 10 Employees: Consumed Leave Days vs Remaining Leave Balance
        var topEmpEl = document.getElementById('hr-leaves-top-employees-chart');
        if (topEmpEl && payload.byTopEmployees) {
            destroyChart('hr-leaves-top-employees-chart');
            var topEmpOptions = {
                chart: {
                    type: 'bar',
                    height: 290,
                    fontFamily: 'inherit',
                    background: 'transparent',
                    toolbar: { show: false },
                    animations: baseAnim
                },
                colors: [p.danger, p.ok],
                series: [
                    { name: 'مجموع الأيام المستهلكة', data: payload.byTopEmployees.consumedDays || [] },
                    { name: 'الرصيد المتبقي (يوم)', data: payload.byTopEmployees.remainingBalances || [] }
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
                    categories: payload.byTopEmployees.names || [],
                    labels: { style: { colors: p.muted, fontSize: '11px' } }
                },
                yaxis: {
                    labels: {
                        style: { colors: p.text, fontSize: '11px', fontWeight: 600 },
                        maxWidth: 170
                    }
                },
                grid: { borderColor: p.grid, strokeDashArray: 4 },
                legend: { position: 'top', horizontalAlign: 'right', labels: { colors: p.text } },
                tooltip: {
                    theme: p.mode,
                    shared: true,
                    intersect: false,
                    y: { formatter: function (v) { return (v || 0).toLocaleString() + ' يوم'; } }
                }
            };
            chartInstances['hr-leaves-top-employees-chart'] = new ApexCharts(topEmpEl, topEmpOptions);
            chartInstances['hr-leaves-top-employees-chart'].render();
        }
    };

    function redrawOnThemeChange() {
        if (!lastPayload || Object.keys(chartInstances).length === 0) return;
        if (!document.getElementById('hr-leaves-timeline-chart')) return;
        window.HrLeavesCharts.renderAll(lastPayload);
    }

    new MutationObserver(redrawOnThemeChange).observe(document.documentElement, {
        attributes: true,
        attributeFilter: ['data-theme', 'data-brand']
    });
})();
