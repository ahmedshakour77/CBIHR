using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace API.HR.Node.Services.Pdf;

public sealed class HrJobTitlesPdfModel
{
    public string ReportTitle { get; set; } = "تقرير إحصائيات الشاغل والمشغول واستحقاقات العناوين والموارد البشرية";
    public string StatusScopeName { get; set; } = "جميع حالات الموظفين";
    public string ActiveFiltersSummary { get; set; } = "بدون فلاتر إضافية (كامل البيانات)";
    public byte[]? LogoBytes { get; set; }

    // 1. HR & Occupancy KPIs
    public int TotalEmployeesInSystem { get; set; }
    public int TotalEmployeesInScope { get; set; }
    public int FilteredEmployeesCount { get; set; }
    public int DueNowCount { get; set; }
    public int NearDueCount { get; set; }
    public int StagnatedCount { get; set; }
    public int WithAppreciationLettersCount { get; set; }
    public int CappedLettersCount { get; set; }
    public int DelayedByPenaltiesCount { get; set; }
    public int DismissedCount { get; set; }

    // Job Titles Occupancy KPIs (الشاغل والمشغول)
    public int TotalJobTitlesCount { get; set; }
    public int OccupiedJobTitlesCount { get; set; }
    public int VacantJobTitlesCount { get; set; }
    public int TotalJobFamiliesCount { get; set; }
    public int OccupiedJobFamiliesCount { get; set; }
    public int VacantJobFamiliesCount { get; set; }
    public int EmployeesWithoutTitleCount { get; set; }
    public int EmployeesWithoutGradeCount { get; set; }

    public List<GradeStatRow> GradeStats { get; set; } = new();
    public List<JobFamilyStatRow> FamilyStats { get; set; } = new();
    public List<FormationStatRow> FormationStats { get; set; } = new();
    public List<JobTitleOccupancyRow> JobTitleRows { get; set; } = new();
    public List<EmployeePromotionPdfRow> EmployeeRows { get; set; } = new();
}

public sealed class GradeStatRow
{
    public int GradeNum { get; set; }
    public string GradeName { get; set; } = "";
    public int CeilingYears { get; set; }
    public int QualifyingAllowanceNum { get; set; }
    public int TotalTitlesInGrade { get; set; }
    public int OccupiedTitlesInGrade { get; set; }
    public int VacantTitlesInGrade { get; set; }
    public int EmployeesCount { get; set; }
    public int DueNowCount { get; set; }
    public int NearDueCount { get; set; }
    public int StagnatedCount { get; set; }
}

public sealed class JobFamilyStatRow
{
    public string FamilyName { get; set; } = "";
    public int TotalTitles { get; set; }
    public int OccupiedTitles { get; set; }
    public int VacantTitles { get; set; }
    public int TotalEmployees { get; set; }
    public int DueNowEmployees { get; set; }
}

public sealed class FormationStatRow
{
    public string FormationName { get; set; } = "";
    public int EmployeesCount { get; set; }
    public double PercentageOfStaff { get; set; }
    public int OccupiedDistinctTitles { get; set; }
    public int DueNowCount { get; set; }
    public int NearDueCount { get; set; }
    public int WithLettersCount { get; set; }
    public int WithPenaltiesCount { get; set; }
}

public sealed class JobTitleOccupancyRow
{
    public string Code { get; set; } = "";
    public string TitleName { get; set; } = "";
    public string FamilyName { get; set; } = "";
    public string GradeName { get; set; } = "";
    public int OccupiedCount { get; set; }
    public bool IsOccupied => OccupiedCount > 0;
    public int DuePromotionCount { get; set; }
}

public sealed class EmployeePromotionPdfRow
{
    public string EmployeeID { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string FormationName { get; set; } = "";
    public string CurrentTitle { get; set; } = "";
    public string CurrentGrade { get; set; } = "";
    public string CurrentStage { get; set; } = "";
    public int CeilingYears { get; set; }
    public int QualifyingAllowance { get; set; }
    public string NextTitle { get; set; } = "";
    public int SeniorityMonths { get; set; }
    public int DelayMonths { get; set; }
    public string DueDateText { get; set; } = "";
    public string StatusText { get; set; } = "";
}

public sealed class HrJobTitlesStatisticsPdfDocument : IDocument
{
    private readonly HrJobTitlesPdfModel _m;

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

