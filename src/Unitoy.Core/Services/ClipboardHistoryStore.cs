using System.Text.Json;
using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public sealed class ClipboardHistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _storePath;
    private readonly List<ClipboardItem> _items = new();
    private readonly object _gate = new();

    public event Action? HistoryChanged;

    public ClipboardHistoryStore(string? customDirectory = null)
    {
        var dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Unitoy");
        Directory.CreateDirectory(dir);
        _storePath = Path.Combine(dir, "clipboard.json");
    }

    public IReadOnlyList<ClipboardItem> GetItems(string? filter = null)
    {
        lock (_gate)
        {
            IEnumerable<ClipboardItem> query = _items
                .OrderByDescending(i => i.IsPinned)
                .ThenByDescending(i => i.CapturedAt);

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(i => i.Content.Contains(filter, StringComparison.OrdinalIgnoreCase));
            }

            return query.ToList();
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(_storePath)) return;
                var loaded = JsonSerializer.Deserialize<List<ClipboardItem>>(File.ReadAllText(_storePath));
                if (loaded is not null)
                {
                    _items.Clear();
                    foreach (var item in loaded)
                    {
                        if (item is null || string.IsNullOrEmpty(item.Content)) continue;
                        if (string.IsNullOrWhiteSpace(item.Id)) item.Id = Guid.NewGuid().ToString("N");
                        item.SourceApp ??= string.Empty;
                        _items.Add(item);
                    }
                }
            }
            catch
            {
                // Ignore corrupt file
            }
        }
        HistoryChanged?.Invoke();
    }

    public void AddOrPromote(string text, int maxItems = 50, bool persist = true)
    {
        if (string.IsNullOrEmpty(text)) return;

        lock (_gate)
        {
            var existing = _items.FirstOrDefault(i => string.Equals(i.Content, text, StringComparison.Ordinal));
            if (existing is not null)
            {
                existing.CapturedAt = DateTimeOffset.Now;
            }
            else
            {
                _items.Insert(0, new ClipboardItem
                {
                    Content = text,
                    CapturedAt = DateTimeOffset.Now
                });
            }

            Trim(maxItems);
            if (persist) SaveUnlocked();
        }

        HistoryChanged?.Invoke();
    }

    public void TogglePin(string id, bool persist = true)
    {
        lock (_gate)
        {
            var item = _items.FirstOrDefault(i => i.Id == id);
            if (item is null) return;
            item.IsPinned = !item.IsPinned;
            if (persist) SaveUnlocked();
        }
        HistoryChanged?.Invoke();
    }

    public void Remove(string id, bool persist = true)
    {
        lock (_gate)
        {
            _items.RemoveAll(i => i.Id == id);
            if (persist) SaveUnlocked();
        }
        HistoryChanged?.Invoke();
    }

    public void ClearUnpinned(bool persist = true)
    {
        lock (_gate)
        {
            _items.RemoveAll(i => !i.IsPinned);
            if (persist) SaveUnlocked();
        }
        HistoryChanged?.Invoke();
    }

    private void Trim(int maxItems)
    {
        int limit = Math.Max(1, maxItems);
        var unpinned = _items.Where(i => !i.IsPinned).OrderByDescending(i => i.CapturedAt).ToList();
        if (unpinned.Count <= limit) return;
        foreach (var old in unpinned.Skip(limit))
        {
            _items.Remove(old);
        }
    }

    private void SaveUnlocked()
    {
        try
        {
            var tmp = _storePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_items, JsonOptions));
            File.Move(tmp, _storePath, overwrite: true);
        }
        catch
        {
            // Ignore transient IO locks
        }
    }
}
