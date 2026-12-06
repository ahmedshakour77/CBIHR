using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace API.HR.Node.Services.Pdf;

public sealed class HrAppreciationReportPdfModel
{
    public string ReportTitle { get; set; } = "التقرير الإحصائي والتحليلي الشامل لكتب الشكر والتقدير وأشهر القِدم الوظيفي";
    public string ActiveFiltersSummary { get; set; } = "جميع سجلات كتب الشكر (بدون تصفية)";
    public string TimeGroupingLabel { get; set; } = "تجميع سنوي";
    public byte[]? LogoBytes { get; set; }

    // Executive KPIs
    public int TotalFilteredRecords { get; set; }
    public int TotalFilteredLettersSum { get; set; }
    public int TotalSeniorityMonths { get; set; }
    public string TotalSeniorityFormatted { get; set; } = "—";
    public int HonoredEmployeesCount { get; set; }
    public int EmployeesWith3PlusMonthsCount { get; set; }
    public string TopTitleName { get; set; } = "—";
    public int TopTitleLettersCount { get; set; }
    public string TopFormationName { get; set; } = "—";
    public int TopFormationLettersCount { get; set; }

    public List<AppreciationYearStatRow> YearStats { get; set; } = new();
    public List<AppreciationTitleStatRow> TitleStats { get; set; } = new();
    public List<AppreciationFormationStatRow> FormationStats { get; set; } = new();
    public List<AppreciationEmployeeStatRow> EmployeeStats { get; set; } = new();
    public List<AppreciationRecordPdfRow> DetailedRecords { get; set; } = new();
}

public sealed class AppreciationYearStatRow
{
    public string YearLabel { get; set; } = "";
    public int RecordsCount { get; set; }
    public int TotalLettersCount { get; set; }
    public int HonoredEmployeesCount { get; set; }
    public int FormationsCount { get; set; }
    public int TotalSeniorityMonths { get; set; }
}

public sealed class AppreciationTitleStatRow
{
    public int? TitleId { get; set; }
    public string TitleName { get; set; } = "";
    public int RecordsCount { get; set; }
    public int TotalLettersCount { get; set; }
    public int HonoredEmployeesCount { get; set; }
    public int TotalSeniorityMonths { get; set; }
    public double SharePercent { get; set; }
}

public sealed class AppreciationFormationStatRow
{
    public int? FormationId { get; set; }
    public string FormationName { get; set; } = "";
    public int HonoredEmployeesCount { get; set; }
    public int RecordsCount { get; set; }
    public int TotalLettersCount { get; set; }
    public int TotalSeniorityMonths { get; set; }
    public double AverageLettersPerEmployee { get; set; }
    public double SharePercent { get; set; }
}

public sealed class AppreciationEmployeeStatRow
{
    public int EmployeeDbId { get; set; }
    public string EmployeeID { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string FormationName { get; set; } = "";
    public string JobTitleName { get; set; } = "";
    public string GradeName { get; set; } = "";
    public int RecordsCount { get; set; }
    public int TotalLettersCount { get; set; }
    public int TotalSeniorityMonths { get; set; }
    public int EffectiveYearlyCappedMonths => Math.Min(3, TotalSeniorityMonths);
    public string LastLetterDateText { get; set; } = "—";
    public string TopGrantingAuthority { get; set; } = "—";
}

public sealed class AppreciationRecordPdfRow
{
    public string EmployeeID { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string FormationName { get; set; } = "";
    public string TitleName { get; set; } = "";
    public string TypeName { get; set; } = "";
    public string LetterNumber { get; set; } = "";
    public string LetterDateText { get; set; } = "";
    public int Count { get; set; }
    public string SeniorityText { get; set; } = "";
    public string Notes { get; set; } = "";
}

public sealed class HrAppreciationLettersPdfDocument : IDocument
{
    private readonly HrAppreciationReportPdfModel _m;

    private const string NavyPrimary = "#0f2942";
    private const string BlueAccent = "#1d4ed8";
    private const string GoldAccent = "#b45309";
    private const string GreenOk = "#15803d";
    private const string SlateDark = "#1e293b";
    private const string SlateMuted = "#475569";
    private const string BorderColor = "#cbd5e1";
    private const string TableHeaderBg = "#f1f5f9";
    private const string CardBg = "#f8fafc";

