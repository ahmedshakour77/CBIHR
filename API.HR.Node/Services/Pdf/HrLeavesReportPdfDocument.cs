using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace API.HR.Node.Services.Pdf;

public sealed class HrLeavesReportPdfModel
{
    public string ReportTitle { get; set; } = "التقرير الإحصائي والتحليلي الشامل لإجازات الموظفين وأيام التمتع والأرصدة";
    public string ActiveFiltersSummary { get; set; } = "جميع سجلات الإجازات (بدون تصفية)";
    public string TimeGroupingLabel { get; set; } = "تجميع شهري";
    public byte[]? LogoBytes { get; set; }

    // Executive KPIs
    public int TotalFilteredRecords { get; set; }
    public int TotalFilteredDays { get; set; }
    public double AverageDaysPerLeave { get; set; }
    public int DistinctEmployeesCount { get; set; }
    public int CurrentlyOnLeaveCount { get; set; }
    public int ReturningSoonCount { get; set; }
    public int ExtendedLeavesCount { get; set; }
    public string TopLeaveTypeName { get; set; } = "—";
    public int TopLeaveTypeDays { get; set; }

    public List<LeaveTypeStatRow> TypeStats { get; set; } = new();
    public List<LeaveDurationBracketRow> DurationStats { get; set; } = new();
    public List<LeaveTimeBucketRow> TimeSeriesStats { get; set; } = new();
    public List<LeaveFormationStatRow> FormationStats { get; set; } = new();
    public List<EmployeeLeaveDaysBalanceRow> EmployeeSummaryRows { get; set; } = new();
    public List<LeaveRecordPdfRow> DetailedRecords { get; set; } = new();
}

public sealed class LeaveTypeStatRow
{
    public string TypeName { get; set; } = "";
    public int RequestsCount { get; set; }
    public int TotalDays { get; set; }
    public double AverageDays { get; set; }
    public double ShareOfDaysPercent { get; set; }
    public int DistinctEmployees { get; set; }
}

public sealed class LeaveDurationBracketRow
{
    public string BracketLabel { get; set; } = "";
    public int RequestsCount { get; set; }
    public int TotalDays { get; set; }
    public double ShareOfRequestsPercent { get; set; }
    public double ShareOfDaysPercent { get; set; }
}

public sealed class LeaveTimeBucketRow
{
    public string PeriodLabel { get; set; } = "";
    public int RequestsCount { get; set; }
    public int TotalDays { get; set; }
    public int RegularDays { get; set; }
    public int SickDays { get; set; }
    public int StudyAndOtherDays { get; set; }
}

public sealed class LeaveFormationStatRow
{
    public string FormationName { get; set; } = "";
    public int EmployeesCount { get; set; }
    public int RequestsCount { get; set; }
    public int TotalDays { get; set; }
    public double AverageDaysPerEmployee { get; set; }
    public int CurrentlyOnLeave { get; set; }
}

public sealed class EmployeeLeaveDaysBalanceRow
{
    public string EmployeeID { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string FormationName { get; set; } = "";
    public string JobTitleName { get; set; } = "";
    public int RequestsCount { get; set; }
    public int TotalDaysConsumed { get; set; }
    public int RegularDays { get; set; }
    public int SickDays { get; set; }
    public int OtherDays { get; set; }
    public int MaxSingleLeaveDays { get; set; }
    public string RemainingBalanceText { get; set; } = "—";
    public string LastLeaveDateText { get; set; } = "—";
    public bool IsCurrentlyOnLeave { get; set; }
}

public sealed class LeaveRecordPdfRow
{
    public string EmployeeID { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string FormationName { get; set; } = "";
    public string LeaveTypeName { get; set; } = "";
    public string StartDateText { get; set; } = "";
    public string EndDateText { get; set; } = "";
    public int DaysCount { get; set; }
    public string OrderNumber { get; set; } = "";
    public string OrderDateText { get; set; } = "";
    public string Status { get; set; } = "";
}

public sealed class HrLeavesReportPdfDocument : IDocument
{
    private readonly HrLeavesReportPdfModel _m;

