using System.Text.Json;

namespace API.HR.Node.Services.HonorBoard;

public sealed class HonorBoardEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public required string EmployeeId { get; set; }
    public string HonorTitle { get; set; } = "التميز الوظيفي";
    public string PeriodLabel { get; set; } = string.Empty;
    public string? Citation { get; set; }
    public bool IsFeatured { get; set; }
    public int DisplayOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string? CreatedBy { get; set; }
}

public interface IHonorBoardService
{
    Task<IReadOnlyList<HonorBoardEntry>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<bool> IsHonoredAsync(string employeeId, CancellationToken cancellationToken = default);
    Task<HonorBoardEntry> AddOrUpdateAsync(HonorBoardEntry entry, CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default);
    Task<bool> ToggleFeaturedAsync(string id, CancellationToken cancellationToken = default);
}

/// <summary>
/// Thread-safe file-backed store for the Honor Board (App_Data/honor-board.json)
/// so entries can be managed without altering the database schema.
/// </summary>
public sealed class HonorBoardService : IHonorBoardService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public HonorBoardService(IWebHostEnvironment env)
    {
        var appData = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(appData);
        _filePath = Path.Combine(appData, "honor-board.json");
    }

    public async Task<IReadOnlyList<HonorBoardEntry>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            return items
                .OrderByDescending(x => x.IsFeatured)
                .ThenBy(x => x.DisplayOrder)
                .ThenByDescending(x => x.CreatedAtUtc)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> IsHonoredAsync(string employeeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(employeeId))
        {
            return false;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            return items.Any(x => string.Equals(x.EmployeeId, employeeId.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<HonorBoardEntry> AddOrUpdateAsync(HonorBoardEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.EmployeeId);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var existing = items.FirstOrDefault(x => x.Id == entry.Id);
            if (existing is null)
            {
                entry.Id = string.IsNullOrWhiteSpace(entry.Id) ? Guid.NewGuid().ToString("N") : entry.Id;
                entry.EmployeeId = entry.EmployeeId.Trim();
                entry.CreatedAtUtc = DateTime.UtcNow;
                items.Add(entry);
            }
            else
            {
                existing.EmployeeId = entry.EmployeeId.Trim();
                existing.HonorTitle = entry.HonorTitle;
                existing.PeriodLabel = entry.PeriodLabel;
                existing.Citation = entry.Citation;
                existing.IsFeatured = entry.IsFeatured;
                existing.DisplayOrder = entry.DisplayOrder;
            }

            await WriteUnsafeAsync(items, cancellationToken);
            return existing ?? entry;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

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

    public async Task<bool> ToggleFeaturedAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadUnsafeAsync(cancellationToken);
            var target = items.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                return false;
            }

            target.IsFeatured = !target.IsFeatured;
            await WriteUnsafeAsync(items, cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<List<HonorBoardEntry>> ReadUnsafeAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<HonorBoardEntry>>(json, JsonOptions) ?? [];
    }

    private async Task WriteUnsafeAsync(List<HonorBoardEntry> items, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(items, JsonOptions);
        await File.WriteAllTextAsync(_filePath, json, cancellationToken);
    }
}