    public HrAppreciationLettersPdfDocument(HrAppreciationReportPdfModel model)
    {
        _m = model;
    }

    public DocumentMetadata GetMetadata() => new()
    {
        Title = _m.ReportTitle,
        Author = "البنك المركزي العراقي - مديرية شؤون الموارد البشرية",
        Subject = "تقرير كتب الشكر والتقدير وأشهر القِدم حسب التشكيلات والسنوات والأشخاص",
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
                    sub.Item().Text("مديرية شؤون الموارد البشرية — شعبة كتب الشكر والترقيات").FontSize(8.5f).FontColor(SlateMuted);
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
                        t.Span("إجمالي الكتب والموظفين: ").FontColor(SlateMuted).FontSize(8f);
                        t.Span($"{_m.TotalFilteredLettersSum:N0} كتاب شكر لـ {_m.HonoredEmployeesCount:N0} موظف").Bold().FontSize(8.5f).FontColor(BlueAccent);
                    });
                    sub.Item().AlignLeft().Text(t =>
                    {
                        t.Span("إجمالي القِدم المحتسب: ").FontColor(SlateMuted).FontSize(8f);
                        t.Span(_m.TotalSeniorityFormatted).Bold().FontSize(8.5f).FontColor(GreenOk);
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
                    .Text("تقرير رسمي معتمد").Bold().FontSize(8f).FontColor(BlueAccent);
            });
        });
    }

    private void ComposeContent(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(8).Element(ComposeExecutiveKpis);
            col.Item().PaddingBottom(10).Element(ComposeYearsAndTitlesRow);

            if (_m.FormationStats.Count > 0)
            {
                col.Item().PaddingBottom(10).Element(ComposeFormationsTable);
            }

            if (_m.EmployeeStats.Count > 0)
            {
                col.Item().PageBreak();
                col.Item().PaddingBottom(10).Element(ComposeEmployeesTable);
            }

            if (_m.DetailedRecords.Count > 0)
            {
                col.Item().PageBreak();
                col.Item().Element(ComposeDetailedRecordsTable);
            }
        });
    }

    private void ComposeExecutiveKpis(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("أولاً: الملخص التنفيذي لكتب الشكر والتقدير والقِدم الوظيفي").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Row(row =>
            {
                KpiCard(row.RelativeItem(), "إجمالي كتب الشكر", $"{_m.TotalFilteredLettersSum:N0} كتاب", $"ضمن {_m.TotalFilteredRecords:N0} قيد مسجل", NavyPrimary);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "إجمالي القِدم المكتسب", _m.TotalSeniorityFormatted, $"يعادل {_m.TotalSeniorityMonths:N0} شهر قِدم", GreenOk);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "الموظفون المكرّمون", $"{_m.HonoredEmployeesCount:N0} موظف", $"منهم {_m.EmployeesWith3PlusMonthsCount} بـ +3 أشهر قِدم", BlueAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "أعلى جهة/عنوان مانح", _m.TopTitleName, $"{_m.TopTitleLettersCount:N0} كتاب شكر", GoldAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "أعلى تشكيل إداري تكريماً", _m.TopFormationName, $"{_m.TopFormationLettersCount:N0} كتاب شكر", NavyPrimary);
            });
        });
    }

    private static void KpiCard(IContainer container, string label, string value, string sub, string accentColor)
    {
        container.Background(CardBg).Border(1).BorderColor(BorderColor).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(SlateMuted);
            c.Item().PaddingVertical(1).Text(value).Bold().FontSize(11f).FontColor(accentColor);
            c.Item().Text(sub).FontSize(7f).FontColor(SlateMuted);
        });
    }

    private void ComposeYearsAndTitlesRow(IContainer container)
    {
        container.Row(row =>
        {
            // 1. By Years Table
            row.RelativeItem(5f).Column(col =>
            {
                col.Item().PaddingBottom(4).Text("ثانياً: توزيع كتب الشكر والقِدم حسب السنوات").Bold().FontSize(9f).FontColor(NavyPrimary);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.3f);
                        cols.RelativeColumn(1.3f);
                        cols.RelativeColumn(1.1f);
                        cols.RelativeColumn(1.3f);
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h.Cell(), "السنة");
                        HeaderCell(h.Cell(), "عدد القيود");
                        HeaderCell(h.Cell(), "إجمالي الكتب");
                        HeaderCell(h.Cell(), "الموظفون المكرمون");
                        HeaderCell(h.Cell(), "التشكيلات");
                        HeaderCell(h.Cell(), "أشهر القِدم");
                    });

                    int i = 0;
                    foreach (var y in _m.YearStats.Take(15))
                    {
                        bool alt = (i++ % 2 == 1);
                        BodyCell(table.Cell(), y.YearLabel, alt, bold: true);
                        BodyCell(table.Cell(), y.RecordsCount.ToString("N0"), alt);
                        BodyCell(table.Cell(), y.TotalLettersCount.ToString("N0"), alt, bold: true, color: BlueAccent);
                        BodyCell(table.Cell(), y.HonoredEmployeesCount.ToString("N0"), alt);
                        BodyCell(table.Cell(), y.FormationsCount.ToString("N0"), alt);
                        BodyCell(table.Cell(), $"{y.TotalSeniorityMonths:N0} شهر", alt, bold: true, color: GreenOk);
                    }
                });
            });

            row.ConstantItem(10);

            // 2. By Titles / Authorities Table
            row.RelativeItem(5f).Column(col =>
            {
                col.Item().PaddingBottom(4).Text("ثالثاً: توزيع كتب الشكر حسب العناوين والجهات المانحة").Bold().FontSize(9f).FontColor(NavyPrimary);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(2.4f);
                        cols.RelativeColumn(1.1f);
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.2f);
                        cols.RelativeColumn(1.1f);
                    });

                    table.Header(h =>
                    {
                        HeaderCell(h.Cell(), "عنوان / جهة كتاب الشكر");
                        HeaderCell(h.Cell(), "إجمالي الكتب");
                        HeaderCell(h.Cell(), "عدد الموظفين");
                        HeaderCell(h.Cell(), "أشهر القِدم");
                        HeaderCell(h.Cell(), "النسبة %");
                    });

                    int i = 0;
                    foreach (var t in _m.TitleStats.Take(15))
                    {
                        bool alt = (i++ % 2 == 1);
                        BodyCell(table.Cell(), t.TitleName, alt, bold: true);
                        BodyCell(table.Cell(), t.TotalLettersCount.ToString("N0"), alt, bold: true, color: BlueAccent);
                        BodyCell(table.Cell(), t.HonoredEmployeesCount.ToString("N0"), alt);
                        BodyCell(table.Cell(), $"{t.TotalSeniorityMonths:N0} شهر", alt, color: GreenOk);
                        BodyCell(table.Cell(), $"{t.SharePercent:F1}%", alt, bold: true);
                    }
                });
            });
        });
    }

    private void ComposeFormationsTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("رابعاً: توزيع كتب الشكر والتقدير والقِدم حسب التشكيلات الإدارية").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(28);
                    cols.RelativeColumn(2.8f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.1f);
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "التشكيل الإداري / الدائرة");
                    HeaderCell(h.Cell(), "الموظفون المكرمون");
                    HeaderCell(h.Cell(), "عدد السجلات");
                    HeaderCell(h.Cell(), "إجمالي كتب الشكر");
                    HeaderCell(h.Cell(), "إجمالي أشهر القِدم");
                    HeaderCell(h.Cell(), "متوسط الكتب للموظف");
                    HeaderCell(h.Cell(), "النسبة الكلية %");
                });

                int idx = 1;
                foreach (var f in _m.FormationStats.Take(22))
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), f.FormationName, alt, bold: true);
                    BodyCell(table.Cell(), f.HonoredEmployeesCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), f.RecordsCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), f.TotalLettersCount.ToString("N0"), alt, bold: true, color: BlueAccent);
                    BodyCell(table.Cell(), $"{f.TotalSeniorityMonths:N0} شهر", alt, bold: true, color: GreenOk);
                    BodyCell(table.Cell(), $"{f.AverageLettersPerEmployee:F1} كتاب", alt);
                    BodyCell(table.Cell(), $"{f.SharePercent:F1}%", alt);
                }
            });
        });
    }

    private void ComposeEmployeesTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"خامساً: كشف كتب الشكر والقِدم التراكمي حسب الأشخاص / الموظفين ({_m.EmployeeStats.Count} موظف)").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(26);
                    cols.RelativeColumn(1.0f);
                    cols.RelativeColumn(2.1f);
                    cols.RelativeColumn(1.9f);
                    cols.RelativeColumn(1.4f);
                    cols.RelativeColumn(1.0f);
                    cols.RelativeColumn(1.0f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.1f);
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "الرقم الوظيفي");
                    HeaderCell(h.Cell(), "اسم الموظف");
                    HeaderCell(h.Cell(), "التشكيل الإداري");
                    HeaderCell(h.Cell(), "العنوان الوظيفي");
                    HeaderCell(h.Cell(), "الدرجة");
                    HeaderCell(h.Cell(), "عدد السجلات");
                    HeaderCell(h.Cell(), "إجمالي الكتب");
                    HeaderCell(h.Cell(), "إجمالي القِدم");
                    HeaderCell(h.Cell(), "سقف السنة (3 أشهر)");
                    HeaderCell(h.Cell(), "تاريخ آخر كتاب");
                });

                int idx = 1;
                foreach (var emp in _m.EmployeeStats.Take(250))
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), emp.EmployeeID, alt);
                    BodyCell(table.Cell(), emp.EmployeeName, alt, bold: true);
                    BodyCell(table.Cell(), emp.FormationName, alt);
                    BodyCell(table.Cell(), emp.JobTitleName, alt);
                    BodyCell(table.Cell(), emp.GradeName, alt);
                    BodyCell(table.Cell(), emp.RecordsCount.ToString("N0"), alt);
                    BodyCell(table.Cell(), $"{emp.TotalLettersCount:N0} كتاب", alt, bold: true, color: BlueAccent);
                    BodyCell(table.Cell(), $"+{emp.TotalSeniorityMonths} شهر", alt, bold: true, color: GreenOk);
                    BodyCell(table.Cell(), $"{emp.EffectiveYearlyCappedMonths} أشهر", alt, color: GoldAccent);
                    BodyCell(table.Cell(), emp.LastLetterDateText, alt);
                }
            });
        });
    }

    private void ComposeDetailedRecordsTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"سادساً: السجل التفصيلي لكتب الشكر والتقدير ({_m.DetailedRecords.Count} قيد)").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(26);
                    cols.RelativeColumn(1.0f);
                    cols.RelativeColumn(2.0f);
                    cols.RelativeColumn(1.7f);
                    cols.RelativeColumn(1.9f);
                    cols.RelativeColumn(1.2f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(1.1f);
                    cols.RelativeColumn(0.8f);
                    cols.RelativeColumn(1.2f);
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "الرقم الوظيفي");
                    HeaderCell(h.Cell(), "اسم الموظف");
                    HeaderCell(h.Cell(), "التشكيل الإداري");
                    HeaderCell(h.Cell(), "عنوان / جهة كتاب الشكر");
                    HeaderCell(h.Cell(), "نوع الكتاب");
                    HeaderCell(h.Cell(), "رقم الكتاب");
                    HeaderCell(h.Cell(), "تاريخ الصدور");
                    HeaderCell(h.Cell(), "العدد");
                    HeaderCell(h.Cell(), "القِدم الممنوح");
                });

                int idx = 1;
                foreach (var r in _m.DetailedRecords.Take(300))
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), r.EmployeeID, alt);
                    BodyCell(table.Cell(), r.EmployeeName, alt, bold: true);
                    BodyCell(table.Cell(), r.FormationName, alt);
                    BodyCell(table.Cell(), r.TitleName, alt, bold: true);
                    BodyCell(table.Cell(), r.TypeName, alt);
                    BodyCell(table.Cell(), r.LetterNumber, alt);
                    BodyCell(table.Cell(), r.LetterDateText, alt);
                    BodyCell(table.Cell(), r.Count.ToString(), alt, bold: true, color: BlueAccent);
                    BodyCell(table.Cell(), r.SeniorityText, alt, bold: true, color: GreenOk);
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
            row.RelativeItem().Text("البنك المركزي العراقي — منظومة إدارة الموارد البشرية الموحدة (تقرير كتب الشكر والتقدير وأشهر القِدم)").FontSize(7.5f).FontColor(SlateMuted);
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

