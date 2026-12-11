using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace API.HR.Node.Services.Audit;

public static class ActivityCategories
{
    public const string Auth = "Auth";               // تسجيل الدخول والخروج
    public const string Navigation = "Navigation";   // التنقل بين الصفحات ومدة البقاء
    public const string Dropdown = "Dropdown";       // تغيير القوائم المنسدلة
    public const string Search = "Search";           // الكتابة في حقول البحث والإدخال
    public const string Click = "Click";             // نقر الأزرار والتبويبات
    public const string Security = "Security";       // العمليات الأمنية وتغييرات البيانات
}

public sealed record UserActivityEvent
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
    public string SessionId { get; init; } = string.Empty;
    public string UserId { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string? EmployeeId { get; init; }
    public string? EmployeeName { get; init; }
    public string? UserRole { get; init; }
    public string Category { get; init; } = ActivityCategories.Click;
    public string ActionCode { get; init; } = string.Empty;
    public string ActionTitle { get; init; } = string.Empty;
    public string? PagePath { get; init; }
    public string? PageTitle { get; init; }
    public string? ElementLabel { get; init; }
    public string? ValueText { get; init; }
    public int? DurationSeconds { get; init; }
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
    public bool Success { get; init; } = true;
}

public sealed record ClientActivityBatchItem(
    string? Category,
    string? ActionCode,
    string? ActionTitle,
    string? PagePath,
    string? PageTitle,
    string? ElementLabel,
    string? ValueText,
    int? DurationSeconds,
    string? SessionId);

public sealed record UserActivitySummaryDto(
    string UserId,
    string UserName,
    string? EmployeeId,
    string? EmployeeName,
    string? UserRole,
    int TotalEvents,
    int LoginCount,
    int PageViewCount,
    int SearchCount,
    int DropdownCount,
    int ClickCount,
    int SecurityCount,
    DateTimeOffset FirstSeenUtc,
    DateTimeOffset LastSeenUtc,
    string? LastPagePath,
    string? LastActionTitle,
    bool IsOnlineNow);

public interface IUserActivityService
{
    void RecordEvent(UserActivityEvent evt);

    void RecordFromPrincipal(
        ClaimsPrincipal? principal,
        string category,
        string actionCode,
        string actionTitle,
        string? pagePath = null,
        string? pageTitle = null,
        string? elementLabel = null,
        string? valueText = null,
        int? durationSeconds = null,
        string? sessionId = null,
        string? ipAddress = null,
        string? userAgent = null,
        bool success = true);

    IReadOnlyList<UserActivityEvent> GetRecentEvents(
        DateTimeOffset? fromUtc = null,
        string? userFilter = null,
        string? categoryFilter = null,
        string? searchQuery = null,
        int maxCount = 1000);

    IReadOnlyList<UserActivitySummaryDto> GetUserSummaries(DateTimeOffset? fromUtc = null);

    static string ResolveArabicPageTitle(string? path) => UserActivityService.GetArabicPageTitle(path);
}

