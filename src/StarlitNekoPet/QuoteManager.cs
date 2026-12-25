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
    public List<string> SweetHigh { get; set; } = [];
    public List<string> StarCatch { get; set; } = [];
    public List<string> BreakReminder { get; set; } = [];
    public List<string> NightReminder { get; set; } = [];
    public List<string> Run { get; set; } = [];
    public List<string> Trip { get; set; } = [];
    public List<string> Dance { get; set; } = [];
    public List<string> Pout { get; set; } = [];
}

public sealed class QuoteManager
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _defaultPath;
    private readonly string _userPath;
    private readonly Random _rng = new();
    private readonly Dictionary<string, string> _lastPicked = new();

    private QuoteBook _mergedBook = new();
    private DateTime _lastDefaultWriteUtc = DateTime.MinValue;
    private DateTime _lastUserWriteUtc = DateTime.MinValue;
    private bool _lastUserExisted;

    public string DefaultQuotesPath => _defaultPath;
    public string UserQuotesPath => _userPath;

    public QuoteManager(string defaultQuotesPath, string userDataDir)
    {
        _defaultPath = defaultQuotesPath;
        Directory.CreateDirectory(userDataDir);
        _userPath = Path.Combine(userDataDir, "quotes.local.json");
        ReloadIfNeeded(force: true);
    }

    public string EnsureUserQuotesFile()
    {
        string? dir = Path.GetDirectoryName(_userPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        if (!File.Exists(_userPath))
        {
            if (File.Exists(_defaultPath))
            {
                File.Copy(_defaultPath, _userPath, overwrite: false);
            }
            else
            {
                string json = JsonSerializer.Serialize(_mergedBook, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_userPath, json);
            }
        }
        return _userPath;
    }

    private static QuoteBook? TryReadBook(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<QuoteBook>(json, ReadOptions);
        }
        catch
        {
            return null;
        }
    }

    private static List<string> PickOverride(List<string>? userList, List<string>? defaultList)
    {
        if (userList is { Count: > 0 }) return userList;
        return defaultList ?? [];
    }

    public void ReloadIfNeeded(bool force = false)
    {
        bool defaultExists = File.Exists(_defaultPath);
        bool userExists = File.Exists(_userPath);
        DateTime defWrite = defaultExists ? File.GetLastWriteTimeUtc(_defaultPath) : DateTime.MinValue;
        DateTime usrWrite = userExists ? File.GetLastWriteTimeUtc(_userPath) : DateTime.MinValue;

        if (!force
            && defWrite == _lastDefaultWriteUtc
            && usrWrite == _lastUserWriteUtc
            && userExists == _lastUserExisted)
        {
            return;
        }

        var defBook = TryReadBook(_defaultPath) ?? new QuoteBook();
        var usrBook = userExists ? TryReadBook(_userPath) : null;

        // If user edited invalid JSON temporarily, fall back cleanly to default book (or previous valid merge)
        _mergedBook = new QuoteBook
        {
            Pet = PickOverride(usrBook?.Pet, defBook.Pet),
            Shy = PickOverride(usrBook?.Shy, defBook.Shy),
            Sweet = PickOverride(usrBook?.Sweet, defBook.Sweet),
            Wink = PickOverride(usrBook?.Wink, defBook.Wink),
            Eat = PickOverride(usrBook?.Eat, defBook.Eat),
            Stretch = PickOverride(usrBook?.Stretch, defBook.Stretch),
            Curious = PickOverride(usrBook?.Curious, defBook.Curious),
            Wave = PickOverride(usrBook?.Wave, defBook.Wave),
            Peek = PickOverride(usrBook?.Peek, defBook.Peek),
            Combo = PickOverride(usrBook?.Combo, defBook.Combo),
            Coding = PickOverride(usrBook?.Coding, defBook.Coding),
            Night = PickOverride(usrBook?.Night, defBook.Night),
            Wake = PickOverride(usrBook?.Wake, defBook.Wake),
            Sleep = PickOverride(usrBook?.Sleep, defBook.Sleep),
            Drag = PickOverride(usrBook?.Drag, defBook.Drag),
            SweetHigh = PickOverride(usrBook?.SweetHigh, defBook.SweetHigh),
            StarCatch = PickOverride(usrBook?.StarCatch, defBook.StarCatch),
            BreakReminder = PickOverride(usrBook?.BreakReminder, defBook.BreakReminder),
            NightReminder = PickOverride(usrBook?.NightReminder, defBook.NightReminder),
            Run = PickOverride(usrBook?.Run, defBook.Run),
            Trip = PickOverride(usrBook?.Trip, defBook.Trip),
            Dance = PickOverride(usrBook?.Dance, defBook.Dance),
            Pout = PickOverride(usrBook?.Pout, defBook.Pout),
        };

        _lastDefaultWriteUtc = defWrite;
        _lastUserWriteUtc = usrWrite;
        _lastUserExisted = userExists;
    }

    public string Pick(string category)
    {
        ReloadIfNeeded();
        List<string> pool = category switch
        {
            "pet" => _mergedBook.Pet,
            "shy" => _mergedBook.Shy,
            "sweet" => _mergedBook.Sweet,
            "wink" => _mergedBook.Wink,
            "eat" => _mergedBook.Eat,
            "stretch" => _mergedBook.Stretch,
            "curious" => _mergedBook.Curious,
            "wave" => _mergedBook.Wave,
            "peek" => _mergedBook.Peek,
            "combo" => _mergedBook.Combo,
            "coding" => _mergedBook.Coding,
            "night" => _mergedBook.Night,
            "wake" => _mergedBook.Wake,
            "sleep" => _mergedBook.Sleep,
            "drag" => _mergedBook.Drag,
            "sweetHigh" => _mergedBook.SweetHigh,
            "starCatch" => _mergedBook.StarCatch,
            "breakReminder" => _mergedBook.BreakReminder,
            "nightReminder" => _mergedBook.NightReminder,
            "run" => _mergedBook.Run,
            "trip" => _mergedBook.Trip,
            "dance" => _mergedBook.Dance,
            "pout" => _mergedBook.Pout,
            _ => _mergedBook.Sweet
        };

        if (pool.Count == 0)
            pool = _mergedBook.Sweet.Count > 0 ? _mergedBook.Sweet : ["喵～我一直在这里陪着你呢！"];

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
