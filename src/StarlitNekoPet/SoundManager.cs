using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Threading;

namespace StarlitNekoPet;

public sealed class SoundManager : IDisposable
{
    private readonly string _soundsDir;
    private readonly Random _rng = new();
    private readonly Dictionary<string, List<string>> _voices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _chimes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _captions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _lastVoice = new(StringComparer.OrdinalIgnoreCase);

    private readonly MediaPlayer _chimePlayer = new();
    private readonly MediaPlayer _voicePlayer = new();
    private readonly DispatcherTimer _voiceDelayTimer;
    private string? _pendingVoicePath;
    private long _lastChimeTickMs;
    private long _lastVoiceTickMs;

    public bool Enabled { get; set; } = true;
    public double Volume { get; set; } = 0.75;

    public SoundManager(string baseDir)
    {
        _soundsDir = Path.Combine(baseDir, "Assets", "Sounds");
        _voiceDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(95) };
        _voiceDelayTimer.Tick += (_, _) =>
        {
            _voiceDelayTimer.Stop();
            if (!Enabled || string.IsNullOrEmpty(_pendingVoicePath)) return;
            PlayOn(_voicePlayer, _pendingVoicePath, Volume);
        };
        LoadSoundIndex();
    }

    private void LoadSoundIndex()
    {
        _voices.Clear();
        _chimes.Clear();
        _captions.Clear();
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
                string rest = name["voice_".Length..];
                int sep = rest.IndexOf('_');
                string category = sep > 0 ? rest[..sep] : rest;
                if (!_voices.TryGetValue(category, out var list))
                {
                    list = [];
                    _voices[category] = list;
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
                        _captions[kv.Key] = kv.Value;
                }
            }
        }
        catch
        {
            // Ignore malformed caption file
        }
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

    /// <summary>
    /// Plays the chime and a random voice line in the given category.
    /// Returns the exact caption matching the selected voice line so the speech bubble stays synced!
    /// Set forceOverride=true to immediately cut off any currently playing chime/voice (e.g. dizzy warning).
    /// </summary>
    public string? PlayInteraction(string chimeKey, string? voiceCategory = null, bool forceOverride = false)
    {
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

        string? voicePath = PickVoice(voiceCategory);
        if (voicePath == null) return null;

        if (Enabled && (forceOverride || now - _lastVoiceTickMs >= 300))
        {
            _lastVoiceTickMs = now;
            _voiceDelayTimer.Stop();
            _pendingVoicePath = voicePath;
            _voiceDelayTimer.Start();
        }

        string key = Path.GetFileNameWithoutExtension(voicePath);
        return _captions.TryGetValue(key, out string? caption) ? caption : null;
    }

    private string? PickVoice(string category)
    {
        if (!_voices.TryGetValue(category, out var pool) || pool.Count == 0)
            return null;
        if (pool.Count == 1)
            return pool[0];

        _lastVoice.TryGetValue(category, out string? prev);
        for (int i = 0; i < 6; i++)
        {
            string pick = pool[_rng.Next(pool.Count)];
            if (pick != prev)
            {
                _lastVoice[category] = pick;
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
