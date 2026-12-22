using System.IO;
using System.Text.Json;

namespace StarlitNekoPet;

public sealed class QuoteBook
{
    public List<string> Pet { get; set; } = [];
    public List<string> Shy { get; set; } = [];
    public List<string> Sweet { get; set; } = [];
    public List<string> Wink { get; set; } = [];
    public List<string> Eat { get; set; } = [];
    public List<string> Stretch { get; set; } = [];
    public List<string> Curious { get; set; } = [];
    public List<string> Wave { get; set; } = [];
    public List<string> Peek { get; set; } = [];
    public List<string> Combo { get; set; } = [];
    public List<string> Coding { get; set; } = [];
    public List<string> Night { get; set; } = [];
    public List<string> Wake { get; set; } = [];
    public List<string> Sleep { get; set; } = [];
    public List<string> Drag { get; set; } = [];
}

public sealed class QuoteManager
{
    private readonly string _path;
    private readonly Random _rng = new();
    private readonly Dictionary<string, string> _lastPicked = new();
    private QuoteBook _book = new();
    private DateTime _lastWriteUtc = DateTime.MinValue;

    public string QuotesPath => _path;

    public QuoteManager(string baseDir)
    {
        _path = Path.Combine(baseDir, "quotes.json");
        ReloadIfNeeded(force: true);
    }

    public void ReloadIfNeeded(bool force = false)
    {
        try
        {
            if (!File.Exists(_path)) return;
            var writeUtc = File.GetLastWriteTimeUtc(_path);
            if (!force && writeUtc <= _lastWriteUtc) return;
            string json = File.ReadAllText(_path);
            var loaded = JsonSerializer.Deserialize<QuoteBook>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (loaded != null)
            {
                _book = loaded;
                _lastWriteUtc = writeUtc;
            }
        }
        catch
        {
            // Keep previous quotes if user temporarily saved invalid JSON
        }
    }

    public string Pick(string category)
    {
        ReloadIfNeeded();
        List<string> pool = category switch
        {
            "pet" => _book.Pet,
            "shy" => _book.Shy,
            "sweet" => _book.Sweet,
            "wink" => _book.Wink,
            "eat" => _book.Eat,
            "stretch" => _book.Stretch,
            "curious" => _book.Curious,
            "wave" => _book.Wave,
            "peek" => _book.Peek,
            "combo" => _book.Combo,
            "coding" => _book.Coding,
            "night" => _book.Night,
            "wake" => _book.Wake,
            "sleep" => _book.Sleep,
            "drag" => _book.Drag,
            _ => _book.Sweet
        };

        if (pool.Count == 0)
            pool = _book.Sweet.Count > 0 ? _book.Sweet : ["喵～我一直在这里陪着你呢！"];

        if (pool.Count == 1) return pool[0];

        _lastPicked.TryGetValue(category, out string? prev);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            string candidate = pool[_rng.Next(pool.Count)];
            if (candidate != prev)
            {
                _lastPicked[category] = candidate;
                return candidate;
            }
        }
        return pool[_rng.Next(pool.Count)];
    }

    public string PickIdleAmbient()
    {
        int hour = DateTime.Now.Hour;
        if (hour >= 22 || hour < 5)
            return _rng.NextDouble() < 0.65 ? Pick("night") : Pick("sweet");
        return _rng.NextDouble() < 0.45 ? Pick("coding") : Pick("sweet");
    }
}