public sealed class UserActivityService : IUserActivityService, IHostedService, IDisposable
{
    private const int MaxMemoryEvents = 25_000;
    private readonly string _logsFolder;
    private readonly ILogger<UserActivityService> _logger;
    private readonly Channel<UserActivityEvent> _writeChannel;
    private readonly ConcurrentQueue<UserActivityEvent> _memoryEvents = new();
    private int _memoryCount;
    private CancellationTokenSource? _cts;
    private Task? _writerTask;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public UserActivityService(IWebHostEnvironment env, ILogger<UserActivityService> logger)
    {
        _logger = logger;
        _logsFolder = Path.Combine(env.ContentRootPath, "App_Data", "ActivityLogs");
        Directory.CreateDirectory(_logsFolder);

        _writeChannel = Channel.CreateBounded<UserActivityEvent>(new BoundedChannelOptions(10_000)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false
        });
    }

    // P0-Final (FC-08): tamper-evident hash chain state per day file. Guarded by _chainLock
    // because the background writer and the fail-safe direct writer both append.
    private readonly object _chainLock = new();
    private readonly Dictionary<string, DayChainState> _chainStates = new();

    /// <summary>P0-05 / P0-09 retention: activity trail files older than this are deleted.</summary>
    internal static readonly TimeSpan ActivityRetention = TimeSpan.FromDays(180);
    private string? _lastPruneDay;

    private void PruneExpiredActivityFiles()
    {
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        if (_lastPruneDay == today) return;
        _lastPruneDay = today;

        var cutoff = DateTime.UtcNow - ActivityRetention;
        foreach (var file in Directory.EnumerateFiles(_logsFolder, "activity-*.jsonl"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not delete expired activity file {File}.", Path.GetFileName(file));
            }
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        PruneExpiredActivityFiles();
        LoadRecentFilesIntoMemory();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _writerTask = Task.Run(() => ProcessWriteQueueAsync(_cts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // P0-09 (SEC-LOG-02): drain first, cancel last, so queued events reach disk on shutdown.
        _writeChannel.Writer.TryComplete();
        if (_writerTask != null)
        {
            try { await _writerTask.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken); } catch { }
        }
        if (_cts != null)
        {
            try { _cts.Cancel(); } catch { }
        }
    }

    public void RecordEvent(UserActivityEvent evt)
    {
        if (string.IsNullOrWhiteSpace(evt.UserId) && string.IsNullOrWhiteSpace(evt.UserName))
        {
            return;
        }

        EnqueueMemory(evt);

        // P0-Final (FC-08): the queue must never silently lose a security event. When it
        // is full, write the event directly (chained append) and raise a security alert.
        if (!_writeChannel.Writer.TryWrite(evt))
        {
            _logger.LogWarning(
                "User activity write queue is FULL ({Capacity} events); writing event {ActionCode} directly to the audit trail and alerting.",
                10_000, evt.ActionCode);
            AppendDirectToDisk(evt);
        }
    }

    /// <summary>
    /// Fail-safe synchronous chained append used when the bounded queue is full. The
    /// event goes to the same tamper-evident trail, under the same chain lock the
    /// background writer uses, so chain integrity is preserved.
    /// </summary>
    private void AppendDirectToDisk(UserActivityEvent evt)
    {
        try
        {
            var day = evt.TimestampUtc.UtcDateTime.ToString("yyyy-MM-dd");
            var filePath = Path.Combine(_logsFolder, $"activity-{day}.jsonl");
            lock (_chainLock)
            {
                var state = GetChainState(day, filePath);
                var canonical = JsonSerializer.Serialize(evt, JsonOptions);
                var next = ActivityLogChain.Append(state, canonical);
                File.AppendAllText(filePath,
                    ActivityLogChain.WrapLine(next.LastSequence, state.LastHash, next.LastHash, canonical) + "\n",
                    Encoding.UTF8);
                _chainStates[day] = next;
            }
        }
        catch (Exception ex)
        {
            // Last resort: the event could not be persisted. Log loudly — this is a
            // security-relevant failure, not routine noise.
            _logger.LogError(ex, "FAILED to persist user activity event {ActionCode} for user {UserId} — audit event lost.",
                evt.ActionCode, evt.UserId ?? evt.UserName);
        }
    }

    /// <summary>
    /// P0-Final (FC-08): verifies the tamper-evident chain of every activity trail file
    /// still on disk. Files are never modified by verification.
    /// </summary>
    public IReadOnlyList<AuditLogDayVerification> VerifyTrail()
    {
        var results = new List<AuditLogDayVerification>();
        foreach (var file in Directory.EnumerateFiles(_logsFolder, "activity-*.jsonl").OrderBy(f => f))
        {
            try
            {
                var day = Path.GetFileNameWithoutExtension(file)["activity-".Length..];
                results.Add(ActivityLogChain.VerifyDay(day, File.ReadLines(file, Encoding.UTF8), JsonOptions));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not verify activity trail file {File}.", Path.GetFileName(file));
            }
        }
        return results;
    }

    public void RecordFromPrincipal(
        ClaimsPrincipal? principal,
        string category,
        string actionCode,
        string actionTitle,
        string? pagePath = null,
        string? pageTitle = null,
        string? elementLabel = null,
        string? valueText = null,
        int? durationSeconds = null,
        string? sessionId = null,
        string? ipAddress = null,
        string? userAgent = null,
        bool success = true)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var userId = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                     ?? principal.FindFirst("sub")?.Value
                     ?? principal.Identity?.Name
                     ?? "unknown";

        var userName = principal.Identity?.Name
                       ?? principal.FindFirst(ClaimTypes.Email)?.Value
                       ?? userId;

        var empId = principal.FindFirst("employee_id")?.Value
                    ?? principal.FindFirst("EmployeeID")?.Value;

        var empName = principal.FindFirst("employee_name")?.Value
                      ?? principal.FindFirst("full_name")?.Value;

        var roles = principal.FindAll(ClaimTypes.Role).Select(r => r.Value)
            .Concat(principal.FindAll("role").Select(r => r.Value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var cleanPath = NormalizePath(pagePath);
        var resolvedPageTitle = !string.IsNullOrWhiteSpace(pageTitle)
            ? pageTitle
            : GetArabicPageTitle(cleanPath);

        var evt = new UserActivityEvent
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            SessionId = !string.IsNullOrWhiteSpace(sessionId) ? sessionId : $"{userId}_{DateTime.UtcNow:yyyyMMdd}",
            UserId = userId,
            UserName = userName,
            EmployeeId = empId,
            EmployeeName = empName,
            UserRole = roles.Count > 0 ? string.Join(", ", roles) : "Employee",
            Category = category,
            ActionCode = actionCode,
            ActionTitle = actionTitle,
            PagePath = cleanPath,
            PageTitle = resolvedPageTitle,
            ElementLabel = Truncate(elementLabel, 200),
            ValueText = Truncate(valueText, 400),
            DurationSeconds = durationSeconds,
            IpAddress = ipAddress,
            UserAgent = Truncate(userAgent, 300),
            Success = success
        };

        RecordEvent(evt);
    }

    public IReadOnlyList<UserActivityEvent> GetRecentEvents(
        DateTimeOffset? fromUtc = null,
        string? userFilter = null,
        string? categoryFilter = null,
        string? searchQuery = null,
        int maxCount = 1000)
    {
        var query = _memoryEvents.AsEnumerable();

        if (fromUtc.HasValue)
        {
            query = query.Where(e => e.TimestampUtc >= fromUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(userFilter) && !string.Equals(userFilter, "all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(e =>
                string.Equals(e.UserId, userFilter, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(e.UserName, userFilter, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(e.EmployeeId, userFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(categoryFilter) && !string.Equals(categoryFilter, "all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(e => string.Equals(e.Category, categoryFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var q = searchQuery.Trim();
            query = query.Where(e =>
                (e.UserName?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.EmployeeName?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.EmployeeId?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.ActionTitle?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.PageTitle?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.PagePath?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.ElementLabel?.Contains(q, StringComparison.OrdinalIgnoreCase) == true) ||
                (e.ValueText?.Contains(q, StringComparison.OrdinalIgnoreCase) == true));
        }

        return query
            .OrderByDescending(e => e.TimestampUtc)
            .Take(maxCount)
            .ToList();
    }

    public IReadOnlyList<UserActivitySummaryDto> GetUserSummaries(DateTimeOffset? fromUtc = null)
    {
        var now = DateTimeOffset.UtcNow;
        var onlineCutoff = now.AddMinutes(-15);

        var query = _memoryEvents.AsEnumerable();
        if (fromUtc.HasValue)
        {
            query = query.Where(e => e.TimestampUtc >= fromUtc.Value);
        }

        return query
            .GroupBy(e => e.UserName.ToLowerInvariant())
            .Select(g =>
            {
                var ordered = g.OrderByDescending(x => x.TimestampUtc).ToList();
                var latest = ordered[0];
                var first = ordered[^1];
                var isOnline = latest.TimestampUtc >= onlineCutoff &&
                               !string.Equals(latest.ActionCode, "USER_LOGOUT", StringComparison.OrdinalIgnoreCase);

                return new UserActivitySummaryDto(
                    UserId: latest.UserId,
                    UserName: latest.UserName,
                    EmployeeId: ordered.Select(x => x.EmployeeId).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)),
                    EmployeeName: ordered.Select(x => x.EmployeeName).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)),
                    UserRole: ordered.Select(x => x.UserRole).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)),
                    TotalEvents: ordered.Count,
                    LoginCount: ordered.Count(x => x.Category == ActivityCategories.Auth && x.ActionCode.Contains("LOGIN", StringComparison.OrdinalIgnoreCase)),
                    PageViewCount: ordered.Count(x => x.Category == ActivityCategories.Navigation),
                    SearchCount: ordered.Count(x => x.Category == ActivityCategories.Search),
                    DropdownCount: ordered.Count(x => x.Category == ActivityCategories.Dropdown),
                    ClickCount: ordered.Count(x => x.Category == ActivityCategories.Click),
                    SecurityCount: ordered.Count(x => x.Category == ActivityCategories.Security),
                    FirstSeenUtc: first.TimestampUtc,
                    LastSeenUtc: latest.TimestampUtc,
                    LastPagePath: latest.PageTitle ?? latest.PagePath,
                    LastActionTitle: latest.ActionTitle,
                    IsOnlineNow: isOnline);
            })
            .OrderByDescending(u => u.IsOnlineNow)
            .ThenByDescending(u => u.LastSeenUtc)
            .ToList();
    }

    private void EnqueueMemory(UserActivityEvent evt)
    {
        _memoryEvents.Enqueue(evt);
        var count = Interlocked.Increment(ref _memoryCount);
        while (count > MaxMemoryEvents && _memoryEvents.TryDequeue(out _))
        {
            count = Interlocked.Decrement(ref _memoryCount);
        }
    }

    private async Task ProcessWriteQueueAsync(CancellationToken ct)
    {
        var batch = new List<UserActivityEvent>(64);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!await _writeChannel.Reader.WaitToReadAsync(ct))
                {
                    break;
                }

                while (_writeChannel.Reader.TryRead(out var item))
                {
                    batch.Add(item);
                    if (batch.Count >= 64)
                    {
                        break;
                    }
                }

                if (batch.Count > 0)
                {
                    await FlushBatchToDiskAsync(batch, ct);
                    batch.Clear();
                    _consecutiveFailures = 0;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                // Keep the batch and retry (it is flushed with the next write); only a
                // persistently failing batch is dropped, and that is logged.
                if (++_consecutiveFailures >= 5)
                {
                    _logger.LogError(ex, "Dropping {Count} user activity events after repeated write failures.", batch.Count);
                    batch.Clear();
                    _consecutiveFailures = 0;
                }
                else
                {
                    _logger.LogWarning(ex, "Failed to write user activity batch to disk; will retry.");
                }
                await Task.Delay(1000, ct);
            }
        }

        // Flush remaining items on shutdown
        while (_writeChannel.Reader.TryRead(out var remaining))
        {
            batch.Add(remaining);
        }
        if (batch.Count > 0)
        {
            try { await FlushBatchToDiskAsync(batch, CancellationToken.None); } catch { }
        }
    }

    private int _consecutiveFailures;

    private async Task FlushBatchToDiskAsync(List<UserActivityEvent> batch, CancellationToken ct)
    {
        PruneExpiredActivityFiles();
        var groupedByDay = batch.GroupBy(e => e.TimestampUtc.UtcDateTime.ToString("yyyy-MM-dd"));
        foreach (var dayGroup in groupedByDay)
        {
            var filePath = Path.Combine(_logsFolder, $"activity-{dayGroup.Key}.jsonl");
            var sb = new StringBuilder();
            lock (_chainLock)
            {
                var state = GetChainState(dayGroup.Key, filePath);
                foreach (var evt in dayGroup)
                {
                    // P0-Final (FC-08): every event is wrapped in the tamper-evident chain.
                    var canonical = JsonSerializer.Serialize(evt, JsonOptions);
                    var next = ActivityLogChain.Append(state, canonical);
                    sb.AppendLine(ActivityLogChain.WrapLine(next.LastSequence, state.LastHash, next.LastHash, canonical));
                    state = next;
                }
                _chainStates[dayGroup.Key] = state;
            }
            await File.AppendAllTextAsync(filePath, sb.ToString(), Encoding.UTF8, ct);
        }
    }

    /// <summary>
    /// Returns the chain state to append after. Initialized from the tail of the existing
    /// day file so the chain survives restarts; wrapped (chained) lines advance the state,
    /// legacy lines are counted but cannot extend it.
    /// </summary>
    private DayChainState GetChainState(string day, string filePath)
    {
        if (_chainStates.TryGetValue(day, out var cached))
        {
            return cached;
        }

        var state = new DayChainState(0, ActivityLogChain.GenesisHash(day));
        if (File.Exists(filePath))
        {
            foreach (var line in File.ReadLines(filePath, Encoding.UTF8))
            {
                if (ActivityLogChain.TryUnwrap(line, JsonOptions, out var wrapped) && wrapped is not null)
                {
                    state = new DayChainState(wrapped.Sequence, wrapped.EntryHash);
                }
            }
        }
        _chainStates[day] = state;
        return state;
    }

    private void LoadRecentFilesIntoMemory()
    {
        try
        {
            var files = Directory.GetFiles(_logsFolder, "activity-*.jsonl")
                .OrderByDescending(f => f)
                .Take(7)
                .OrderBy(f => f)
                .ToList();

            foreach (var file in files)
            {
                foreach (var line in File.ReadLines(file, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        // P0-Final (FC-08): new lines are chain-wrapped; unwrap the inner
                        // event. Legacy bare-event lines deserialize directly as before.
                        var payload = ActivityLogChain.TryUnwrap(line, JsonOptions, out var wrapped) && wrapped is not null
                            ? wrapped.EventJson
                            : line;
                        var evt = JsonSerializer.Deserialize<UserActivityEvent>(payload, JsonOptions);
                        if (evt != null)
                        {
                            EnqueueMemory(evt);
                        }
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to preload historical user activity files.");
        }
    }

    public static string NormalizePath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return "/";
        var p = rawPath.Trim();
        if (Uri.TryCreate(p, UriKind.Absolute, out var uri))
        {
            p = uri.PathAndQuery;
        }
        if (!p.StartsWith('/')) p = "/" + p;
        return p;
    }

    public static string GetArabicPageTitle(string? path)
    {
        var clean = NormalizePath(path).Split('?')[0].Trim('/').ToLowerInvariant();
        if (string.IsNullOrEmpty(clean)) return "الرئيسية ولوحة المؤشرات";
        if (clean.StartsWith("employees/")) return $"ملف الموظف ({clean["employees/".Length..]})";

        return clean switch
        {
            "portal" => "ملفي الوظيفي",
            "my-feedback" => "مشاركاتي",
            "formation-dashboard" => "لوحة مؤشرات التشكيل الإداري",
            "reports-slider" => "التقارير الإحصائية",
            "general-map" => "الخريطة العامة (خارطة العراق)",
            "canva-reports" => "تقارير Canva الاحترافية",
            "employees" => "سجلات الموظفين",
            "leaves" => "الإجازات والأرصدة",
            "appreciation-letters" => "كتب الشكر والتقدير",
            "courses" => "الدورات التدريبية",
            "admin/feedback" => "تواصل ومشاركات الموظفين",
            "employees/contacts" => "دليل اتصالات الموظفين",
            "employees/gallery" => "معرض صور الموظفين",
            "admin/vehicles" => "عجلات الموظفين",
            "admin/residences" => "عناوين سكن الموظفين",
            "admin/birthdays" => "أعياد ميلاد الموظفين",
            "admin/national-cards" => "البطاقات الوطنية الموحدة",
            "admin/passports" => "جوازات سفر الموظفين",
            "org-hierarchy" => "الهيكل التنظيمي",
            "job-hierarchy" => "الهيكل الوظيفي الشجري",
            "admin/job-classifications" => "العناوين والعوائل الوظيفية",
            "jobtitles" => "استحقاق العناوين والترقيات",
            "salary-scale" => "السلم الوظيفي",
            "admin/salaries" => "الرواتب الشهرية والتشكيلات",
            "workflows" => "المسارات الإدارية",
            "data-import" => "مركز استيراد البيانات (Excel)",
            "admin/lookups" => "إدارة القوائم المنسدلة والترميز",
            "users" => "المستخدمون والأدوار والصلاحيات",
            "user-devices" => "الأجهزة المقترنة",
            "sessions" => "الجلسات السارية",
            "passkeys" => "مفاتيح المرور (Passkeys)",
            "audit" => "سجل التدقيق الأمني",
            "admin/user-analytics" => "تحليلات ومراقبة نشاط المستخدمين",
            "admin/features" => "إدارة الميزات والنظام",
            "design-system" => "نظام التصميم والمكونات",
            "account/login" => "صفحة تسجيل الدخول",
            "account/magiclogin" => "الدخول السريع المؤقت (QR)",
            _ => "/" + clean
        };
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    public void Dispose()
    {
        _cts?.Dispose();
    }
}

