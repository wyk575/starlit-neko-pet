using System.IO;
using System.Text;
using System.Text.Json;

namespace StarlitNekoPet;

public sealed record QuoteCategoryInfo(string Key, string Label, string VoiceCategory, string Hint);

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
    public static readonly IReadOnlyList<QuoteCategoryInfo> Categories =
    [
        new("pet",           "摸摸头",         "pet",        "单击摸头开心跳跃时"),
        new("shy",           "害羞脸红",       "shy",        "摸头触发害羞扭捏动作时"),
        new("sweet",         "甜蜜情话",       "sweet",      "右键「听猫猫说句情话」时"),
        new("sweetHigh",     "高好感专属情话", "sweet",      "Lv.4 以上听情话时专属触发"),
        new("wink",          "Wink 比心",      "wink",       "点击比心飞吻或随机触发时"),
        new("dance",         "开心转圈舞",     "dance",      "随机跳舞或抓到星星庆祝时"),
        new("pout",          "叉腰鼓嘴傲娇",   "pout",       "随机傲娇鼓嘴动作时"),
        new("eat",           "啃小鱼干",       "eat",        "投喂星光小鱼干时"),
        new("wave",          "挥手打招呼",     "wave",       "挥手动作或探头滑出时"),
        new("curious",       "歪头好奇",       "curious",    "歪头好奇动作时"),
        new("stretch",       "伸大懒腰",       "stretch",    "伸懒腰动作时"),
        new("peek",          "贴边探头",       "peek",       "从屏幕边缘点她滑出时"),
        new("combo",         "5连击彩蛋",      "combo",      "2.2 秒内连摸 5 下触发"),
        new("dizzy",         "连点晕头警告",   "dizzy",      "狂点 9 下防玩坏警告时"),
        new("run",           "追星星出发",     "starlaunch", "抛出小星星猫猫开跑时"),
        new("trip",          "摔倒不气馁",     "trip",       "追星星 18% 概率摔倒时"),
        new("starCatch",     "抓到小星星",     "starcatch",  "扑住小星星邀功时"),
        new("breakReminder", "久坐喝水提醒",   "break",      "定时久坐喝水提醒时"),
        new("nightReminder", "深夜催睡提醒",   "night",      "23:30~04:00 催睡提醒时"),
        new("coding",        "平时陪伴冒泡",   "sweet",      "白天安静待机偶尔冒泡时"),
        new("night",         "晚间闲置气泡",   "night",      "夜晚安静待机偶尔冒泡时"),
        new("wake",          "醒来问候",       "wake",       "睡觉时轻点叫醒她"),
        new("sleep",         "哄睡觉",         "sleep",      "右键「哄猫猫睡觉」时"),
        new("drag",          "被拎起来",       "drag",       "按住拖动猫猫时"),
    ];

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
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
    public string UserDataDir => Path.GetDirectoryName(_userPath) ?? string.Empty;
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

        ReloadIfNeeded();
        if (!File.Exists(_userPath))
        {
            WriteBook(_mergedBook);
            ReloadIfNeeded(force: true);
            return _userPath;
        }

        // Backfill newly introduced categories without overwriting user's existing edits!
        if (_userBook != null)
        {
            bool missingAny = false;
            foreach (var info in Categories)
            {
                var u = GetList(_userBook, info.Key);
                var d = GetList(_defaultBook, info.Key);
                if ((u == null || u.Count == 0) && d.Count > 0)
                {
                    missingAny = true;
                    break;
                }
            }
            if (missingAny)
            {
                WriteBook(CloneBook(_mergedBook));
                ReloadIfNeeded(force: true);
            }
        }

        return _userPath;
    }

    private void WriteBook(QuoteBook book)
    {
        string? dir = Path.GetDirectoryName(_userPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string json = JsonSerializer.Serialize(book, WriteOptions);
        File.WriteAllText(_userPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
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
        return [.. (defaultList ?? [])];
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

    private static void SetList(QuoteBook book, string category, List<string> value)
    {
        switch (category)
        {
            case "pet": book.Pet = value; break;
            case "shy": book.Shy = value; break;
            case "sweet": book.Sweet = value; break;
            case "wink": book.Wink = value; break;
            case "eat": book.Eat = value; break;
            case "stretch": book.Stretch = value; break;
            case "curious": book.Curious = value; break;
            case "wave": book.Wave = value; break;
            case "peek": book.Peek = value; break;
            case "combo": book.Combo = value; break;
            case "coding": book.Coding = value; break;
            case "night": book.Night = value; break;
            case "wake": book.Wake = value; break;
            case "sleep": book.Sleep = value; break;
            case "drag": book.Drag = value; break;
            case "sweetHigh": book.SweetHigh = value; break;
            case "starCatch": book.StarCatch = value; break;
            case "breakReminder": book.BreakReminder = value; break;
            case "nightReminder": book.NightReminder = value; break;
            case "run": book.Run = value; break;
            case "trip": book.Trip = value; break;
            case "dance": book.Dance = value; break;
            case "pout": book.Pout = value; break;
            case "dizzy": book.Dizzy = value; break;
        }
    }

    private static QuoteBook CloneBook(QuoteBook src) => new()
    {
        Pet = [.. src.Pet],
        Shy = [.. src.Shy],
        Sweet = [.. src.Sweet],
        Wink = [.. src.Wink],
        Eat = [.. src.Eat],
        Stretch = [.. src.Stretch],
        Curious = [.. src.Curious],
        Wave = [.. src.Wave],
        Peek = [.. src.Peek],
        Combo = [.. src.Combo],
        Coding = [.. src.Coding],
        Night = [.. src.Night],
        Wake = [.. src.Wake],
        Sleep = [.. src.Sleep],
        Drag = [.. src.Drag],
        SweetHigh = [.. src.SweetHigh],
        StarCatch = [.. src.StarCatch],
        BreakReminder = [.. src.BreakReminder],
        NightReminder = [.. src.NightReminder],
        Run = [.. src.Run],
        Trip = [.. src.Trip],
        Dance = [.. src.Dance],
        Pout = [.. src.Pout],
        Dizzy = [.. src.Dizzy],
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

    public IReadOnlyList<string> GetLinesForEdit(string category)
    {
        ReloadIfNeeded();
        return [.. GetList(_mergedBook, category)];
    }

    public IReadOnlyList<string> GetDefaultLines(string category)
    {
        ReloadIfNeeded();
        return [.. GetList(_defaultBook, category)];
    }

    public bool IsCategoryCustomized(string category)
    {
        ReloadIfNeeded();
        if (_userBook == null) return false;
        var usr = GetList(_userBook, category).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
        if (usr.Count == 0) return false;
        var def = GetList(_defaultBook, category).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
        return !usr.SequenceEqual(def, StringComparer.Ordinal);
    }

    public void SaveCategoryLines(string category, IEnumerable<string> lines)
    {
        ReloadIfNeeded();
        var cleaned = lines
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();

        var book = CloneBook(_mergedBook);
        SetList(book, category, cleaned.Count > 0 ? cleaned : [.. GetList(_defaultBook, category)]);
        WriteBook(book);
        ReloadIfNeeded(force: true);
    }

    public void ResetCategoryToDefault(string category)
    {
        ReloadIfNeeded();
        var book = CloneBook(_mergedBook);
        SetList(book, category, [.. GetList(_defaultBook, category)]);
        WriteBook(book);
        ReloadIfNeeded(force: true);
    }

    public void ResetAllToDefault()
    {
        if (File.Exists(_userPath))
            File.Delete(_userPath);
        _lastCustomPicked.Clear();
        ReloadIfNeeded(force: true);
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