    private const string NavyPrimary = "#0f2942";
    private const string BlueAccent = "#1d4ed8";
    private const string GoldAccent = "#b45309";
    private const string GreenOk = "#15803d";
    private const string RedDanger = "#b91c1c";
    private const string SlateDark = "#1e293b";
    private const string SlateMuted = "#475569";
    private const string BorderColor = "#cbd5e1";
    private const string TableHeaderBg = "#f1f5f9";
    private const string CardBg = "#f8fafc";

    public HrLeavesReportPdfDocument(HrLeavesReportPdfModel model)
    {
        _m = model;
    }

    public DocumentMetadata GetMetadata() => new()
    {
        Title = _m.ReportTitle,
        Author = "البنك المركزي العراقي - مديرية شؤون الموارد البشرية",
        Subject = "تقرير الإجازات وأيام التمتع والأرصدة والتوزيع الزمني",
        CreationDate = DateTime.Now
    };

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22, Unit.Point);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontFamily("Arial", "Segoe UI", "Tahoma").FontSize(8.5f).FontColor(SlateDark));
            page.ContentFromRightToLeft();

            page.Header().Element(ComposeHeader);
            page.Content().Element(ComposeContent);
            page.Footer().Element(ComposeFooter);
        });
    }

    private void ComposeHeader(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem(4).Column(sub =>
                {
                    sub.Item().Text("جمهورية العراق").Bold().FontSize(11).FontColor(NavyPrimary);
                    sub.Item().Text("البنك المركزي العراقي").Bold().FontSize(10.5f).FontColor(NavyPrimary);
                    sub.Item().Text("مديرية شؤون الموارد البشرية — شعبة الإجازات والدوام").FontSize(8.5f).FontColor(SlateMuted);
                });

                if (_m.LogoBytes is { Length: > 0 })
                {
                    row.RelativeItem(2).AlignCenter().AlignMiddle().Height(44).Image(_m.LogoBytes).FitHeight();
                }
                else
                {
                    row.RelativeItem(2).AlignCenter().AlignMiddle().Text("CBI HR").Bold().FontSize(13).FontColor(NavyPrimary);
                }

                row.RelativeItem(4).AlignLeft().Column(sub =>
                {
                    sub.Item().AlignLeft().Text(t =>
                    {
                        t.Span("تاريخ استخراج التقرير: ").FontColor(SlateMuted).FontSize(8f);
                        t.Span(DateTime.Now.ToString("yyyy/MM/dd HH:mm")).Bold().FontSize(8.5f).FontColor(NavyPrimary);
                    });
                    sub.Item().AlignLeft().Text(t =>
                    {
                        t.Span("نطاق التجميع الزمني: ").FontColor(SlateMuted).FontSize(8f);
                        t.Span(_m.TimeGroupingLabel).Bold().FontSize(8.5f).FontColor(BlueAccent);
                    });
                    sub.Item().AlignLeft().Text(t =>
                    {
                        t.Span("إجمالي السجلات والأيام: ").FontColor(SlateMuted).FontSize(8f);
                        t.Span($"{_m.TotalFilteredRecords:N0} إجازة ({_m.TotalFilteredDays:N0} يوم)").Bold().FontSize(8.5f).FontColor(GoldAccent);
                    });
                });
            });

            col.Item().PaddingTop(4).PaddingBottom(6).Column(sep =>
            {
                sep.Item().Height(2).Background(NavyPrimary);
                sep.Item().Height(1).Background(GoldAccent);
            });

            col.Item().PaddingBottom(6).Background(CardBg).Border(1).BorderColor(BorderColor).PaddingHorizontal(8).PaddingVertical(5).Row(r =>
            {
                r.RelativeItem().Column(c =>
                {
                    c.Item().Text(_m.ReportTitle).Bold().FontSize(10.5f).FontColor(NavyPrimary);
                    c.Item().Text($"محددات الفلتر العام: {_m.ActiveFiltersSummary}").FontSize(7.5f).FontColor(SlateMuted);
                });
                r.AutoItem().AlignMiddle().Border(1).BorderColor(BorderColor).Background(Colors.White).PaddingHorizontal(8).PaddingVertical(3)
                    .Text("تقرير إداري شامل").Bold().FontSize(8f).FontColor(BlueAccent);
            });
        });
    }

    private void ComposeContent(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(8).Element(ComposeExecutiveKpis);
            col.Item().PaddingBottom(10).Element(ComposeTypesAndDurationsRow);

            if (_m.TimeSeriesStats.Count > 0)
            {
                col.Item().PaddingBottom(10).Element(ComposeTimeSeriesTable);
            }

            if (_m.FormationStats.Count > 0)
            {
                col.Item().PaddingBottom(10).Element(ComposeFormationsTable);
            }

            if (_m.EmployeeSummaryRows.Count > 0)
            {
                col.Item().PageBreak();
                col.Item().PaddingBottom(10).Element(ComposeEmployeeDaysAndBalancesTable);
            }

            if (_m.DetailedRecords.Count > 0)
            {
                col.Item().PageBreak();
                col.Item().Element(ComposeDetailedLeaveRecordsTable);
            }
        });
    }

    private void ComposeExecutiveKpis(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("أولاً: الملخص التنفيذي لتفاصيل الإجازات وأيام التمتع والموقف اليومي").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Row(row =>
            {
                KpiCard(row.RelativeItem(), "إجمالي أوامر الإجازات", _m.TotalFilteredRecords.ToString("N0"), $"لـ {_m.DistinctEmployeesCount:N0} موظف مستفيد", NavyPrimary);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "مجموع أيام الإجازات", $"{_m.TotalFilteredDays:N0} يوم", $"متوسط {_m.AverageDaysPerLeave:F1} يوم لكل إجازة", GoldAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "المجازون فعلياً اليوم", $"{_m.CurrentlyOnLeaveCount:N0} موظف", $"يباشر منهم {_m.ReturningSoonCount} خلال 3 أيام", GreenOk);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "أعلى نوع إجازة استهلاكاً", _m.TopLeaveTypeName, $"إجمالي {_m.TopLeaveTypeDays:N0} يوم مستهلك", BlueAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "الإجازات الطويلة (+10 أيام)", $"{_m.ExtendedLeavesCount:N0} إجازة", "تتطلب متابعة البديل والرصيد", RedDanger);
            });
        });
    }

    private static void KpiCard(IContainer container, string label, string value, string sub, string accentColor)
    {
        container.Background(CardBg).Border(1).BorderColor(BorderColor).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(SlateMuted);
            c.Item().PaddingVertical(1).Text(value).Bold().FontSize(11.5f).FontColor(accentColor);
            c.Item().Text(sub).FontSize(7f).FontColor(SlateMuted);
        });
    }

    private void ComposeTypesAndDurationsRow(IContainer container)
    {
        container.Row(row =>
        {
            // Left/Right 1: Leave Types Breakdown
            row.RelativeItem(5.5f).Column(col =>
            {
                col.Item().PaddingBottom(4).Text("ثانياً: تحليل الإجازات حسب النوع وعدد الأيام").Bold().FontSize(9f).FontColor(NavyPrimary);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(2.2f);
                        cols.RelativeColumn(1.1f);
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.1f);
                        cols.RelativeColumn(1.1f);
                        cols.RelativeColumn(1.1f);
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h.Cell(), "نوع الإجازة");
                        HeaderCell(h.Cell(), "عدد الطلبات");
                        HeaderCell(h.Cell(), "مجموع الأيام");
                        HeaderCell(h.Cell(), "متوسط المدة");
                        HeaderCell(h.Cell(), "عدد الموظفين");
                        HeaderCell(h.Cell(), "نسبة الأيام");
                    });

                    int i = 0;
                    foreach (var t in _m.TypeStats)
                    {
                        bool alt = (i++ % 2 == 1);
                        BodyCell(table.Cell(), t.TypeName, alt, bold: true);
                        BodyCell(table.Cell(), t.RequestsCount.ToString("N0"), alt);
                        BodyCell(table.Cell(), t.TotalDays.ToString("N0"), alt, bold: true, color: BlueAccent);
                        BodyCell(table.Cell(), $"{t.AverageDays:F1} يوم", alt);
                        BodyCell(table.Cell(), t.DistinctEmployees.ToString("N0"), alt);
                        BodyCell(table.Cell(), $"{t.ShareOfDaysPercent:F1}%", alt, bold: true);
                    }
                });
            });

            row.ConstantItem(10);

            // Left/Right 2: Duration Brackets Breakdown
            row.RelativeItem(4.5f).Column(col =>
            {
                col.Item().PaddingBottom(4).Text("ثالثاً: توزيع الإجازات حسب فئات عدد الأيام (المدة)").Bold().FontSize(9f).FontColor(NavyPrimary);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(2.2f);
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.3f);
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.2f);
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h.Cell(), "فئة مدة الإجازة");
                        HeaderCell(h.Cell(), "عدد الإجازات");
                        HeaderCell(h.Cell(), "مجموع الأيام");
                        HeaderCell(h.Cell(), "نسبة الطلبات");
                        HeaderCell(h.Cell(), "نسبة الأيام");
                    });

                    int i = 0;
                    foreach (var d in _m.DurationStats)
                    {
                        bool alt = (i++ % 2 == 1);
                        BodyCell(table.Cell(), d.BracketLabel, alt, bold: true);
                        BodyCell(table.Cell(), d.RequestsCount.ToString("N0"), alt);
                        BodyCell(table.Cell(), d.TotalDays.ToString("N0"), alt, bold: true, color: GoldAccent);
                        BodyCell(table.Cell(), $"{d.ShareOfRequestsPercent:F1}%", alt);
                        BodyCell(table.Cell(), $"{d.ShareOfDaysPercent:F1}%", alt, bold: true);
                    }
                });
            });
        });
    }

    private void ComposeTimeSeriesTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"رابعاً: التوزيع الزمني للإجازات ({_m.TimeGroupingLabel}) حسب النوع وعدد الأيام").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(1.8f); // الفترة
                    cols.RelativeColumn(1.2f); // عدد الطلبات
                    cols.RelativeColumn(1.3f); // إجمالي الأيام
                    cols.RelativeColumn(1.3f); // اعتيادية
                    cols.RelativeColumn(1.3f); // مرضية
                    cols.RelativeColumn(1.3f); // دراسية وأخرى
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "الفترة الزمنية");
                    HeaderCell(h.Cell(), "إجمالي الطلبات");
                    HeaderCell(h.Cell(), "إجمالي الأيام المستهلكة");
                    HeaderCell(h.Cell(), "أيام الإجازات الاعتيادية");
                    HeaderCell(h.Cell(), "أيام الإجازات المرضية");
                    HeaderCell(h.Cell(), "أيام الدراسية والأخرى");
                });

                int i = 0;
                foreach (var ts in _m.TimeSeriesStats.Take(24))
                {
                    bool alt = (i++ % 2 == 1);
                    BodyCell(table.Cell(), ts.PeriodLabel, alt, bold: true);
                    BodyCell(table.Cell(), ts.RequestsCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), ts.TotalDays.ToString("N0"), alt, bold: true, color: NavyPrimary);
                    BodyCell(table.Cell(), ts.RegularDays.ToString("N0"), alt, color: GreenOk);
                    BodyCell(table.Cell(), ts.SickDays.ToString("N0"), alt, color: GoldAccent);
                    BodyCell(table.Cell(), ts.StudyAndOtherDays.ToString("N0"), alt, color: BlueAccent);
                }
            });
        });
    }

    private void ComposeFormationsTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("خامساً: توزيع الإجازات وأيام التمتع حسب التشكيلات الإدارية").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(28);
                    cols.RelativeColumn(2.8f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.3f);
                    cols.RelativeColumn(1.3f);
                    cols.RelativeColumn(1.2f);
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "التشكيل الإداري / الدائرة");
                    HeaderCell(h.Cell(), "عدد الموظفين المجازين");
                    HeaderCell(h.Cell(), "عدد أوامر الإجازة");
                    HeaderCell(h.Cell(), "مجموع الأيام المستهلكة");
                    HeaderCell(h.Cell(), "متوسط الأيام للموظف");
                    HeaderCell(h.Cell(), "المجازون اليوم");
                });

                int idx = 1;
                foreach (var f in _m.FormationStats.Take(20))
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), f.FormationName, alt, bold: true);
                    BodyCell(table.Cell(), f.EmployeesCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), f.RequestsCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), f.TotalDays.ToString("N0"), alt, bold: true, color: BlueAccent);
                    BodyCell(table.Cell(), $"{f.AverageDaysPerEmployee:F1} يوم", alt);
                    BodyCell(table.Cell(), f.CurrentlyOnLeave.ToString("N0"), alt, color: f.CurrentlyOnLeave > 0 ? GreenOk : SlateMuted, bold: f.CurrentlyOnLeave > 0);
                }
            });
        });
    }

    private void ComposeEmployeeDaysAndBalancesTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"سادساً: تقرير ربط عدد أيام الإجازات المتراكمة وأرصدة الموظفين ({_m.EmployeeSummaryRows.Count} موظف)").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(26);
                    cols.RelativeColumn(1.0f); // الرقم الوظيفي
                    cols.RelativeColumn(2.1f); // اسم الموظف
                    cols.RelativeColumn(1.8f); // التشكيل
                    cols.RelativeColumn(0.9f); // عدد الأوامر
                    cols.RelativeColumn(1.1f); // إجمالي الأيام
                    cols.RelativeColumn(1.0f); // اعتيادية
                    cols.RelativeColumn(1.0f); // مرضية
                    cols.RelativeColumn(1.0f); // أخرى/دراسية
                    cols.RelativeColumn(1.0f); // أطول إجازة
                    cols.RelativeColumn(1.1f); // الرصيد المتبقي
                    cols.RelativeColumn(1.1f); // آخر إجازة
                    cols.RelativeColumn(1.1f); // الموقف الحالي
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "الرقم الوظيفي");
                    HeaderCell(h.Cell(), "اسم الموظف");
                    HeaderCell(h.Cell(), "التشكيل الإداري");
                    HeaderCell(h.Cell(), "عدد الأوامر");
                    HeaderCell(h.Cell(), "مجموع الأيام");
                    HeaderCell(h.Cell(), "أيام اعتيادية");
                    HeaderCell(h.Cell(), "أيام مرضية");
                    HeaderCell(h.Cell(), "دراسية/أخرى");
                    HeaderCell(h.Cell(), "أطول إجازة");
                    HeaderCell(h.Cell(), "الرصيد المتبقي");
                    HeaderCell(h.Cell(), "تاريخ آخر إجازة");
                    HeaderCell(h.Cell(), "الموقف اليوم");
                });

                int idx = 1;
                foreach (var emp in _m.EmployeeSummaryRows.Take(250))
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), emp.EmployeeID, alt);
                    BodyCell(table.Cell(), emp.EmployeeName, alt, bold: true);
                    BodyCell(table.Cell(), emp.FormationName, alt);
                    BodyCell(table.Cell(), emp.RequestsCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), $"{emp.TotalDaysConsumed:N0} يوم", alt, bold: true, color: NavyPrimary);
                    BodyCell(table.Cell(), emp.RegularDays.ToString("N0"), alt, color: GreenOk);
                    BodyCell(table.Cell(), emp.SickDays.ToString("N0"), alt, color: GoldAccent);
                    BodyCell(table.Cell(), emp.OtherDays.ToString("N0"), alt);
                    BodyCell(table.Cell(), $"{emp.MaxSingleLeaveDays} يوم", alt);
                    BodyCell(table.Cell(), emp.RemainingBalanceText, alt, bold: true, color: BlueAccent);
                    BodyCell(table.Cell(), emp.LastLeaveDateText, alt);
                    BodyCell(table.Cell(), emp.IsCurrentlyOnLeave ? "مجاز حالياً" : "مباشر", alt,
                        color: emp.IsCurrentlyOnLeave ? GoldAccent : GreenOk, bold: emp.IsCurrentlyOnLeave);
                }
            });
        });
    }

    private void ComposeDetailedLeaveRecordsTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"سابعاً: كشف أوامر وسجلات الإجازات التفصيلي ({_m.DetailedRecords.Count} سجل)").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(26);
                    cols.RelativeColumn(1.0f);
                    cols.RelativeColumn(2.1f);
                    cols.RelativeColumn(1.8f);
                    cols.RelativeColumn(1.4f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.0f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.0f);
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "الرقم الوظيفي");
                    HeaderCell(h.Cell(), "اسم الموظف");
                    HeaderCell(h.Cell(), "التشكيل الإداري");
                    HeaderCell(h.Cell(), "نوع الإجازة");
                    HeaderCell(h.Cell(), "تاريخ البدء");
                    HeaderCell(h.Cell(), "تاريخ الانتهاء");
                    HeaderCell(h.Cell(), "عدد الأيام");
                    HeaderCell(h.Cell(), "رقم الأمر");
                    HeaderCell(h.Cell(), "تاريخ الأمر");
                    HeaderCell(h.Cell(), "الحالة");
                });

                int idx = 1;
                foreach (var r in _m.DetailedRecords.Take(300))
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), r.EmployeeID, alt);
                    BodyCell(table.Cell(), r.EmployeeName, alt, bold: true);
                    BodyCell(table.Cell(), r.FormationName, alt);
                    BodyCell(table.Cell(), r.LeaveTypeName, alt, bold: true);
                    BodyCell(table.Cell(), r.StartDateText, alt);
                    BodyCell(table.Cell(), r.EndDateText, alt);
                    BodyCell(table.Cell(), $"{r.DaysCount} يوم", alt, bold: true, color: BlueAccent);
                    BodyCell(table.Cell(), r.OrderNumber, alt);
                    BodyCell(table.Cell(), r.OrderDateText, alt);
                    BodyCell(table.Cell(), r.Status, alt, color: r.Status == "معتمدة" ? GreenOk : GoldAccent);
                }
            });
        });
    }

    private static void HeaderCell(IContainer cell, string text)
    {
        cell.Background(TableHeaderBg)
            .Border(0.5f).BorderColor(BorderColor)
            .PaddingHorizontal(4).PaddingVertical(4)
            .AlignMiddle().AlignCenter()
            .Text(text).Bold().FontSize(7.5f).FontColor(NavyPrimary);
    }

    private static void BodyCell(IContainer cell, string text, bool alt, bool bold = false, string? color = null)
    {
        var c = cell.Background(alt ? "#f8fafc" : "#ffffff")
            .Border(0.5f).BorderColor(BorderColor)
            .PaddingHorizontal(4).PaddingVertical(3)
            .AlignMiddle().AlignCenter()
            .Text(text).FontSize(7.5f).FontColor(color ?? SlateDark);

        if (bold) c.Bold();
    }

    private void ComposeFooter(IContainer container)
    {
        container.PaddingTop(4).BorderTop(1).BorderColor(BorderColor).Row(row =>
        {
            row.RelativeItem().Text("البنك المركزي العراقي — منظومة إدارة الموارد البشرية الموحدة (تقرير الإجازات وأيام التمتع والأرصدة)").FontSize(7.5f).FontColor(SlateMuted);
            row.AutoItem().Text(t =>
            {
                t.Span("صفحة ").FontSize(7.5f).FontColor(SlateMuted);
                t.CurrentPageNumber().FontSize(7.5f).Bold().FontColor(NavyPrimary);
                t.Span(" من ").FontSize(7.5f).FontColor(SlateMuted);
                t.TotalPages().FontSize(7.5f).Bold().FontColor(NavyPrimary);
            });
        });
    }
}