    public HrJobTitlesStatisticsPdfDocument(HrJobTitlesPdfModel model)
    {
        _m = model;
    }

    public DocumentMetadata GetMetadata() => new()
    {
        Title = _m.ReportTitle,
        Author = "البنك المركزي العراقي - مديرية شؤون الموارد البشرية",
        Subject = "تقرير إحصائيات الشاغل والمشغول والملاك الوظيفي والترقيات",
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
                    sub.Item().Text("مديرية شؤون الموارد البشرية — التخطيط والملاك الوظيفي").FontSize(8.5f).FontColor(SlateMuted);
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
                        t.Span("نطاق حالة الكادر: ").FontColor(SlateMuted).FontSize(8f);
                        t.Span(_m.StatusScopeName).Bold().FontSize(8.5f).FontColor(BlueAccent);
                    });
                    sub.Item().AlignLeft().Text(t =>
                    {
                        t.Span("القاعدة المعتمدة: ").FontColor(SlateMuted).FontSize(7.5f);
                        t.Span("سقف 4 سنوات = العلاوة 5 | سقف 5 سنوات = العلاوة 6").Bold().FontSize(7.5f).FontColor(GoldAccent);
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
                    c.Item().Text($"معايير التصفية النشطة: {_m.ActiveFiltersSummary}").FontSize(7.5f).FontColor(SlateMuted);
                });
                r.AutoItem().AlignMiddle().Border(1).BorderColor(BorderColor).Background(Colors.White).PaddingHorizontal(8).PaddingVertical(3)
                    .Text("تقرير إحصائي رسمي").Bold().FontSize(8f).FontColor(BlueAccent);
            });
        });
    }

    private void ComposeContent(IContainer container)
    {
        container.Column(col =>
        {
            // 1. Executive KPIs Grid (الشاغل والمشغول + مؤشرات الموارد البشرية)
            col.Item().PaddingBottom(8).Element(ComposeExecutiveKpis);

            // 2. Grades Distribution & Occupancy Table
            col.Item().PaddingBottom(10).Element(ComposeGradesTable);

            // 3. Job Families Occupancy Table (الشاغل والمشغول حسب العوائل الوظيفية)
            if (_m.FamilyStats.Count > 0)
            {
                col.Item().PaddingBottom(10).Element(ComposeJobFamiliesTable);
            }

            // 4. Formations HR & Occupancy Table (إحصائيات التشكيلات الإدارية)
            if (_m.FormationStats.Count > 0)
            {
                col.Item().PaddingBottom(10).Element(ComposeFormationsTable);
            }

            // 5. Detailed Job Titles Occupancy Table (جدول العناوين الوظيفية: الشاغل والمشغول)
            if (_m.JobTitleRows.Count > 0)
            {
                col.Item().PageBreak();
                col.Item().PaddingBottom(10).Element(ComposeJobTitlesOccupancyTable);
            }

            // 6. Filtered Employees Promotion Schedule (كشف استحقاقات الموظفين حسب الفلتر)
            if (_m.EmployeeRows.Count > 0)
            {
                col.Item().PageBreak();
                col.Item().Element(ComposeEmployeesPromotionTable);
            }
        });
    }

    private void ComposeExecutiveKpis(IContainer container)
    {
        double occRate = _m.TotalJobTitlesCount > 0
            ? Math.Round((double)_m.OccupiedJobTitlesCount * 100.0 / _m.TotalJobTitlesCount, 1)
            : 0;
        double vacRate = _m.TotalJobTitlesCount > 0
            ? Math.Round((double)_m.VacantJobTitlesCount * 100.0 / _m.TotalJobTitlesCount, 1)
            : 0;

        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("أولاً: الملخص التنفيذي لإحصائيات الشاغل والمشغول ومؤشرات الموارد البشرية").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            // Row 1: Occupancy & Staffing KPIs (الشاغل والمشغول)
            col.Item().PaddingBottom(4).Row(row =>
            {
                KpiCard(row.RelativeItem(), "إجمالي العناوين بالملاك", _m.TotalJobTitlesCount.ToString(), $"ضمن {_m.TotalJobFamiliesCount} عائلة وظيفية", NavyPrimary);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "العناوين المشغولة (المشغول)", _m.OccupiedJobTitlesCount.ToString(), $"نسبة الإشغال: {occRate}% من العناوين", GreenOk);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "العناوين الشاغرة (الشاغر)", _m.VacantJobTitlesCount.ToString(), $"نسبة الشواغر: {vacRate}% بدون شاغل", GoldAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "العوائل الوظيفية المشغولة", $"{_m.OccupiedJobFamiliesCount} / {_m.TotalJobFamiliesCount}", $"{_m.VacantJobFamiliesCount} عائلة شاغرة بالكامل", BlueAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "إجمالي الموظفين الشاغلين", _m.TotalEmployeesInScope.ToString(), $"المطابق للفلتر: {_m.FilteredEmployeesCount} موظف", NavyPrimary);
            });

            // Row 2: Promotions, Allowances & HR Discipline KPIs
            col.Item().Row(row =>
            {
                KpiCard(row.RelativeItem(), "مستحقون للترقية الآن", _m.DueNowCount.ToString(), "أكملوا السقف والعلاوة المؤهلة", GreenOk);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "قريبو الاستحقاق (6 أشهر)", _m.NearDueCount.ToString(), "يستحقون الترفيع خلال نصف سنة", GoldAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "حالات التسكين الوظيفي", _m.StagnatedCount.ToString(), "ترفيع بالدرجة عند سقف العنوان", BlueAccent);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "حاصلون على قِدم شكر", _m.WithAppreciationLettersCount.ToString(), $"منهم {_m.CappedLettersCount} بلغوا سقف 3 أشهر", GreenOk);
                row.ConstantItem(6);
                KpiCard(row.RelativeItem(), "متأثرون بعقوبات انضباطية", (_m.DelayedByPenaltiesCount + _m.DismissedCount).ToString(), $"{_m.DelayedByPenaltiesCount} تأخير | {_m.DismissedCount} عزل", RedDanger);
            });
        });
    }

    private static void KpiCard(IContainer container, string label, string value, string sub, string accentColor)
    {
        container.Background(CardBg).Border(1).BorderColor(BorderColor).Padding(6).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(SlateMuted);
            c.Item().PaddingVertical(1).Text(value).Bold().FontSize(12f).FontColor(accentColor);
            c.Item().Text(sub).FontSize(7f).FontColor(SlateMuted);
        });
    }

    private void ComposeGradesTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("ثانياً: إحصائيات الشاغل والمشغول واستحقاق الترقية حسب الدرجات الوظيفية والسقوف الزمنية").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(1.4f); // الدرجة
                    cols.RelativeColumn(1.1f); // سقف السنوات
                    cols.RelativeColumn(1.4f); // العلاوة المؤهلة
                    cols.RelativeColumn(1.1f); // إجمالي العناوين
                    cols.RelativeColumn(1.1f); // العناوين المشغولة
                    cols.RelativeColumn(1.1f); // العناوين الشاغرة
                    cols.RelativeColumn(1.2f); // عدد الشاغلين
                    cols.RelativeColumn(1.1f); // مستحق الآن
                    cols.RelativeColumn(1.1f); // قريب الاستحقاق
                    cols.RelativeColumn(1.1f); // تسكين وظيفي
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "الدرجة الوظيفية");
                    HeaderCell(h.Cell(), "سقف الدرجة");
                    HeaderCell(h.Cell(), "العلاوة المؤهلة للترقية");
                    HeaderCell(h.Cell(), "إجمالي العناوين");
                    HeaderCell(h.Cell(), "عناوين مشغولة");
                    HeaderCell(h.Cell(), "عناوين شاغرة");
                    HeaderCell(h.Cell(), "عدد الموظفين الشاغلين");
                    HeaderCell(h.Cell(), "مستحق الآن");
                    HeaderCell(h.Cell(), "قريب الاستحقاق");
                    HeaderCell(h.Cell(), "تسكين وظيفي");
                });

                int i = 0;
                foreach (var g in _m.GradeStats)
                {
                    bool alt = (i++ % 2 == 1);
                    BodyCell(table.Cell(), g.GradeName, alt, bold: true);
                    BodyCell(table.Cell(), $"{g.CeilingYears} سنوات", alt);
                    BodyCell(table.Cell(), $"العلاوة {g.QualifyingAllowanceNum} (المرحلة {g.QualifyingAllowanceNum})", alt, color: BlueAccent, bold: true);
                    BodyCell(table.Cell(), g.TotalTitlesInGrade.ToString(), alt);
                    BodyCell(table.Cell(), g.OccupiedTitlesInGrade.ToString(), alt, color: GreenOk, bold: true);
                    BodyCell(table.Cell(), g.VacantTitlesInGrade.ToString(), alt, color: g.VacantTitlesInGrade > 0 ? GoldAccent : SlateMuted);
                    BodyCell(table.Cell(), g.EmployeesCount.ToString(), alt, bold: true);
                    BodyCell(table.Cell(), g.DueNowCount.ToString(), alt, color: g.DueNowCount > 0 ? GreenOk : SlateMuted, bold: g.DueNowCount > 0);
                    BodyCell(table.Cell(), g.NearDueCount.ToString(), alt, color: g.NearDueCount > 0 ? GoldAccent : SlateMuted);
                    BodyCell(table.Cell(), g.StagnatedCount.ToString(), alt);
                }

                // Totals Row
                FooterCell(table.Cell(), "المجموع الكلي");
                FooterCell(table.Cell(), "—");
                FooterCell(table.Cell(), "—");
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.TotalTitlesInGrade).ToString());
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.OccupiedTitlesInGrade).ToString());
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.VacantTitlesInGrade).ToString());
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.EmployeesCount).ToString());
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.DueNowCount).ToString());
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.NearDueCount).ToString());
                FooterCell(table.Cell(), _m.GradeStats.Sum(x => x.StagnatedCount).ToString());
            });
        });
    }

    private void ComposeJobFamiliesTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("ثالثاً: إحصائيات الشاغل والمشغول حسب العوائل الوظيفية (الأصناف المهنية)").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(28);
                    cols.RelativeColumn(2.6f); // العائلة الوظيفية
                    cols.RelativeColumn(1.2f); // إجمالي العناوين
                    cols.RelativeColumn(1.2f); // العناوين المشغولة
                    cols.RelativeColumn(1.2f); // العناوين الشاغرة
                    cols.RelativeColumn(1.2f); // نسبة الإشغال
                    cols.RelativeColumn(1.3f); // إجمالي الموظفين الشاغلين
                    cols.RelativeColumn(1.3f); // المستحقون للترقية الآن
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "العائلة الوظيفية (الصنف المهني)");
                    HeaderCell(h.Cell(), "إجمالي العناوين");
                    HeaderCell(h.Cell(), "العناوين المشغولة");
                    HeaderCell(h.Cell(), "العناوين الشاغرة");
                    HeaderCell(h.Cell(), "نسبة إشغال العناوين");
                    HeaderCell(h.Cell(), "عدد الموظفين الشاغلين");
                    HeaderCell(h.Cell(), "مستحقون للترقية الآن");
                });

                int idx = 1;
                foreach (var f in _m.FamilyStats)
                {
                    bool alt = (idx % 2 == 0);
                    double rate = f.TotalTitles > 0 ? Math.Round(f.OccupiedTitles * 100.0 / f.TotalTitles, 1) : 0;
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), f.FamilyName, alt, bold: true);
                    BodyCell(table.Cell(), f.TotalTitles.ToString(), alt);
                    BodyCell(table.Cell(), f.OccupiedTitles.ToString(), alt, color: GreenOk, bold: true);
                    BodyCell(table.Cell(), f.VacantTitles.ToString(), alt, color: f.VacantTitles > 0 ? GoldAccent : SlateMuted);
                    BodyCell(table.Cell(), $"{rate}%", alt);
                    BodyCell(table.Cell(), f.TotalEmployees.ToString(), alt, bold: true);
                    BodyCell(table.Cell(), f.DueNowEmployees.ToString(), alt, color: f.DueNowEmployees > 0 ? GreenOk : SlateMuted, bold: f.DueNowEmployees > 0);
                }
            });
        });
    }

    private void ComposeFormationsTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("رابعاً: توزيع الموارد البشرية والإشغال الوظيفي والاستحقاق حسب التشكيلات الإدارية").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(28);
                    cols.RelativeColumn(2.8f); // التشكيل
                    cols.RelativeColumn(1.2f); // عدد الموظفين
                    cols.RelativeColumn(1.1f); // النسبة من الكادر
                    cols.RelativeColumn(1.2f); // عناوين مشغولة
                    cols.RelativeColumn(1.2f); // مستحق الآن
                    cols.RelativeColumn(1.2f); // قريب الاستحقاق
                    cols.RelativeColumn(1.2f); // حاصلون على شكر
                    cols.RelativeColumn(1.2f); // متأثرون بعقوبات
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "التشكيل الإداري / الدائرة / الفرع");
                    HeaderCell(h.Cell(), "عدد الموظفين الشاغلين");
                    HeaderCell(h.Cell(), "النسبة من الكادر");
                    HeaderCell(h.Cell(), "عناوين وظيفية مشغولة");
                    HeaderCell(h.Cell(), "مستحق للترقية الآن");
                    HeaderCell(h.Cell(), "قريب الاستحقاق");
                    HeaderCell(h.Cell(), "حاصلون على كتب شكر");
                    HeaderCell(h.Cell(), "متأثرون بعقوبات");
                });

                int idx = 1;
                foreach (var fm in _m.FormationStats)
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), fm.FormationName, alt, bold: true);
                    BodyCell(table.Cell(), fm.EmployeesCount.ToString(), alt, bold: true);
                    BodyCell(table.Cell(), $"{fm.PercentageOfStaff:F1}%", alt);
                    BodyCell(table.Cell(), fm.OccupiedDistinctTitles.ToString(), alt);
                    BodyCell(table.Cell(), fm.DueNowCount.ToString(), alt, color: fm.DueNowCount > 0 ? GreenOk : SlateMuted, bold: fm.DueNowCount > 0);
                    BodyCell(table.Cell(), fm.NearDueCount.ToString(), alt, color: fm.NearDueCount > 0 ? GoldAccent : SlateMuted);
                    BodyCell(table.Cell(), fm.WithLettersCount.ToString(), alt);
                    BodyCell(table.Cell(), fm.WithPenaltiesCount.ToString(), alt, color: fm.WithPenaltiesCount > 0 ? RedDanger : SlateMuted);
                }
            });
        });
    }

    private void ComposeJobTitlesOccupancyTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"خامساً: كشف العناوين الوظيفية التفصيلي (الشاغل والمشغول) — إجمالي ({_m.JobTitleRows.Count}) عنوان وظيفي").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(30);
                    cols.RelativeColumn(1.0f); // الرمز
                    cols.RelativeColumn(2.4f); // العنوان الوظيفي
                    cols.RelativeColumn(2.0f); // العائلة الوظيفية
                    cols.RelativeColumn(1.3f); // الدرجة المعتمدة
                    cols.RelativeColumn(1.2f); // حالة الإشغال (مشغول / شاغر)
                    cols.RelativeColumn(1.2f); // عدد الشاغلين
                    cols.RelativeColumn(1.3f); // مستحقو الترقية بالعنوان
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "رمز العنوان");
                    HeaderCell(h.Cell(), "العنوان الوظيفي");
                    HeaderCell(h.Cell(), "العائلة الوظيفية");
                    HeaderCell(h.Cell(), "الدرجة المعتمدة");
                    HeaderCell(h.Cell(), "حالة الإشغال");
                    HeaderCell(h.Cell(), "عدد الشاغلين");
                    HeaderCell(h.Cell(), "مستحقو الترقية الآن");
                });

                int idx = 1;
                foreach (var jt in _m.JobTitleRows)
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), string.IsNullOrWhiteSpace(jt.Code) ? "—" : jt.Code, alt);
                    BodyCell(table.Cell(), jt.TitleName, alt, bold: true);
                    BodyCell(table.Cell(), string.IsNullOrWhiteSpace(jt.FamilyName) ? "—" : jt.FamilyName, alt);
                    BodyCell(table.Cell(), string.IsNullOrWhiteSpace(jt.GradeName) ? "—" : jt.GradeName, alt);
                    BodyCell(table.Cell(), jt.IsOccupied ? "مشغول" : "شاغر", alt, color: jt.IsOccupied ? GreenOk : GoldAccent, bold: true);
                    BodyCell(table.Cell(), jt.OccupiedCount.ToString(), alt, bold: jt.IsOccupied);
                    BodyCell(table.Cell(), jt.DuePromotionCount.ToString(), alt, color: jt.DuePromotionCount > 0 ? GreenOk : SlateMuted, bold: jt.DuePromotionCount > 0);
                }
            });
        });
    }

    private void ComposeEmployeesPromotionTable(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text($"سادساً: جدول استحقاقات الترقية والعناوين للموظفين المشمولين بالفلتر ({_m.EmployeeRows.Count} موظف)").Bold().FontSize(9.5f).FontColor(NavyPrimary);

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(26);
                    cols.RelativeColumn(1.0f); // الرقم الوظيفي
                    cols.RelativeColumn(2.1f); // اسم الموظف
                    cols.RelativeColumn(1.7f); // التشكيل
                    cols.RelativeColumn(1.6f); // العنوان الحالي
                    cols.RelativeColumn(1.2f); // الدرجة والمرحلة
                    cols.RelativeColumn(1.3f); // السقف والعلاوة المؤهلة
                    cols.RelativeColumn(1.6f); // العنوان القادم
                    cols.RelativeColumn(0.9f); // القِدم / التأخير
                    cols.RelativeColumn(1.1f); // موعد الاستحقاق
                    cols.RelativeColumn(1.5f); // الحالة
                });

                table.Header(h =>
                {
                    HeaderCell(h.Cell(), "#");
                    HeaderCell(h.Cell(), "الرقم الوظيفي");
                    HeaderCell(h.Cell(), "اسم الموظف");
                    HeaderCell(h.Cell(), "التشكيل الإداري");
                    HeaderCell(h.Cell(), "العنوان الحالي");
                    HeaderCell(h.Cell(), "الدرجة / المرحلة");
                    HeaderCell(h.Cell(), "السقف / العلاوة المؤهلة");
                    HeaderCell(h.Cell(), "العنوان القادم المتوقع");
                    HeaderCell(h.Cell(), "قِدم / تأخير");
                    HeaderCell(h.Cell(), "موعد الاستحقاق");
                    HeaderCell(h.Cell(), "حالة الاستحقاق");
                });

                int idx = 1;
                foreach (var emp in _m.EmployeeRows)
                {
                    bool alt = (idx % 2 == 0);
                    BodyCell(table.Cell(), (idx++).ToString(), alt);
                    BodyCell(table.Cell(), emp.EmployeeID, alt);
                    BodyCell(table.Cell(), emp.EmployeeName, alt, bold: true);
                    BodyCell(table.Cell(), emp.FormationName, alt);
                    BodyCell(table.Cell(), emp.CurrentTitle, alt);
                    BodyCell(table.Cell(), $"{emp.CurrentGrade} / م{emp.CurrentStage}", alt);
                    BodyCell(table.Cell(), $"{emp.CeilingYears} س (العلاوة {emp.QualifyingAllowance})", alt, color: BlueAccent, bold: true);
                    BodyCell(table.Cell(), emp.NextTitle, alt, bold: true);
                    BodyCell(table.Cell(), $"+{emp.SeniorityMonths}ش / -{emp.DelayMonths}ش", alt);
                    BodyCell(table.Cell(), emp.DueDateText, alt, bold: true);
                    BodyCell(table.Cell(), emp.StatusText, alt,
                        color: emp.StatusText.Contains("مستحق الآن") ? GreenOk : emp.StatusText.Contains("محظور") ? RedDanger : SlateDark,
                        bold: emp.StatusText.Contains("مستحق الآن"));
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

    private static void FooterCell(IContainer cell, string text)
    {
        cell.Background(TableHeaderBg)
            .Border(0.5f).BorderColor(BorderColor)
            .PaddingHorizontal(4).PaddingVertical(4)
            .AlignMiddle().AlignCenter()
            .Text(text).Bold().FontSize(8f).FontColor(NavyPrimary);
    }

    private void ComposeFooter(IContainer container)
    {
        container.PaddingTop(4).BorderTop(1).BorderColor(BorderColor).Row(row =>
        {
            row.RelativeItem().Text("البنك المركزي العراقي — منظومة إدارة الموارد البشرية الموحدة (تقرير الشاغل والمشغول والاستحقاق الوظيفي)").FontSize(7.5f).FontColor(SlateMuted);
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

