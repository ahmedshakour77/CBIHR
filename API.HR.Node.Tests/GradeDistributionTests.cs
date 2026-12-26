using System.Reflection;
using System.Security.Claims;
using API.HR.Node.Components.Pages;
using API.HR.Node.Data;
using API.HR.Node.Services.Dashboard;
using API.HR.Node.Services.Localization;
using API.HR.Node.Services.OrganizationalHierarchy;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace API.HR.Node.Tests;

public sealed class GradeDistributionTests
{
    // Invented headcounts, head to feet; the third grade is deliberately empty.
    private static readonly int[] Counts = [2, 5, 0, 14, 38, 61, 97, 142, 120, 168, 205, 88, 41, 19];

    [Fact]
    public void BandWidthsAreProportionalToHeadcountAndBandsAreEqualHeight()
    {
        var body = new GradeBodyGeometry(Counts, 310, 28, 704, 370, compressed: false);

        for (var i = 0; i < Counts.Length; i++)
        {
            Assert.Equal(370.0 * Counts[i] / 205, body.BandWidth(i), 6);
            Assert.Equal(body.BandWidth(i) / 2, body.HalfWidthAt(body.BandMiddle(i)), 6);
            Assert.Equal(28 + i * 704.0 / 14, body.BandTop(i), 6);
        }
    }

    [Fact]
    public void OutlineNeverBulgesPastTheNeighbouringGrades()
    {
        var body = new GradeBodyGeometry(Counts, 310, 28, 704, 370, compressed: false);

        for (var i = 0; i < Counts.Length - 1; i++)
        {
            double a = body.BandWidth(i) / 2, b = body.BandWidth(i + 1) / 2;
            for (var s = 0; s <= 20; s++)
            {
                var half = body.HalfWidthAt(body.BandMiddle(i) + body.BandHeight * s / 20);
                Assert.InRange(half, Math.Min(a, b) - 1e-6, Math.Max(a, b) + 1e-6);
            }
        }
    }

    /// <summary>Also writes the page to GD_PREVIEW_DIR, when set, so it can be looked at without a database or login.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PageDrawsAllFourteenGradesAndKeepsUngradedStaffOutOfTheBody(bool compressed)
    {
        var html = await RenderAsync(compressed);

        Assert.Equal(14, html.Split("class=\"gd-band-shape\"").Length - 1);
        Assert.Contains("gd-outside", html);

        if (Environment.GetEnvironmentVariable("GD_PREVIEW_DIR") is { Length: > 0 } dir)
        {
            await File.WriteAllTextAsync(Path.Combine(dir, compressed ? "compressed.html" : "true.html"), html);
        }
    }

    private static async Task<string> RenderAsync(bool compressed)
    {
        string[] names = ["الدرجة العليا أ", "الدرجة العليا ب", "الدرجة الخاصة أ", "الدرجة الخاصة ب", "الدرجة الاولى", "الدرجة الثانية",
            "الدرجة الثالثة", "الدرجة الرابعة", "الدرجة الخامسة", "الدرجة السادسة", "الدرجة السابعة", "الدرجة الثامنة", "الدرجة التاسعة", "الدرجة العاشرة"];
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton<ILanguageService, LanguageService>();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<NavigationManager, StubNavigation>();
        var kpi = new Mock<IFormationKpiService>();
        kpi.Setup(k => k.GetUserFormationAccessAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync((true, (int?)null, []));
        services.AddSingleton(kpi.Object);
        var auth = new Mock<AuthenticationStateProvider>();
        auth.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "test"))));
        services.AddSingleton(auth.Object);
        await using var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var formations = new[] { "دائرة الموارد البشرية", "دائرة تقنية المعلومات", "فرع البصرة" }
                .Select(n => new Formation { Name = n }).ToArray();
            var n = 0;
            void Add(Grade? grade, int count)
            {
                for (var i = 0; i < count; i++)
                    db.Employees.Add(new Employee { EmployeeID = (++n).ToString(), Name = $"موظف {n}", Grade = grade, Formation = formations[n % 3] });
            }
            for (var i = 0; i < Counts.Length; i++) Add(new Grade { Name = names[i] }, Counts[i]);
            Add(null, 7);
            await db.SaveChangesAsync();
        }

        await using var renderer = new PageRenderer(provider, compressed);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = renderer.BeginRenderingComponent(typeof(GradeDistributionPage), ParameterView.Empty);
            await root.QuiescenceTask;
            return root.ToHtmlString();
        });
    }

    private sealed class StubNavigation : NavigationManager
    {
        public StubNavigation() => Initialize("http://localhost/", "http://localhost/grade-distribution");
    }

    // The page declares InteractiveServer; here it renders in place.
    private sealed class PageRenderer(IServiceProvider services, bool compressed) : StaticHtmlRenderer(services, NullLoggerFactory.Instance)
    {
        protected override IComponent ResolveComponentForRenderMode(Type componentType, int? parentComponentId,
            IComponentActivator componentActivator, IComponentRenderMode renderMode)
        {
            var component = componentActivator.CreateInstance(componentType);
            componentType.GetField("isCompressed", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(component, compressed);
            return component;
        }
    }
}
