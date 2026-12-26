using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace API.HR.Node.Services.Systems;

public sealed class ConnectedSystemItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Key { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string? NameKu { get; set; }
    public string? Description { get; set; }
    public string Category { get; set; } = "عام";
    public string LaunchUrl { get; set; } = string.Empty;
    public string LaunchMode { get; set; } = "NewTab"; // "NewTab" | "Iframe"
    public string IconName { get; set; } = "squares-2x2";
    public List<string> AllowedRoles { get; set; } = [];
    public bool PassSsoCode { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecretHash { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed record SsoLaunchPayload(
    string SystemKey,
    string UserId,
    string EmployeeId,
    string Name,
    string? Email,
    IReadOnlyList<string> Roles,
    DateTime IssuedAtUtc);

public sealed record ConnectedSystemSaveResult(ConnectedSystemItem Item, string? GeneratedClientSecret);

public interface IConnectedSystemsService
{
    Task<IReadOnlyList<ConnectedSystemItem>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ConnectedSystemItem>> GetVisibleForUserAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
    Task<ConnectedSystemItem?> FindVisibleByKeyAsync(string key, ClaimsPrincipal user, CancellationToken cancellationToken = default);
    Task<ConnectedSystemSaveResult> SaveAsync(ConnectedSystemItem item, bool regenerateSecret = false, CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default);
    Task<bool> ToggleActiveAsync(string id, CancellationToken cancellationToken = default);
    string BuildLaunchUrl(ConnectedSystemItem item, ClaimsPrincipal user);
    bool TryConsumeLaunchCode(string code, string clientId, string clientSecret, out SsoLaunchPayload? payload);
    bool IsValidLaunchUrl(string? url);
    IReadOnlyList<string> GetAllowedIframeOrigins();
}

public sealed class ConnectedSystemsService : IConnectedSystemsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile IReadOnlyList<string>? _cachedIframeOrigins;

    public ConnectedSystemsService(IWebHostEnvironment env, IMemoryCache cache, IConfiguration configuration)
    {
        _cache = cache;
        _configuration = configuration;
        var appData = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(appData);
        _filePath = Path.Combine(appData, "connected-systems.json");
    }

    public async Task<IReadOnlyList<ConnectedSystemItem>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            return items.OrderBy(x => x.DisplayOrder).ThenBy(x => x.NameAr).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<ConnectedSystemItem>> GetVisibleForUserAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        var all = await GetAllAsync(cancellationToken);
        return all.Where(item => item.IsActive && IsUserAllowed(item, user)).ToList();
    }

    public async Task<ConnectedSystemItem?> FindVisibleByKeyAsync(string key, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key) || user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var visible = await GetVisibleForUserAsync(user, cancellationToken);
        return visible.FirstOrDefault(x => string.Equals(x.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public async Task<ConnectedSystemSaveResult> SaveAsync(
        ConnectedSystemItem item,
        bool regenerateSecret = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsValidLaunchUrl(item.LaunchUrl))
        {
            throw new ArgumentException("رابط النظام غير صالح. يجب أن يبدأ بـ https:// أو مسار محلي /.", nameof(item));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var normalizedKey = NormalizeKey(string.IsNullOrWhiteSpace(item.Key) ? item.NameAr : item.Key);
            string? rawSecret = null;

            var existing = items.FirstOrDefault(x => x.Id == item.Id);
            if (existing is null)
            {
                item.Id = string.IsNullOrWhiteSpace(item.Id) ? Guid.NewGuid().ToString("N") : item.Id;
                item.Key = EnsureUniqueKey(items, normalizedKey, item.Id);
                item.CreatedAtUtc = DateTime.UtcNow;

                if (item.PassSsoCode)
                {
                    item.ClientId = $"sys_{item.Key}_{Guid.NewGuid().ToString("N")[..6]}";
                    rawSecret = GenerateSecretToken();
                    item.ClientSecretHash = HashSecret(rawSecret);
                }

                items.Add(item);
                await WriteUnsafeAsync(items, cancellationToken);
                return new ConnectedSystemSaveResult(item, rawSecret);
            }

            existing.Key = EnsureUniqueKey(items, normalizedKey, existing.Id);
            existing.NameAr = item.NameAr.Trim();
            existing.NameKu = string.IsNullOrWhiteSpace(item.NameKu) ? null : item.NameKu.Trim();
            existing.Description = string.IsNullOrWhiteSpace(item.Description) ? null : item.Description.Trim();
            existing.Category = string.IsNullOrWhiteSpace(item.Category) ? "عام" : item.Category.Trim();
            existing.LaunchUrl = item.LaunchUrl.Trim();
            existing.LaunchMode = item.LaunchMode is "Iframe" or "NewTab" ? item.LaunchMode : "NewTab";
            existing.IconName = string.IsNullOrWhiteSpace(item.IconName) ? "squares-2x2" : item.IconName.Trim();
            existing.AllowedRoles = item.AllowedRoles?.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
            existing.PassSsoCode = item.PassSsoCode;
            existing.IsActive = item.IsActive;
            existing.DisplayOrder = item.DisplayOrder;

            if (existing.PassSsoCode && (regenerateSecret || string.IsNullOrWhiteSpace(existing.ClientId) || string.IsNullOrWhiteSpace(existing.ClientSecretHash)))
            {
                existing.ClientId = string.IsNullOrWhiteSpace(existing.ClientId)
                    ? $"sys_{existing.Key}_{Guid.NewGuid().ToString("N")[..6]}"
                    : existing.ClientId;
                rawSecret = GenerateSecretToken();
                existing.ClientSecretHash = HashSecret(rawSecret);
            }

            await WriteUnsafeAsync(items, cancellationToken);
            return new ConnectedSystemSaveResult(existing, rawSecret);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var removed = items.RemoveAll(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                await WriteUnsafeAsync(items, cancellationToken);
            }
            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ToggleActiveAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var target = items.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (target is null) return false;

            target.IsActive = !target.IsActive;
            await WriteUnsafeAsync(items, cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public string BuildLaunchUrl(ConnectedSystemItem item, ClaimsPrincipal user)
    {
        if (!item.PassSsoCode)
        {
            return item.LaunchUrl;
        }

        var code = GenerateSecretToken();
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var empId = user.FindFirstValue("employee_id") ?? user.Identity?.Name ?? string.Empty;
        var name = user.FindFirstValue("full_name") ?? user.Identity?.Name ?? empId;
        var email = user.FindFirstValue(ClaimTypes.Email)
            ?? user.FindFirstValue("email")
            ?? user.FindFirstValue("preferred_username")
            ?? user.FindFirstValue(ClaimTypes.Upn)
            ?? (user.Identity?.Name?.Contains('@') == true ? user.Identity.Name : null);
        var roles = user.FindAll(ClaimTypes.Role)
            .Concat(user.FindAll("role"))
            .Select(c => c.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var payload = new SsoLaunchPayload(
            item.Key,
            userId,
            empId,
            name,
            email,
            roles,
            DateTime.UtcNow);

        _cache.Set(CacheKey(code), payload, TimeSpan.FromSeconds(60));

        var separator = item.LaunchUrl.Contains('?') ? "&" : "?";
        return $"{item.LaunchUrl}{separator}sso_code={Uri.EscapeDataString(code)}";
    }

    public bool TryConsumeLaunchCode(string code, string clientId, string clientSecret, out SsoLaunchPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return false;
        }

        if (!_cache.TryGetValue<SsoLaunchPayload>(CacheKey(code), out var cached) || cached is null)
        {
            return false;
        }

        // Always single-use: remove immediately on first lookup.
        _cache.Remove(CacheKey(code));

        var items = ReadSyncUnsafe();
        var system = items.FirstOrDefault(x =>
            x.IsActive &&
            x.PassSsoCode &&
            string.Equals(x.Key, cached.SystemKey, StringComparison.OrdinalIgnoreCase));

        if (system is null)
        {
            return false;
        }

        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(clientSecret));

        // 1. Preferred: dedicated per-system ClientId + hashed ClientSecret
        if (!string.IsNullOrWhiteSpace(system.ClientId) &&
            !string.IsNullOrWhiteSpace(system.ClientSecretHash) &&
            string.Equals(system.ClientId, clientId.Trim(), StringComparison.Ordinal))
        {
            var expected = Convert.FromHexString(system.ClientSecretHash);
            if (CryptographicOperations.FixedTimeEquals(expected, actualHash))
            {
                payload = cached;
                return true;
            }
        }

        // 2. Temporary fallback: configured Microsoft ClientId + ClientSecret from IConfiguration (user-secrets / env)
        var msClientId = _configuration["Authentication:Microsoft:ClientId"] ?? _configuration["MicrosoftAuth:ClientId"];
        var msClientSecret = _configuration["Authentication:Microsoft:ClientSecret"] ?? _configuration["MicrosoftAuth:ClientSecret"];
        if (!string.IsNullOrWhiteSpace(msClientId) &&
            !string.IsNullOrWhiteSpace(msClientSecret) &&
            string.Equals(msClientId.Trim(), clientId.Trim(), StringComparison.Ordinal))
        {
            var expectedMs = SHA256.HashData(Encoding.UTF8.GetBytes(msClientSecret));
            if (CryptographicOperations.FixedTimeEquals(expectedMs, actualHash))
            {
                payload = cached;
                return true;
            }
        }

        return false;
    }

    public bool IsValidLaunchUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var trimmed = url.Trim();

        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//") && !trimmed.StartsWith("/\\"))
        {
            return Uri.TryCreate(trimmed, UriKind.Relative, out _);
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));
    }

    private static bool IsUserAllowed(ConnectedSystemItem item, ClaimsPrincipal user)
    {
        if (user.IsInRole("Admin") || item.AllowedRoles.Count == 0)
        {
            return true;
        }

        return item.AllowedRoles.Any(user.IsInRole);
    }

    private static string CacheKey(string code) => $"miniapp_sso_{code}";

    private static string GenerateSecretToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static string HashSecret(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static string NormalizeKey(string raw)
    {
        var sb = new StringBuilder();
        foreach (var ch in raw.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(ch)) sb.Append(ch);
            else if (ch is ' ' or '-' or '_') sb.Append('-');
        }
        var cleaned = sb.ToString().Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? $"sys-{Guid.NewGuid().ToString("N")[..6]}" : cleaned;
    }

    private static string EnsureUniqueKey(List<ConnectedSystemItem> items, string baseKey, string currentId)
    {
        var candidate = baseKey;
        var suffix = 2;
        while (items.Any(x => !string.Equals(x.Id, currentId, StringComparison.OrdinalIgnoreCase) &&
                              string.Equals(x.Key, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{baseKey}-{suffix++}";
        }
        return candidate;
    }

    private async Task<List<ConnectedSystemItem>> ReadUnsafeAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath)) return [];
        var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
        return string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<ConnectedSystemItem>>(json, JsonOptions) ?? [];
    }

    private List<ConnectedSystemItem> ReadSyncUnsafe()
    {
        _gate.Wait();
        try
        {
            if (!File.Exists(_filePath)) return [];
            var json = File.ReadAllText(_filePath);
            return string.IsNullOrWhiteSpace(json)
                ? []
                : JsonSerializer.Deserialize<List<ConnectedSystemItem>>(json, JsonOptions) ?? [];
        }
        finally
        {
            _gate.Release();
        }
    }

    public IReadOnlyList<string> GetAllowedIframeOrigins()
    {
        var cached = _cachedIframeOrigins;
        if (cached is not null)
        {
            return cached;
        }

        var items = ReadSyncUnsafe();
        var origins = ComputeIframeOrigins(items);
        _cachedIframeOrigins = origins;
        return origins;
    }

    private static IReadOnlyList<string> ComputeIframeOrigins(IEnumerable<ConnectedSystemItem> items)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (!item.IsActive || !string.Equals(item.LaunchMode, "Iframe", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (Uri.TryCreate(item.LaunchUrl, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
            {
                set.Add(uri.GetLeftPart(UriPartial.Authority));
            }
        }
        return set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private async Task WriteUnsafeAsync(List<ConnectedSystemItem> items, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(items, JsonOptions);
        await File.WriteAllTextAsync(_filePath, json, cancellationToken);
        _cachedIframeOrigins = ComputeIframeOrigins(items);
    }
}
