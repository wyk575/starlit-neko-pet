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
    public List<string> Dizzy { get; set; } = [];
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
    private readonly Dictionary<string, string> _lastPicked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _lastCustomPicked = new(StringComparer.OrdinalIgnoreCase);

    private QuoteBook _defaultBook = new();
    private QuoteBook? _userBook;
    private QuoteBook _mergedBook = new();
    private DateTime _lastDefaultWriteUtc = DateTime.MinValue;
    private DateTime _lastUserWriteUtc = DateTime.MinValue;
    private bool _lastUserExisted;

    public string DefaultQuotesPath => _defaultPath;
    public string UserQuotesPath => _userPath;
    public string? LastUserJsonError { get; private set; }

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

    private static QuoteBook? TryReadBook(string path, out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<QuoteBook>(json, ReadOptions);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static List<string> PickOverride(List<string>? userList, List<string>? defaultList)
    {
        if (userList is { Count: > 0 })
        {
            var cleaned = userList.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
            if (cleaned.Count > 0) return cleaned;
        }
        return defaultList ?? [];
    }

    private static List<string> GetList(QuoteBook book, string category) => category switch
    {
        "pet" => book.Pet,
        "shy" => book.Shy,
        "sweet" => book.Sweet,
        "wink" => book.Wink,
        "eat" => book.Eat,
        "stretch" => book.Stretch,
        "curious" => book.Curious,
        "wave" => book.Wave,
        "peek" => book.Peek,
        "combo" => book.Combo,
        "coding" => book.Coding,
        "night" => book.Night,
        "wake" => book.Wake,
        "sleep" => book.Sleep,
        "drag" => book.Drag,
        "sweetHigh" => book.SweetHigh,
        "starCatch" => book.StarCatch,
        "breakReminder" => book.BreakReminder,
        "nightReminder" => book.NightReminder,
        "run" => book.Run,
        "trip" => book.Trip,
        "dance" => book.Dance,
        "pout" => book.Pout,
        "dizzy" => book.Dizzy,
        _ => book.Sweet
    };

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

        _defaultBook = TryReadBook(_defaultPath, out _) ?? new QuoteBook();
        if (userExists)
        {
            _userBook = TryReadBook(_userPath, out string? usrErr);
            LastUserJsonError = usrErr;
        }
        else
        {
            _userBook = null;
            LastUserJsonError = null;
        }

        var defBook = _defaultBook;
        var usrBook = _userBook;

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
            Dizzy = PickOverride(usrBook?.Dizzy, defBook.Dizzy),
        };

        _lastDefaultWriteUtc = defWrite;
        _lastUserWriteUtc = usrWrite;
        _lastUserExisted = userExists;
    }

    private string PickNoRepeat(List<string> pool, string category, Dictionary<string, string> lastMap)
    {
        if (pool.Count == 1) return pool[0];
        lastMap.TryGetValue(category, out string? prev);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            string candidate = pool[_rng.Next(pool.Count)];
            if (candidate != prev)
            {
                lastMap[category] = candidate;
                return candidate;
            }
        }
        return pool[_rng.Next(pool.Count)];
    }

    /// <summary>
    /// Prioritizes custom/modified lines saved in quotes.local.json.
    /// Returns 100% custom when all default lines in this category were replaced,
    /// otherwise prefers custom additions/edits at `preferChance` (default 78%).
    /// Returns null when the category matches the default quotes unchanged.
    /// </summary>
    public string? TryPickCustom(string category, double preferChance = 0.78)
    {
        ReloadIfNeeded();
        if (_userBook == null) return null;

        var usrList = GetList(_userBook, category);
        var cleanUsr = usrList
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToList();
        if (cleanUsr.Count == 0) return null;

        var defList = GetList(_defaultBook, category);
        var defSet = new HashSet<string>(
            defList.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
            StringComparer.Ordinal);

        var customOnly = cleanUsr.Where(s => !defSet.Contains(s)).ToList();
        bool allCustom = customOnly.Count == cleanUsr.Count;
        bool trimmedList = customOnly.Count == 0 && cleanUsr.Count < defSet.Count;

        if (allCustom)
            return PickNoRepeat(cleanUsr, category, _lastCustomPicked);

        if (customOnly.Count > 0)
            return _rng.NextDouble() < preferChance
                ? PickNoRepeat(customOnly, category, _lastCustomPicked)
                : null;

        if (trimmedList)
            return _rng.NextDouble() < preferChance
                ? PickNoRepeat(cleanUsr, category, _lastCustomPicked)
                : null;

        return null;
    }

    public string Pick(string category)
    {
        ReloadIfNeeded();
        List<string> pool = GetList(_mergedBook, category);

        if (pool.Count == 0)
            pool = _mergedBook.Sweet.Count > 0 ? _mergedBook.Sweet : ["喵～我一直在这里陪着你呢！"];

        return PickNoRepeat(pool, category, _lastPicked);
    }

    public string PickIdleAmbient()
    {
        int hour = DateTime.Now.Hour;
        if (hour >= 22 || hour < 5)
            return _rng.NextDouble() < 0.65 ? Pick("night") : Pick("sweet");
        return _rng.NextDouble() < 0.45 ? Pick("coding") : Pick("sweet");
    }
}
