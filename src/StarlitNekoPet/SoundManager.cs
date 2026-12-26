using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Threading;

namespace StarlitNekoPet;

public enum VoiceSourceMode
{
    CustomFirst = 0,  // 私人语音优先，缺失回退官方
    OfficialOnly = 1, // 仅使用官方语音
    CustomOnly = 2    // 仅使用私人语音 + 风铃
}

public sealed record CustomVoiceItem(string FileName, string FullPath, string Category, string Caption);

public sealed class SoundManager : IDisposable
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _soundsDir;
    private readonly string _userSoundsDir;
    private readonly string _userCaptionsPath;
    private readonly Random _rng = new();

    private readonly Dictionary<string, List<string>> _officialVoices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _officialCaptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _customVoices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _customCaptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _chimes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _lastVoice = new(StringComparer.OrdinalIgnoreCase);

    private readonly MediaPlayer _chimePlayer = new();
    private readonly MediaPlayer _voicePlayer = new();
    private readonly DispatcherTimer _voiceDelayTimer;
    private string? _pendingVoicePath;
    private long _lastChimeTickMs;
    private long _lastVoiceTickMs;
    private DateTime _lastCustomDirWriteUtc = DateTime.MinValue;
    private DateTime _lastCustomCapWriteUtc = DateTime.MinValue;

    public bool Enabled { get; set; } = true;
    public double Volume { get; set; } = 0.75;
    public VoiceSourceMode VoiceMode { get; set; } = VoiceSourceMode.CustomFirst;
    public string UserSoundsDir => _userSoundsDir;

    public SoundManager(string baseDir, string userDataDir)
    {
        _soundsDir = Path.Combine(baseDir, "Assets", "Sounds");
        _userSoundsDir = Path.Combine(userDataDir, "Sounds");
        _userCaptionsPath = Path.Combine(_userSoundsDir, "voice_captions.local.json");

        _voiceDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(95) };
        _voiceDelayTimer.Tick += (_, _) =>
        {
            _voiceDelayTimer.Stop();
            if (!Enabled || string.IsNullOrEmpty(_pendingVoicePath)) return;
            PlayOn(_voicePlayer, _pendingVoicePath, Volume);
        };

        LoadOfficialSoundIndex();
        ReloadCustomSounds(force: true);
    }

    private void LoadOfficialSoundIndex()
    {
        _officialVoices.Clear();
        _chimes.Clear();
        _officialCaptions.Clear();
        if (!Directory.Exists(_soundsDir)) return;

        foreach (string file in Directory.EnumerateFiles(_soundsDir, "*.wav"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.StartsWith("chime_", StringComparison.OrdinalIgnoreCase))
            {
                string key = name["chime_".Length..];
                _chimes[key] = file;
            }
            else if (name.StartsWith("voice_", StringComparison.OrdinalIgnoreCase))
            {
                string category = ExtractVoiceCategory(name);
                if (!_officialVoices.TryGetValue(category, out var list))
                {
                    list = [];
                    _officialVoices[category] = list;
                }
                list.Add(file);
            }
        }

        try
        {
            string capPath = Path.Combine(_soundsDir, "voice_captions.json");
            if (File.Exists(capPath))
            {
                string json = File.ReadAllText(capPath);
                var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (map != null)
                {
                    foreach (var kv in map)
                        _officialCaptions[kv.Key] = kv.Value;
                }
            }
        }
        catch
        {
            // Ignore malformed caption file
        }
    }

    private static string ExtractVoiceCategory(string fileNameWithoutExt)
    {
        string rest = fileNameWithoutExt.StartsWith("voice_", StringComparison.OrdinalIgnoreCase)
            ? fileNameWithoutExt["voice_".Length..]
            : fileNameWithoutExt;
        int sep = rest.IndexOf('_');
        return sep > 0 ? rest[..sep] : rest;
    }

    public void EnsureUserSoundsGuide()
    {
        Directory.CreateDirectory(_userSoundsDir);
        string guidePath = Path.Combine(_userSoundsDir, "使用说明.txt");
        if (!File.Exists(guidePath))
        {
            string text =
                "星夜猫耳桌宠 - 本地私人语音目录\r\n" +
                "================================\r\n" +
                "推荐直接打开桌宠的「台词与私人语音工坊」可视化导入，会自动命名并归类！\r\n" +
                "如果手动放入 .wav 或 .mp3 文件，请按以下前缀命名：\r\n" +
                "  voice_pet_1.mp3        （摸摸头）\r\n" +
                "  voice_shy_1.mp3        （害羞脸红）\r\n" +
                "  voice_sweet_1.mp3      （甜蜜情话）\r\n" +
                "  voice_wink_1.mp3       （Wink 比心）\r\n" +
                "  voice_dance_1.mp3      （开心转圈舞）\r\n" +
                "  voice_pout_1.mp3       （叉腰鼓嘴傲娇）\r\n" +
                "  voice_eat_1.mp3        （啃小鱼干）\r\n" +
                "  voice_starlaunch_1.mp3 （追星星出发）\r\n" +
                "  voice_trip_1.mp3       （摔倒不气馁）\r\n" +
                "  voice_starcatch_1.mp3  （抓到小星星）\r\n" +
                "  voice_dizzy_1.mp3      （连点晕头警告）\r\n" +
                "同步气泡字幕保存在 voice_captions.local.json 中，更新程序不会丢失。\r\n";
            File.WriteAllText(guidePath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    public void ReloadCustomSounds(bool force = false)
    {
        bool dirExists = Directory.Exists(_userSoundsDir);
        DateTime dirWrite = dirExists ? Directory.GetLastWriteTimeUtc(_userSoundsDir) : DateTime.MinValue;
        bool capExists = File.Exists(_userCaptionsPath);
        DateTime capWrite = capExists ? File.GetLastWriteTimeUtc(_userCaptionsPath) : DateTime.MinValue;

        if (!force && dirWrite == _lastCustomDirWriteUtc && capWrite == _lastCustomCapWriteUtc)
            return;

        _customVoices.Clear();
        _customCaptions.Clear();
        _lastCustomDirWriteUtc = dirWrite;
        _lastCustomCapWriteUtc = capWrite;

        if (!dirExists) return;

        foreach (string file in Directory.EnumerateFiles(_userSoundsDir))
        {
            string ext = Path.GetExtension(file);
            if (!ext.Equals(".wav", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
                continue;

            string name = Path.GetFileNameWithoutExtension(file);
            string category = ExtractVoiceCategory(name);
            if (!_customVoices.TryGetValue(category, out var list))
            {
                list = [];
                _customVoices[category] = list;
            }
            list.Add(file);
        }

        if (capExists)
        {
            try
            {
                string json = File.ReadAllText(_userCaptionsPath);
                var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (map != null)
                {
                    foreach (var kv in map)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                            _customCaptions[kv.Key] = kv.Value.Trim();
                    }
                }
            }
            catch
            {
                // Ignore malformed custom caption file
            }
        }
    }

    private void SaveCustomCaptions()
    {
        Directory.CreateDirectory(_userSoundsDir);
        string json = JsonSerializer.Serialize(_customCaptions, WriteOptions);
        File.WriteAllText(_userCaptionsPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public bool HasCustomVoices(string voiceCategory)
    {
        ReloadCustomSounds();
        return _customVoices.TryGetValue(voiceCategory, out var list) && list.Count > 0;
    }

    public IReadOnlyList<CustomVoiceItem> GetCustomVoices(string voiceCategory)
    {
        ReloadCustomSounds();
        if (!_customVoices.TryGetValue(voiceCategory, out var list))
            return [];

        return list
            .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                string fileName = Path.GetFileName(p);
                string keyNoExt = Path.GetFileNameWithoutExtension(p);
                string caption = _customCaptions.TryGetValue(fileName, out var c1)
                    ? c1
                    : _customCaptions.TryGetValue(keyNoExt, out var c2)
                        ? c2
                        : string.Empty;
                return new CustomVoiceItem(fileName, p, voiceCategory, caption);
            })
            .ToList();
    }

    public CustomVoiceItem ImportCustomVoice(string voiceCategory, string sourceFilePath, string? caption = null)
    {
        string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
        if (ext is not ".wav" and not ".mp3")
            throw new InvalidOperationException("目前支持导入 .wav 或 .mp3 音频文件哦。");

        EnsureUserSoundsGuide();
        string safeCat = new string(voiceCategory.Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrEmpty(safeCat)) safeCat = "sweet";

        string fileName = $"voice_{safeCat}_custom_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..4]}{ext}";
        string dstPath = Path.Combine(_userSoundsDir, fileName);
        File.Copy(sourceFilePath, dstPath, overwrite: false);

        string cleanCaption = (caption ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(cleanCaption))
        {
            _customCaptions[fileName] = cleanCaption;
            SaveCustomCaptions();
        }

        ReloadCustomSounds(force: true);
        return new CustomVoiceItem(fileName, dstPath, safeCat, cleanCaption);
    }

    public void UpdateCustomVoiceCaption(string fileName, string? caption)
    {
        string safeName = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(safeName)) return;

        string keyNoExt = Path.GetFileNameWithoutExtension(safeName);
        string clean = (caption ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            _customCaptions.Remove(safeName);
            _customCaptions.Remove(keyNoExt);
        }
        else
        {
            _customCaptions.Remove(keyNoExt);
            _customCaptions[safeName] = clean;
        }
        SaveCustomCaptions();
        ReloadCustomSounds(force: true);
    }

    public void DeleteCustomVoice(string fileName)
    {
        string safeName = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(safeName)) return;

        string fullPath = Path.Combine(_userSoundsDir, safeName);
        if (File.Exists(fullPath))
        {
            try { _voicePlayer.Stop(); _voicePlayer.Close(); } catch { }
            File.Delete(fullPath);
        }

        string keyNoExt = Path.GetFileNameWithoutExtension(safeName);
        if (_customCaptions.Remove(safeName) | _customCaptions.Remove(keyNoExt))
            SaveCustomCaptions();

        ReloadCustomSounds(force: true);
    }

    public void PreviewFile(string fullPath)
    {
        if (!File.Exists(fullPath)) return;
        _voiceDelayTimer.Stop();
        _pendingVoicePath = null;
        double previewVol = Math.Max(0.45, Math.Clamp(Volume, 0.0, 1.0));
        PlayOn(_voicePlayer, fullPath, previewVol);
    }

    public void StopVoiceNow()
    {
        _voiceDelayTimer.Stop();
        _pendingVoicePath = null;
        try { _voicePlayer.Stop(); } catch { }
    }

    public void PlayChimeOnly(string chimeKey, bool forceOverride = false)
    {
        if (!Enabled) return;
        long now = Environment.TickCount64;
        if (!forceOverride && now - _lastChimeTickMs < 150) return;
        if (_chimes.TryGetValue(chimeKey, out string? path))
        {
            _lastChimeTickMs = now;
            if (forceOverride)
            {
                try { _chimePlayer.Stop(); } catch { }
            }
            PlayOn(_chimePlayer, path, Math.Clamp(Volume * 0.60, 0.0, 1.0));
        }
    }

    public string? PlayInteraction(string chimeKey, string? voiceCategory = null, bool forceOverride = false)
    {
        return PlayInteraction(chimeKey, voiceCategory, forceOverride, out _);
    }

    public string? PlayInteraction(string chimeKey, string? voiceCategory, bool forceOverride, out bool usedCustomVoice)
    {
        usedCustomVoice = false;
        ReloadCustomSounds();

        long now = Environment.TickCount64;
        if (forceOverride)
        {
            _voiceDelayTimer.Stop();
            _pendingVoicePath = null;
            try { _voicePlayer.Stop(); } catch { }
            try { _chimePlayer.Stop(); } catch { }
        }

        if (Enabled && (forceOverride || now - _lastChimeTickMs >= 150) && _chimes.TryGetValue(chimeKey, out string? chimePath))
        {
            _lastChimeTickMs = now;
            PlayOn(_chimePlayer, chimePath, Math.Clamp(Volume * 0.50, 0.0, 1.0));
        }

        if (string.IsNullOrEmpty(voiceCategory)) return null;

        string? voicePath = null;
        if (VoiceMode != VoiceSourceMode.OfficialOnly
            && _customVoices.TryGetValue(voiceCategory, out var customPool)
            && customPool.Count > 0)
        {
            voicePath = PickVoiceFromPool(customPool, $"custom:{voiceCategory}");
            usedCustomVoice = true;
        }
        else if (VoiceMode != VoiceSourceMode.CustomOnly
                 && _officialVoices.TryGetValue(voiceCategory, out var officialPool)
                 && officialPool.Count > 0)
        {
            voicePath = PickVoiceFromPool(officialPool, $"official:{voiceCategory}");
        }

        if (voicePath == null) return null;

        if (Enabled && (forceOverride || now - _lastVoiceTickMs >= 300))
        {
            _lastVoiceTickMs = now;
            _voiceDelayTimer.Stop();
            _pendingVoicePath = voicePath;
            _voiceDelayTimer.Start();
        }

        if (usedCustomVoice)
        {
            string fileName = Path.GetFileName(voicePath);
            string keyNoExt = Path.GetFileNameWithoutExtension(voicePath);
            if (_customCaptions.TryGetValue(fileName, out string? c1)) return c1;
            if (_customCaptions.TryGetValue(keyNoExt, out string? c2)) return c2;
            return null;
        }

        string key = Path.GetFileNameWithoutExtension(voicePath);
        return _officialCaptions.TryGetValue(key, out string? caption) ? caption : null;
    }

    private string PickVoiceFromPool(List<string> pool, string cacheKey)
    {
        if (pool.Count == 1) return pool[0];
        _lastVoice.TryGetValue(cacheKey, out string? prev);
        for (int i = 0; i < 6; i++)
        {
            string pick = pool[_rng.Next(pool.Count)];
            if (pick != prev)
            {
                _lastVoice[cacheKey] = pick;
                return pick;
            }
        }
        return pool[_rng.Next(pool.Count)];
    }

    private static void PlayOn(MediaPlayer player, string filePath, double volume)
    {
        try
        {
            if (!File.Exists(filePath)) return;
            player.Stop();
            player.Volume = Math.Clamp(volume, 0.0, 1.0);
            player.Open(new Uri(filePath, UriKind.Absolute));
            player.Position = TimeSpan.Zero;
            player.Play();
        }
        catch
        {
            // Ignore audio errors gracefully
        }
    }

    public void Dispose()
    {
        _voiceDelayTimer.Stop();
        try { _chimePlayer.Close(); } catch { }
        try { _voicePlayer.Close(); } catch { }
    }
}
