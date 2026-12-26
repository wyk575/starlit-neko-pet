using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace StarlitNekoPet;

public enum PetState
{
    Idle,
    Happy,
    Shy,
    Sleep,
    Drag,
    Wink,
    Eat,
    Stretch,
    Curious,
    Wave,
    Run,
    Trip,
    Dance,
    Pout
}

public enum DockEdge
{
    None,
    Left,
    Right
}

public sealed class PetSettings
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public int SizePreset { get; set; } = 1; // 0=迷你(160), 1=标准(210), 2=大号(270)
    public int? SizePercent { get; set; } // 30..150, null 表示从旧 SizePreset 迁移
    public bool Topmost { get; set; } = true;
    public bool AutoChatter { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public double SoundVolume { get; set; } = 0.75;
    public bool AutoWalk { get; set; } = true;
    public bool EdgePeekEnabled { get; set; } = true;
    public DockEdge DockEdge { get; set; } = DockEdge.None;
    public bool HourlyChimeEnabled { get; set; } = true;
    public bool BreakReminderEnabled { get; set; } = true;
    public int BreakReminderMinutes { get; set; } = 45;
    public int AffectionPoints { get; set; } = 0;          // 开源标准默认 0
    public double AffectionMultiplier { get; set; } = 1.0; // 开源标准默认 1.0x
    public int SnacksFedCount { get; set; } = 0;
    public int StarsCaughtCount { get; set; } = 0;
    public string LastAffectionDate { get; set; } = "";
    public int DailyAffectionGained { get; set; } = 0;
    public VoiceSourceMode VoiceMode { get; set; } = VoiceSourceMode.CustomFirst;
}

public readonly record struct AffectionStatus(
    int Level,
    string Title,
    int Points,
    int CurrentTierMin,
    int? NextTierMin,
    double Progress,
    double Multiplier,
    int SnacksFed,
    int StarsCaught,
    int DailyGained,
    int DailyCap,
    bool IsMaxLevel);

internal sealed class FloatingParticle
{
    public required TextBlock Visual { get; init; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public double Age { get; set; }
    public double MaxAge { get; set; }
    public double BaseScale { get; set; }
}

public partial class MainWindow : Window
{
    public const int BaseSpriteSize = 210;
    public const int MinSizePercent = 30;
    public const int MaxSizePercent = 150;
    public const int BaseDailyAffectionCap = 60;
    public const int MaxTotalAffectionPoints = 800;
    private static readonly int[] LegacyPresetPercents = [76, 100, 129]; // 对应旧 160/210/270
    private static readonly (int Level, string Title, int MinPoints)[] AffectionTiers =
    [
        (1, "初见星光", 0),
        (2, "熟络小跟班", 30),
        (3, "黏人小猫咪", 90),
        (4, "星夜心上人", 200),
        (5, "专属小恋人", 400),
        (6, "永恒星河羁绊", 800)
    ];

    private int _currentSizePercent = 100;
    private SettingsWindow? _settingsWindow;
    private QuotesEditorWindow? _quotesWindow;
    private readonly Dictionary<string, DateTime> _affectionCooldowns = new(StringComparer.OrdinalIgnoreCase);
    private bool _notifiedDailyCapToday;
    private string? _lastReportedQuoteError;
    private bool _missingAssets;
    private bool _isCheckingUpdate;

    // Rapid-click anti-glitch & dizzy protection
    private DateTime _lastActionTriggerUtc = DateTime.MinValue;
    private readonly Queue<DateTime> _rapidClickWindow = new();
    private DateTime _dizzyUntilUtc = DateTime.MinValue;

    // Star chase toy physics
    private StarToyWindow? _starToyWindow;
    private bool _starActive;
    private double _starX;
    private double _starY;
    private double _starVx;
    private double _starVy;
    private double _starAngle;
    private double _starElapsed;
    private double _starGroundY;
    private bool _starTripPlanned;
    private bool _starTrippedAlready;
    private double _starTripRemainSec;
    private double _starTripSlideVx;
    private double _runDustAccum;
    private int _runPosePhase;

    // Hourly chime & break/night care reminder
    private readonly DispatcherTimer _careTimer;
    private int _lastHourlyAnnouncedHour = DateTime.Now.Hour;
    private DateTime _nextBreakUtc;

    public PetSettings CurrentSettings => _settings;
    public int CurrentSizePercent => _currentSizePercent;
    public QuoteManager QuoteManager => _quotes;
    public SoundManager SoundManager => _sound;

    private readonly string _baseDir;
    private readonly string _userDataDir;
    private readonly string _settingsPath;
    private readonly QuoteManager _quotes;
    private readonly SoundManager _sound;
    private readonly Dictionary<PetState, BitmapImage> _sprites = new();
    private BitmapImage? _idleBlinkSprite;
    private BitmapImage? _edgePeekSprite;
    private readonly List<FloatingParticle> _particles = [];
    private readonly Random _rng = new();

    private PetSettings _settings = new();
    private PetState _state = PetState.Idle;
    private PetState _stateBeforeDrag = PetState.Idle;

    // Edge peek docking
    private DockEdge _dockEdge = DockEdge.None;
    private bool _isPeekExpanded;
    private double _dockTopY;
    private double _lastPeekVoiceSec = -99;
    private bool _isMenuOpen;
    private readonly DispatcherTimer _peekRetractTimer;

    // Timers
    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _bubbleHideTimer;
    private readonly DispatcherTimer _stateRevertTimer;
    private readonly DispatcherTimer _idleAmbientTimer;
    private readonly DispatcherTimer _autoBehaviorTimer;

    private double _elapsedSec;
    private double _sleepZzzAccum;
    private double _lastInteractionSec;

    // Natural auto-blink
    private double _nextBlinkSec = 3.2;
    private double _blinkRemainSec;
    private bool _isBlinking;
    private bool _doubleBlinkPending;

    // Spring squash & stretch
    private double _squashVelocity;
    private double _squashOffset;

    // Jump physics (real gravity!)
    private double _jumpY;
    private double _jumpVy;
    private int _jumpsLeft;

    // 2.5D playful spin
    private double _spinRemainSec;
    private const double SpinDurationSec = 0.54;

    // Facing direction & autonomous taskbar stroll
    private double _facingDir = 1.0; // +1 normal, -1 mirrored
    private double _currentFacingScale = 1.0;
    private double? _walkTargetX;
    private double _walkStepAccum;

    // Headpat combo & non-repeating action rotation
    private int _comboCount;
    private DateTime _lastPatUtc = DateTime.MinValue;
    private int _lastClickAction = -1;

    // Drag tracking & pendulum physics
    private bool _isPointerDown;
    private bool _isDragging;
    private Point _pointerDownScreen;
    private Point _windowStartPos;
    private double _prevDragX;
    private double _dragAngle;
    private double _dragAngleVel;

    // Bubble fade interpolation
    private double _bubbleTargetOpacity;
    private double _bubbleCurrentOpacity;

    // Tray & menus
    private Forms.NotifyIcon? _notifyIcon;
    private ContextMenu? _wpfMenu;
    private MenuItem? _wpfTopmostItem;
    private MenuItem? _wpfAutoChatItem;
    private MenuItem? _wpfAutoWalkItem;
    private MenuItem? _wpfEdgePeekItem;
    private MenuItem? _wpfSoundItem;
    private MenuItem? _wpfToggleVisItem;
    private Forms.ToolStripMenuItem? _trayTopmostItem;
    private Forms.ToolStripMenuItem? _trayAutoChatItem;
    private Forms.ToolStripMenuItem? _trayAutoWalkItem;
    private Forms.ToolStripMenuItem? _trayEdgePeekItem;
    private Forms.ToolStripMenuItem? _traySoundItem;
    private Forms.ToolStripMenuItem? _trayToggleVisItem;

    public MainWindow()
    {
        InitializeComponent();

        _baseDir = AppContext.BaseDirectory;
        _userDataDir = ResolveUserDataDir(_baseDir);
        _settingsPath = Path.Combine(_userDataDir, "settings.json");
        MigrateLegacySettingsIfNeeded();
        _quotes = new QuoteManager(Path.Combine(_baseDir, "quotes.json"), _userDataDir);
        _sound = new SoundManager(_baseDir, _userDataDir);

        LoadSprites();
        if (!_sprites.ContainsKey(PetState.Idle))
        {
            _missingAssets = true;
            _peekRetractTimer = new DispatcherTimer();
            _animTimer = new DispatcherTimer();
            _bubbleHideTimer = new DispatcherTimer();
            _stateRevertTimer = new DispatcherTimer();
            _idleAmbientTimer = new DispatcherTimer();
            _autoBehaviorTimer = new DispatcherTimer();
            _careTimer = new DispatcherTimer();
            MessageBox.Show(
                "未找到猫猫立绘素材（Assets\\idle.png）！\n请先把压缩包完整解压后再启动，不要只单独复制 exe 哦～",
                "星夜猫耳桌宠",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            Application.Current.Shutdown();
            return;
        }

        string appIco = Path.Combine(_baseDir, "Assets", "app.ico");
        if (File.Exists(appIco))
        {
            try { Icon = BitmapFrame.Create(new Uri(appIco, UriKind.Absolute)); } catch { }
        }

        LoadSettings();
        EnsureDailyAffectionDate();
        _sound.Enabled = _settings.SoundEnabled;
        _sound.Volume = Math.Clamp(_settings.SoundVolume, 0.0, 1.0);
        _sound.VoiceMode = _settings.VoiceMode;
        ApplySizePercent(ResolveInitialSizePercent(), save: false);
        Topmost = _settings.Topmost;
        RestoreOrSnapPosition();

        BuildWpfContextMenu();
        BuildTrayIcon();

        _animTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _animTimer.Tick += AnimTimer_Tick;
        _animTimer.Start();

        _bubbleHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        _bubbleHideTimer.Tick += (_, _) =>
        {
            _bubbleHideTimer.Stop();
            _bubbleTargetOpacity = 0;
        };

        _stateRevertTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
        _stateRevertTimer.Tick += (_, _) =>
        {
            _stateRevertTimer.Stop();
            if (_state is not PetState.Sleep and not PetState.Drag)
            {
                if (IsPeekingCollapsed())
                    SetState(PetState.Curious);
                else
                    SetState(PetState.Idle);
            }
        };

        _peekRetractTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.0) };
        _peekRetractTimer.Tick += (_, _) =>
        {
            _peekRetractTimer.Stop();
            if (_dockEdge != DockEdge.None && _isPeekExpanded && !_isDragging && !_isMenuOpen && _settingsWindow == null && _quotesWindow == null && !PetImage.IsMouseOver)
            {
                _isPeekExpanded = false;
                if (_state != PetState.Sleep)
                    SetState(PetState.Curious);
            }
        };

        _idleAmbientTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(NextAmbientIntervalSec()) };
        _idleAmbientTimer.Tick += IdleAmbientTimer_Tick;
        _idleAmbientTimer.Start();

        _autoBehaviorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(NextAutoBehaviorSec()) };
        _autoBehaviorTimer.Tick += AutoBehaviorTimer_Tick;
        _autoBehaviorTimer.Start();

        _nextBreakUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_settings.BreakReminderMinutes, 15, 180));
        _careTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _careTimer.Tick += CareTimer_Tick;
        _careTimer.Start();

        if (IsPeekingCollapsed())
            SetState(PetState.Curious);
        else
            SetState(PetState.Idle);

        Loaded += (_, _) =>
        {
            TriggerSquash(0.16);
            TriggerJump(1, 210);
            SpawnBurstParticles(8);
            string? cap = _sound.PlayInteraction("wake", "wave");
            ShowBubble(cap ?? "嗨嗨！星夜猫猫 2.0 升级上线啦，拖到屏幕边还会探头偷看你哦～", 5.0);
        };
    }

    private double NextAmbientIntervalSec() => _rng.Next(150, 240);
    private double NextAutoBehaviorSec() => _rng.Next(16, 30);

    private bool IsPeekingCollapsed() => _dockEdge != DockEdge.None && !_isPeekExpanded && !_isDragging;

    private void LoadSprites()
    {
        string assetsDir = Path.Combine(_baseDir, "Assets");
        TryLoadSprite(PetState.Idle, Path.Combine(assetsDir, "idle.png"));
        TryLoadSprite(PetState.Happy, Path.Combine(assetsDir, "happy.png"));
        TryLoadSprite(PetState.Shy, Path.Combine(assetsDir, "shy.png"));
        TryLoadSprite(PetState.Sleep, Path.Combine(assetsDir, "sleep.png"));
        TryLoadSprite(PetState.Drag, Path.Combine(assetsDir, "drag.png"));
        TryLoadSprite(PetState.Wink, Path.Combine(assetsDir, "wink.png"));
        TryLoadSprite(PetState.Eat, Path.Combine(assetsDir, "eat.png"));
        TryLoadSprite(PetState.Stretch, Path.Combine(assetsDir, "stretch.png"));
        TryLoadSprite(PetState.Curious, Path.Combine(assetsDir, "curious.png"));
        TryLoadSprite(PetState.Wave, Path.Combine(assetsDir, "wave.png"));
        TryLoadSprite(PetState.Run, Path.Combine(assetsDir, "run.png"));
        TryLoadSprite(PetState.Trip, Path.Combine(assetsDir, "trip.png"));
        TryLoadSprite(PetState.Dance, Path.Combine(assetsDir, "dance.png"));
        TryLoadSprite(PetState.Pout, Path.Combine(assetsDir, "pout.png"));
        _idleBlinkSprite = LoadBitmap(Path.Combine(assetsDir, "idle_blink.png"));
        _edgePeekSprite = LoadBitmap(Path.Combine(assetsDir, "peek.png"));
    }

    private static BitmapImage? LoadBitmap(string path)
    {
        if (!File.Exists(path)) return null;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    private void TryLoadSprite(PetState state, string path)
    {
        var bmp = LoadBitmap(path);
        if (bmp != null) _sprites[state] = bmp;
    }

    private void SetState(PetState state)
    {
        _state = state;
        _isBlinking = false;
        if (_sprites.TryGetValue(state, out var bmp))
            PetImage.Source = bmp;
        else if (_sprites.TryGetValue(PetState.Idle, out var fallback))
            PetImage.Source = fallback;
    }

    private static string ResolveUserDataDir(string baseDir)
    {
        // Optional portable mode: place an empty 'portable.mode' file beside the exe
        if (File.Exists(Path.Combine(baseDir, "portable.mode")))
            return baseDir;

        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StarlitNekoPet");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private void MigrateLegacySettingsIfNeeded()
    {
        try
        {
            if (string.Equals(_userDataDir, _baseDir, StringComparison.OrdinalIgnoreCase)) return;
            string legacyPath = Path.Combine(_baseDir, "settings.json");
            if (!File.Exists(_settingsPath) && File.Exists(legacyPath))
            {
                File.Copy(legacyPath, _settingsPath, overwrite: false);
            }
        }
        catch
        {
            // Ignore migration IO errors
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            string json = File.ReadAllText(_settingsPath);
            var loaded = JsonSerializer.Deserialize<PetSettings>(json);
            if (loaded != null) _settings = loaded;
        }
        catch
        {
            _settings = new PetSettings();
        }
    }

    private void SaveSettings()
    {
        try
        {
            _settings.DockEdge = _dockEdge;
            if (_dockEdge == DockEdge.None)
            {
                _settings.Left = Left;
                _settings.Top = Top;
            }
            else
            {
                _settings.Left = GetEdgeFullX(_dockEdge);
                _settings.Top = _dockTopY;
            }
            string json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
            // Ignore IO errors silently
        }
    }

    private double GetEdgeFullX(DockEdge edge)
    {
        var work = SystemParameters.WorkArea;
        double padX = (Width - SpriteHost.Width) / 2.0;
        return edge switch
        {
            DockEdge.Left => work.Left - padX + 10,
            DockEdge.Right => work.Right - padX - SpriteHost.Width - 10,
            _ => Left
        };
    }

    private double GetEdgePeekX(DockEdge edge)
    {
        var work = SystemParameters.WorkArea;
        double padX = (Width - SpriteHost.Width) / 2.0;
        double tuck = SpriteHost.Width * 0.06; // Tuck fingertips slightly behind the monitor bezel!
        return edge switch
        {
            DockEdge.Left => work.Left - padX - tuck,
            DockEdge.Right => work.Right - padX - SpriteHost.Width + tuck,
            _ => Left
        };
    }

    private void DockToEdge(DockEdge edge, bool startCollapsed = true, bool announce = true)
    {
        _walkTargetX = null;
        _spinRemainSec = 0;
        _facingDir = 1.0;

        var work = SystemParameters.WorkArea;
        _dockEdge = edge;
        if (edge == DockEdge.None)
        {
            _isPeekExpanded = false;
            _peekRetractTimer.Stop();
            SaveSettings();
            return;
        }

        _dockTopY = Math.Clamp(Top, work.Top - 10, work.Bottom - Height + 4);
        Top = _dockTopY;
        _isPeekExpanded = !startCollapsed;
        _peekRetractTimer.Stop();

        if (startCollapsed)
        {
            SetState(PetState.Curious);
            if (announce)
            {
                _sound.PlayChimeOnly("peek");
                ShowBubble("猫猫藏好啦，只露个小脑袋偷看你～点我就出来哦！", 3.6);
            }
        }
        SaveSettings();
    }

    private void RestoreOrSnapPosition()
    {
        var work = SystemParameters.WorkArea;
        if (_settings.EdgePeekEnabled && _settings.DockEdge != DockEdge.None)
        {
            _dockEdge = _settings.DockEdge;
            _dockTopY = _settings.Top.HasValue
                ? Math.Clamp(_settings.Top.Value, work.Top - 10, work.Bottom - Height + 4)
                : work.Bottom - Height + 4;
            Top = _dockTopY;
            _isPeekExpanded = false;
            Left = GetEdgePeekX(_dockEdge);
            return;
        }

        if (_settings.Left.HasValue && _settings.Top.HasValue)
        {
            Left = Math.Clamp(_settings.Left.Value, work.Left - 60, work.Right - Width + 60);
            Top = Math.Clamp(_settings.Top.Value, work.Top - 20, work.Bottom - Height + 8);
        }
        else
        {
            SnapToBottomRight();
        }
    }

    private void SnapToBottomRight()
    {
        _dockEdge = DockEdge.None;
        _isPeekExpanded = false;
        _peekRetractTimer.Stop();
        _walkTargetX = null;
        _facingDir = 1.0;

        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 18;
        Top = work.Bottom - Height + 4;
        SetState(PetState.Idle);
        TriggerJump(1, 180);
        SaveSettings();
    }

    private int ResolveInitialSizePercent()
    {
        if (_settings.SizePercent.HasValue)
            return Math.Clamp(_settings.SizePercent.Value, MinSizePercent, MaxSizePercent);
        return LegacyPresetPercents[Math.Clamp(_settings.SizePreset, 0, LegacyPresetPercents.Length - 1)];
    }

    public void ApplySizePercent(int percent, bool save = true)
    {
        percent = Math.Clamp(percent, MinSizePercent, MaxSizePercent);
        _currentSizePercent = percent;
        _settings.SizePercent = percent;
        _settings.SizePreset = percent < 80 ? 0 : percent <= 115 ? 1 : 2;
        int spriteSize = (int)Math.Round(BaseSpriteSize * percent / 100.0);

        double oldBottom = Top + Height;
        double oldCenter = Left + Width / 2.0;

        SpriteHost.Width = spriteSize;
        SpriteHost.Height = spriteSize;
        Width = Math.Max(340, spriteSize + 130);
        Height = spriteSize + 160;

        if (IsLoaded)
        {
            var work = SystemParameters.WorkArea;
            if (_dockEdge != DockEdge.None)
            {
                _dockTopY = Math.Clamp(oldBottom - Height, work.Top - 10, work.Bottom - Height + 4);
                Top = _dockTopY;
                Left = _isPeekExpanded ? GetEdgeFullX(_dockEdge) : GetEdgePeekX(_dockEdge);
            }
            else
            {
                double padX = (Width - SpriteHost.Width) / 2.0;
                Left = Math.Clamp(oldCenter - Width / 2.0, work.Left - padX, work.Right - padX - SpriteHost.Width);
                Top = Math.Clamp(oldBottom - Height, work.Top - 20, work.Bottom - Height + 8);
            }
        }

        if (save)
        {
            SaveSettings();
            _settingsWindow?.RefreshFromOwner();
        }
    }

    private void ApplySizePreset(int presetIndex, bool save = true)
    {
        int[] presetPercents = [60, 100, 130];
        ApplySizePercent(presetPercents[Math.Clamp(presetIndex, 0, presetPercents.Length - 1)], save);
    }

    private void TriggerSquash(double amount)
    {
        _squashOffset = amount;
        _squashVelocity = 0;
    }

    private void TriggerJump(int count = 1, double velocity = 250)
    {
        _jumpsLeft = Math.Max(0, count - 1);
        _jumpVy = velocity;
        if (_jumpY <= 0.5) _jumpY = 0.6;
        TriggerSquash(-0.08);
    }

    private void TriggerSpin()
    {
        _spinRemainSec = SpinDurationSec;
        TriggerJump(1, 210);
    }

    private void ShowBubble(string text, double durationSec = 4.2)
    {
        BubbleText.Text = text;
        _bubbleTargetOpacity = 1.0;
        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Interval = TimeSpan.FromSeconds(durationSec);
        _bubbleHideTimer.Start();
    }

    private void PlayLineWithCustomPriority(string chimeKey, string? voiceCategory, string quoteCategory, double bubbleSec = 4.2, bool forceOverride = false)
    {
        // 1. Custom imported voice takes priority when enabled & available for this action!
        if (_sound.VoiceMode != VoiceSourceMode.OfficialOnly
            && !string.IsNullOrEmpty(voiceCategory)
            && _sound.HasCustomVoices(voiceCategory))
        {
            string? voiceCap = _sound.PlayInteraction(chimeKey, voiceCategory, forceOverride, out bool usedCustom);
            if (usedCustom)
            {
                string bubble = !string.IsNullOrWhiteSpace(voiceCap)
                    ? voiceCap
                    : (_quotes.TryPickCustom(quoteCategory) ?? _quotes.Pick(quoteCategory));
                ShowBubble(bubble, bubbleSec);
                return;
            }
        }

        // 2. Otherwise check customized text lines from quotes.local.json
        string? custom = _quotes.TryPickCustom(quoteCategory);
        if (custom != null)
        {
            if (forceOverride) _sound.StopVoiceNow();
            _sound.PlayChimeOnly(chimeKey, forceOverride);
            ShowBubble(custom, bubbleSec);
            return;
        }

        // 3. Warn once if quotes.local.json has a syntax error
        if (!string.IsNullOrEmpty(_quotes.LastUserJsonError)
            && !string.Equals(_lastReportedQuoteError, _quotes.LastUserJsonError, StringComparison.Ordinal))
        {
            _lastReportedQuoteError = _quotes.LastUserJsonError;
            if (forceOverride) _sound.StopVoiceNow();
            _sound.PlayChimeOnly("peek", forceOverride);
            ShowBubble("私人台词文件格式好像写错了一点点，打开「台词与私人语音工坊」直接编辑就绝不会出错啦！", 6.0);
            return;
        }
        if (string.IsNullOrEmpty(_quotes.LastUserJsonError))
            _lastReportedQuoteError = null;

        // 4. Official synced voice + bubble (or chime only in CustomOnly mode)
        string? cap = _sound.PlayInteraction(chimeKey, voiceCategory, forceOverride);
        ShowBubble(cap ?? _quotes.Pick(quoteCategory), bubbleSec);
    }

    public void SummonToDesktop()
    {
        if (_missingAssets) return;
        CancelStarChase();
        _walkTargetX = null;
        _facingDir = 1.0;
        _stateRevertTimer.Stop();
        if (!IsVisible) Show();
        SnapToBottomRight();
        Topmost = _settings.Topmost;
        Activate();
        TriggerSquash(0.16);
        TriggerJump(1, 210);
        SpawnBurstParticles(8);
        _sound.PlayChimeOnly("wake");
        ShowBubble("我在这里呀～被你再点一次召唤出来啦✨", 4.4);
        SyncMenuChecks();
    }

    private void PerformHeadPat()
    {
        var now = DateTime.UtcNow;
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        _facingDir = 1.0;
        _stateRevertTimer.Stop();

        // Track rapid clicks in a 2.5s rolling window to keep catgirl from getting glitched!
        _rapidClickWindow.Enqueue(now);
        while (_rapidClickWindow.Count > 0 && (now - _rapidClickWindow.Peek()).TotalSeconds > 2.5)
            _rapidClickWindow.Dequeue();

        if (now < _dizzyUntilUtc)
        {
            TriggerSquash(0.05);
            return;
        }

        if (_rapidClickWindow.Count >= 9)
        {
            _rapidClickWindow.Clear();
            _comboCount = 0;
            _spinRemainSec = 0;
            _dizzyUntilUtc = now.AddSeconds(2.6);
            SetState(_rng.NextDouble() < 0.5 ? PetState.Pout : PetState.Trip);
            TriggerSquash(0.16);
            SpawnTripStars();
            PlayLineWithCustomPriority("trip", "dizzy", "dizzy", 3.4, forceOverride: true);
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(2.8);
            _stateRevertTimer.Start();
            return;
        }

        if (IsPeekingCollapsed())
        {
            _isPeekExpanded = true;
            _peekRetractTimer.Stop();
            _lastActionTriggerUtc = now;
            SetState(PetState.Wave);
            TriggerJump(1, 180);
            SpawnBurstParticles(7);
            PlayLineWithCustomPriority("peek", "peek", "peek", 4.0);
            _lastPeekVoiceSec = _elapsedSec;
            AddAffection(2, "pat", 3.0);
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.2);
            _stateRevertTimer.Start();
            return;
        }

        if (_dockEdge != DockEdge.None)
        {
            _isPeekExpanded = true;
            _peekRetractTimer.Stop();
        }

        // Gentle wake if sleeping (single click never puts cat to sleep!)
        if (_state == PetState.Sleep)
        {
            _lastActionTriggerUtc = now;
            SetState(PetState.Happy);
            TriggerSquash(0.16);
            TriggerJump(1, 180);
            SpawnBurstParticles(6);
            PlayLineWithCustomPriority("wake", "wake", "wake", 4.2);
            AddAffection(2, "pat", 3.0);
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.4);
            _stateRevertTimer.Start();
            return;
        }

        // Track rapid headpat combo!
        double sinceLastPatMs = (now - _lastPatUtc).TotalMilliseconds;
        if (sinceLastPatMs <= 2200)
            _comboCount++;
        else
            _comboCount = 1;
        _lastPatUtc = now;

        // Avoid interrupting spins, stumbles, or spamming animations/voices (< 480ms throttle)
        bool busy = _spinRemainSec > 0.08 || _starTripRemainSec > 0;
        bool throttled = (now - _lastActionTriggerUtc).TotalMilliseconds < 480;
        if (busy || (throttled && _comboCount < 5))
        {
            TriggerSquash(0.07);
            SpawnBurstParticles(2);
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.4);
            _stateRevertTimer.Start();
            return;
        }

        _lastActionTriggerUtc = now;

        if (_comboCount >= 5)
        {
            _comboCount = 0;
            SetState(PetState.Wink);
            TriggerSpin();
            SpawnBurstParticles(16);
            PlayLineWithCustomPriority("combo", "combo", "combo", 5.0);
            AddAffection(8, "combo", 8.0);
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(4.2);
            _stateRevertTimer.Start();
            return;
        }

        // Choose non-repeating lively action among 7 fun poses (NEVER Sleep!)
        int action;
        do { action = _rng.Next(7); } while (action == _lastClickAction);
        _lastClickAction = action;

        switch (action)
        {
            case 0: // Happy double bounce
                SetState(PetState.Happy);
                TriggerJump(2, 235);
                SpawnBurstParticles(8);
                PlayLineWithCustomPriority("pet", "pet", "pet", 4.2);
                break;
            case 1: // Shy wiggle
                SetState(PetState.Shy);
                TriggerSquash(0.16);
                SpawnBurstParticles(9);
                PlayLineWithCustomPriority("shy", "shy", "shy", 4.4);
                break;
            case 2: // Wink & 360° spin kiss
                SetState(PetState.Wink);
                TriggerSpin();
                SpawnBurstParticles(11);
                PlayLineWithCustomPriority("wink", "wink", "wink", 4.4);
                break;
            case 3: // Wave & cheerful hop
                SetState(PetState.Wave);
                TriggerJump(1, 220);
                SpawnBurstParticles(7);
                PlayLineWithCustomPriority("pet", "wave", "wave", 4.2);
                break;
            case 4: // Curious tilt
                SetState(PetState.Curious);
                TriggerSquash(0.12);
                SpawnBurstParticles(6);
                PlayLineWithCustomPriority("peek", "curious", "curious", 4.2);
                break;
            case 5: // Joyful twirling dance
                SetState(PetState.Dance);
                TriggerSpin();
                SpawnBurstParticles(12);
                PlayLineWithCustomPriority("wink", "dance", "dance", 4.5);
                break;
            default: // Cute tsundere pout
                SetState(PetState.Pout);
                TriggerSquash(0.14);
                SpawnBurstParticles(6);
                PlayLineWithCustomPriority("shy", "pout", "pout", 4.5);
                break;
        }

        AddAffection(2, "pat", 3.0);
        _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.6);
        _stateRevertTimer.Start();
    }

    private void FeedSnack()
    {
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        CancelStarChase();
        _facingDir = 1.0;
        _stateRevertTimer.Stop();
        if (_dockEdge != DockEdge.None) { _isPeekExpanded = true; _peekRetractTimer.Stop(); }

        SetState(PetState.Eat);
        TriggerSquash(0.14);
        SpawnBurstParticles(8, snackMode: true);
        PlayLineWithCustomPriority("eat", "eat", "eat", 4.5);
        AddAffection(6, "snack", 15.0, isSnack: true);
        _stateRevertTimer.Interval = TimeSpan.FromSeconds(4.0);
        _stateRevertTimer.Start();
    }

    private void DoWinkKiss()
    {
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        CancelStarChase();
        _facingDir = 1.0;
        _stateRevertTimer.Stop();
        if (_dockEdge != DockEdge.None) { _isPeekExpanded = true; _peekRetractTimer.Stop(); }

        SetState(PetState.Wink);
        TriggerSpin();
        SpawnBurstParticles(12);
        PlayLineWithCustomPriority("wink", "wink", "wink", 4.5);
        AddAffection(3, "wink", 10.0);
        _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.8);
        _stateRevertTimer.Start();
    }

    private void SaySweetQuote()
    {
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        CancelStarChase();
        _facingDir = 1.0;
        _stateRevertTimer.Stop();
        if (_dockEdge != DockEdge.None) { _isPeekExpanded = true; _peekRetractTimer.Stop(); }

        var aff = GetAffectionStatus();
        SetState(_rng.NextDouble() < 0.4 ? PetState.Shy : PetState.Happy);
        TriggerJump(1, 180);
        SpawnBurstParticles(9);
        if (aff.Level >= 4 && _rng.NextDouble() < 0.55)
        {
            PlayLineWithCustomPriority("sweet", null, "sweetHigh", 5.0);
        }
        else
        {
            PlayLineWithCustomPriority("sweet", "sweet", "sweet", 4.8);
        }
        AddAffection(3, "sweet", 10.0);
        _stateRevertTimer.Interval = TimeSpan.FromSeconds(4.0);
        _stateRevertTimer.Start();
    }

    private void EnsureDailyAffectionDate()
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (!string.Equals(_settings.LastAffectionDate, today, StringComparison.Ordinal))
        {
            _settings.LastAffectionDate = today;
            _settings.DailyAffectionGained = 0;
            _notifiedDailyCapToday = false;
        }
    }

    public AffectionStatus GetAffectionStatus()
    {
        EnsureDailyAffectionDate();
        int pts = Math.Max(0, _settings.AffectionPoints);
        int idx = 0;
        for (int i = 0; i < AffectionTiers.Length; i++)
        {
            if (pts >= AffectionTiers[i].MinPoints)
                idx = i;
        }
        var cur = AffectionTiers[idx];
        int? nextMin = idx + 1 < AffectionTiers.Length ? AffectionTiers[idx + 1].MinPoints : null;
        double progress = nextMin.HasValue
            ? Math.Clamp((double)(pts - cur.MinPoints) / Math.Max(1, nextMin.Value - cur.MinPoints), 0.0, 1.0)
            : 1.0;
        double mult = Math.Clamp(_settings.AffectionMultiplier, 0.5, 5.0);
        int dailyCap = Math.Max(BaseDailyAffectionCap, (int)Math.Round(BaseDailyAffectionCap * mult));
        bool isMax = pts >= MaxTotalAffectionPoints;
        return new AffectionStatus(
            cur.Level,
            cur.Title,
            pts,
            cur.MinPoints,
            nextMin,
            progress,
            mult,
            _settings.SnacksFedCount,
            _settings.StarsCaughtCount,
            Math.Max(0, _settings.DailyAffectionGained),
            dailyCap,
            isMax);
    }

    private void AddAffection(int basePoints, string sourceKey, double cooldownSec, bool isSnack = false, bool isStarCatch = false)
    {
        EnsureDailyAffectionDate();
        if (isSnack) _settings.SnacksFedCount++;
        if (isStarCatch) _settings.StarsCaughtCount++;

        var before = GetAffectionStatus();
        if (before.IsMaxLevel)
        {
            // Never clamp down existing points if already above 800; just stop adding!
            if (isSnack || isStarCatch) SaveSettings();
            _settingsWindow?.RefreshFromOwner();
            return;
        }

        if (before.DailyGained >= before.DailyCap)
        {
            if (!_notifiedDailyCapToday)
            {
                _notifiedDailyCapToday = true;
                ShowBubble("今天的喜欢已经装得满满当当啦～明天再来找猫猫攒新星光哦💖", 5.2);
            }
            if (isSnack || isStarCatch) SaveSettings();
            _settingsWindow?.RefreshFromOwner();
            return;
        }

        var now = DateTime.UtcNow;
        if (_affectionCooldowns.TryGetValue(sourceKey, out var lastUtc)
            && (now - lastUtc).TotalSeconds < cooldownSec)
        {
            if (isSnack || isStarCatch) SaveSettings();
            _settingsWindow?.RefreshFromOwner();
            return;
        }
        _affectionCooldowns[sourceKey] = now;

        int rawGain = Math.Max(1, (int)Math.Round(basePoints * before.Multiplier));
        int remainDaily = before.DailyCap - before.DailyGained;
        int remainTotal = MaxTotalAffectionPoints - before.Points;
        int gain = Math.Min(rawGain, Math.Min(remainDaily, remainTotal));
        if (gain <= 0)
        {
            if (isSnack || isStarCatch) SaveSettings();
            _settingsWindow?.RefreshFromOwner();
            return;
        }

        int oldLevel = before.Level;
        _settings.AffectionPoints = before.Points + gain;
        _settings.DailyAffectionGained = before.DailyGained + gain;
        SaveSettings();
        _settingsWindow?.RefreshFromOwner();

        var after = GetAffectionStatus();
        if (after.Level > oldLevel)
        {
            SetState(PetState.Dance);
            TriggerSpin();
            SpawnBurstParticles(18);
            _sound.PlayChimeOnly("levelup");
            ShowBubble($"✦ 羁绊升级！现在是 Lv.{after.Level}「{after.Title}」啦，猫猫越来越黏你了喵～", 5.6);
        }
        else if (after.DailyGained >= after.DailyCap && !_notifiedDailyCapToday)
        {
            _notifiedDailyCapToday = true;
            ShowBubble($"✦ 今天的喜欢已经装得满满当当啦（+{after.DailyGained}/{after.DailyCap}）～明天再来攒新星光哦💖", 5.2);
        }
    }

    private void CancelStarChase()
    {
        if (!_starActive) return;
        _starActive = false;
        _starTripPlanned = false;
        _starTrippedAlready = false;
        _starTripRemainSec = 0;
        _starTripSlideVx = 0;
        _starToyWindow?.Hide();
    }

    public void ThrowStarToy()
    {
        if (!IsVisible) Show();
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        _stateRevertTimer.Stop();
        _peekRetractTimer.Stop();

        var work = SystemParameters.WorkArea;
        if (_dockEdge != DockEdge.None)
        {
            Left = GetEdgeFullX(_dockEdge);
            _dockEdge = DockEdge.None;
            _isPeekExpanded = false;
        }
        Top = work.Bottom - Height + 4;

        _starToyWindow ??= new StarToyWindow();
        double catCenterX = Left + Width / 2.0;
        double startX = catCenterX - 34;
        double startY = Math.Max(work.Top + 40, Top + Height - SpriteHost.Height - 24);

        double spaceLeft = catCenterX - work.Left;
        double spaceRight = work.Right - catCenterX;
        double dir = spaceRight >= spaceLeft ? 1.0 : -1.0;
        if (Math.Abs(spaceRight - spaceLeft) < 120)
            dir = _rng.NextDouble() < 0.5 ? -1.0 : 1.0;

        double maxDist = Math.Max(220, Math.Min(520, (dir > 0 ? spaceRight : spaceLeft) - 80));
        double targetSpeed = Math.Clamp(maxDist * 0.92, 230, 480) * (0.82 + _rng.NextDouble() * 0.25);

        _starX = Math.Clamp(startX, work.Left + 16, work.Right - 84);
        _starY = startY;
        _starVx = dir * targetSpeed;
        _starVy = -420;
        _starAngle = 0;
        _starElapsed = 0;
        _starGroundY = work.Bottom - 56;
        _starActive = true;
        _starTrippedAlready = false;
        _starTripRemainSec = 0;
        _starTripSlideVx = 0;
        _starTripPlanned = _rng.NextDouble() < 0.18; // 18% cute low-probability stumble!
        _runDustAccum = 0;
        _runPosePhase = 0;

        _starToyWindow.UpdateTransform(_starX, _starY, _starAngle, 1.0);
        if (!_starToyWindow.IsVisible) _starToyWindow.Show();

        _facingDir = dir > 0 ? -1.0 : 1.0;
        SetState(PetState.Run);
        PlayLineWithCustomPriority("peek", "starlaunch", "run", 2.8);
    }

    private void PutToSleep()
    {
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        _facingDir = 1.0;
        _stateRevertTimer.Stop();
        SetState(PetState.Sleep);
        TriggerSquash(-0.06);
        PlayLineWithCustomPriority("sleep", "sleep", "sleep", 3.8);
        SpawnZzzParticle();
    }

    private void DemoAction(PetState target)
    {
        _lastInteractionSec = _elapsedSec;
        _walkTargetX = null;
        _facingDir = 1.0;
        _stateRevertTimer.Stop();
        if (_dockEdge != DockEdge.None) { _isPeekExpanded = true; _peekRetractTimer.Stop(); }

        if (target == PetState.Sleep)
        {
            PutToSleep();
            return;
        }

        SetState(target);
        switch (target)
        {
            case PetState.Happy:
                TriggerJump(2, 235);
                SpawnBurstParticles(8);
                PlayLineWithCustomPriority("pet", "pet", "pet", 4.0);
                break;
            case PetState.Shy:
                TriggerSquash(0.14);
                SpawnBurstParticles(7);
                PlayLineWithCustomPriority("shy", "shy", "shy", 4.0);
                break;
            case PetState.Wink:
                TriggerSpin();
                SpawnBurstParticles(11);
                PlayLineWithCustomPriority("wink", "wink", "wink", 4.0);
                break;
            case PetState.Eat:
                TriggerSquash(0.12);
                SpawnBurstParticles(8, snackMode: true);
                PlayLineWithCustomPriority("eat", "eat", "eat", 4.0);
                break;
            case PetState.Stretch:
                TriggerSquash(-0.10);
                PlayLineWithCustomPriority("sleep", "stretch", "stretch", 4.0);
                break;
            case PetState.Curious:
                TriggerSquash(0.10);
                PlayLineWithCustomPriority("peek", "curious", "curious", 4.0);
                break;
            case PetState.Wave:
                TriggerJump(1, 210);
                SpawnBurstParticles(6);
                PlayLineWithCustomPriority("pet", "wave", "wave", 4.0);
                break;
            case PetState.Run:
                TriggerJump(1, 225);
                SpawnRunDust(dir: 1.0);
                PlayLineWithCustomPriority("peek", "starlaunch", "run", 3.6);
                break;
            case PetState.Trip:
                TriggerSquash(0.18);
                SpawnTripStars();
                PlayLineWithCustomPriority("trip", "trip", "trip", 4.6);
                break;
            case PetState.Dance:
                TriggerSpin();
                SpawnBurstParticles(12);
                PlayLineWithCustomPriority("wink", "dance", "dance", 4.4);
                break;
            case PetState.Pout:
                TriggerSquash(0.14);
                SpawnBurstParticles(6);
                PlayLineWithCustomPriority("shy", "pout", "pout", 4.4);
                break;
        }

        if (target != PetState.Idle)
        {
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.8);
            _stateRevertTimer.Start();
        }
    }

    private void SpawnBurstParticles(int count, bool snackMode = false)
    {
        int affLevel = GetAffectionStatus().Level;
        if (affLevel >= 4) count += 2;
        if (affLevel >= 6) count += 2;

        string[] glyphs = snackMode
            ? (affLevel >= 3 ? ["✦", "✧", "⋆", "★", "♪", "✿"] : ["✦", "✧", "⋆", "★", "♪"])
            : (affLevel >= 3 ? ["♥", "✦", "✧", "⋆", "♡", "★", "✿"] : ["♥", "✦", "✧", "⋆", "♡"]);
        Color[] colors = snackMode
            ? (affLevel >= 4
                ? [Color.FromRgb(255, 232, 130), Color.FromRgb(255, 175, 95), Color.FromRgb(255, 135, 215), Color.FromRgb(124, 225, 255), Color.FromRgb(205, 155, 255)]
                : [Color.FromRgb(255, 224, 120), Color.FromRgb(255, 185, 95), Color.FromRgb(255, 150, 210), Color.FromRgb(135, 220, 255)])
            : (affLevel >= 6
                ? [Color.FromRgb(255, 118, 200), Color.FromRgb(255, 226, 110), Color.FromRgb(110, 228, 255), Color.FromRgb(198, 138, 255), Color.FromRgb(140, 255, 220)]
                : affLevel >= 4
                    ? [Color.FromRgb(255, 125, 198), Color.FromRgb(255, 220, 112), Color.FromRgb(124, 220, 255), Color.FromRgb(202, 148, 255)]
                    : [Color.FromRgb(255, 130, 195), Color.FromRgb(249, 202, 107), Color.FromRgb(124, 216, 255), Color.FromRgb(196, 155, 255)]);

        double centerX = Width / 2.0;
        double baseY = Height - SpriteHost.Height * 0.78;

        for (int i = 0; i < count; i++)
        {
            double angle = -Math.PI / 2.0 + (_rng.NextDouble() - 0.5) * 2.1;
            double speed = 42 + _rng.NextDouble() * 58;
            var tb = new TextBlock
            {
                Text = glyphs[_rng.Next(glyphs.Length)],
                Foreground = new SolidColorBrush(colors[_rng.Next(colors.Length)]),
                FontSize = 14 + _rng.Next(9),
                FontWeight = FontWeights.Bold,
                RenderTransformOrigin = new Point(0.5, 0.5),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.White,
                    BlurRadius = 6,
                    ShadowDepth = 0,
                    Opacity = 0.65
                }
            };

            double x = centerX + (_rng.NextDouble() - 0.5) * (SpriteHost.Width * 0.55);
            double y = baseY + (_rng.NextDouble() - 0.5) * 26;
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            ParticleCanvas.Children.Add(tb);

            _particles.Add(new FloatingParticle
            {
                Visual = tb,
                X = x,
                Y = y,
                Vx = Math.Cos(angle) * speed,
                Vy = Math.Sin(angle) * speed - 20,
                Age = 0,
                MaxAge = 0.95 + _rng.NextDouble() * 0.6,
                BaseScale = 0.8 + _rng.NextDouble() * 0.55
            });
        }
    }

    private void SpawnZzzParticle()
    {
        double x = Width / 2.0 + SpriteHost.Width * 0.14;
        double y = Height - SpriteHost.Height * 0.62;
        var tb = new TextBlock
        {
            Text = _rng.NextDouble() < 0.5 ? "Zzz" : "zZ",
            Foreground = new SolidColorBrush(Color.FromRgb(200, 180, 255)),
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 13 + _rng.Next(4),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Color.FromRgb(140, 110, 255),
                BlurRadius = 8,
                ShadowDepth = 0,
                Opacity = 0.7
            }
        };
        Canvas.SetLeft(tb, x);
        Canvas.SetTop(tb, y);
        ParticleCanvas.Children.Add(tb);

        _particles.Add(new FloatingParticle
        {
            Visual = tb,
            X = x,
            Y = y,
            Vx = 14 + _rng.NextDouble() * 14,
            Vy = -30 - _rng.NextDouble() * 12,
            Age = 0,
            MaxAge = 2.0,
            BaseScale = 0.9
        });
    }

    private void SpawnTripStars()
    {
        Color[] colors =
        [
            Color.FromRgb(255, 226, 110),
            Color.FromRgb(255, 160, 210),
            Color.FromRgb(185, 150, 255)
        ];
        double cx = Width / 2.0;
        double topY = Height - SpriteHost.Height * 0.86;
        for (int i = 0; i < 5; i++)
        {
            double angle = -Math.PI + (i + 0.5) * (Math.PI / 5.0);
            var tb = new TextBlock
            {
                Text = i % 2 == 0 ? "★" : "✦",
                Foreground = new SolidColorBrush(colors[i % colors.Length]),
                FontSize = 14 + _rng.Next(4),
                FontWeight = FontWeights.Bold
            };
            double x = cx + Math.Cos(angle) * 28;
            double y = topY + Math.Sin(angle) * 14;
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            ParticleCanvas.Children.Add(tb);

            _particles.Add(new FloatingParticle
            {
                Visual = tb,
                X = x,
                Y = y,
                Vx = Math.Cos(angle) * 32,
                Vy = Math.Sin(angle) * 22 - 18,
                Age = 0,
                MaxAge = 1.25,
                BaseScale = 0.95
            });
        }
    }

    private void SpawnRunDust(double dir)
    {
        var tb = new TextBlock
        {
            Text = _rng.NextDouble() < 0.5 ? "✧" : "⋆",
            Foreground = new SolidColorBrush(_rng.NextDouble() < 0.5
                ? Color.FromRgb(180, 225, 255)
                : Color.FromRgb(255, 210, 240)),
            FontSize = 11 + _rng.Next(4),
            FontWeight = FontWeights.Bold
        };
        double x = Width / 2.0 - dir * (SpriteHost.Width * 0.16);
        double y = Height - 18 - _rng.Next(10);
        Canvas.SetLeft(tb, x);
        Canvas.SetTop(tb, y);
        ParticleCanvas.Children.Add(tb);

        _particles.Add(new FloatingParticle
        {
            Visual = tb,
            X = x,
            Y = y,
            Vx = -dir * (28 + _rng.NextDouble() * 24),
            Vy = -14 - _rng.NextDouble() * 14,
            Age = 0,
            MaxAge = 0.55,
            BaseScale = 0.85
        });
    }

    private void IdleAmbientTimer_Tick(object? sender, EventArgs e)
    {
        _idleAmbientTimer.Interval = TimeSpan.FromSeconds(NextAmbientIntervalSec());
        if (!IsVisible || _isDragging || IsPeekingCollapsed()) return;

        double idleFor = _elapsedSec - _lastInteractionSec;
        if (_state == PetState.Idle && idleFor > 600)
        {
            _walkTargetX = null;
            _facingDir = 1.0;
            SetState(PetState.Sleep);
            ShowBubble(_quotes.Pick("sleep"), 4.0);
            SpawnZzzParticle();
            return;
        }

        if (_settings.AutoChatter && _state == PetState.Idle && _bubbleTargetOpacity < 0.1)
        {
            ShowBubble(_quotes.PickIdleAmbient(), 5.0);
            SpawnBurstParticles(3);
        }
    }

    private void CareTimer_Tick(object? sender, EventArgs e)
    {
        if (!IsVisible || _isDragging || _starActive || _state == PetState.Sleep) return;
        var now = DateTime.Now;

        if (_settings.HourlyChimeEnabled && now.Minute == 0 && now.Hour != _lastHourlyAnnouncedHour)
        {
            _lastHourlyAnnouncedHour = now.Hour;
            string greeting = now.Hour switch
            {
                >= 6 and < 11 => $"叮咚～{now.Hour}:00 早安呀！新的一天猫猫陪你元气出发～",
                >= 11 and < 14 => $"叮咚～{now.Hour}:00 到饭点啦，记得好好吃午饭哦！",
                >= 14 and < 18 => $"叮咚～{now.Hour}:00 下午茶时间，伸个懒腰补充点能量吧～",
                >= 18 and < 22 => $"叮咚～{now.Hour}:00 晚上好呀，今天也辛苦啦，猫猫给你点个赞！",
                >= 22 => $"叮咚～{now.Hour}:00 已经不早咯，慢慢收尾准备休息吧🌙",
                _ => $"叮咚～凌晨 {now.Hour}:00 啦，快快钻进被窝睡觉呀🌙"
            };
            if (!IsPeekingCollapsed())
                TriggerJump(1, 175);
            _sound.PlayChimeOnly("peek");
            ShowBubble(greeting, 6.0);
            _nextBreakUtc = DateTime.UtcNow.AddMinutes(Math.Max(3, Math.Min(Math.Clamp(_settings.BreakReminderMinutes, 15, 180), (_nextBreakUtc - DateTime.UtcNow).TotalMinutes)));
            return;
        }

        if (_settings.BreakReminderEnabled && DateTime.UtcNow >= _nextBreakUtc)
        {
            _nextBreakUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(_settings.BreakReminderMinutes, 15, 180));
            bool isLateNight = (now.Hour == 23 && now.Minute >= 30) || now.Hour < 4;
            if (!IsPeekingCollapsed())
            {
                SetState(isLateNight ? PetState.Curious : PetState.Stretch);
                TriggerSquash(isLateNight ? 0.10 : -0.09);
                _stateRevertTimer.Stop();
                _stateRevertTimer.Interval = TimeSpan.FromSeconds(4.2);
                _stateRevertTimer.Start();
            }
            PlayLineWithCustomPriority(isLateNight ? "sleep" : "pet", isLateNight ? "night" : "break", isLateNight ? "nightReminder" : "breakReminder", 6.5);
        }
    }

    private void AutoBehaviorTimer_Tick(object? sender, EventArgs e)
    {
        _autoBehaviorTimer.Interval = TimeSpan.FromSeconds(NextAutoBehaviorSec());
        if (!IsVisible || !_settings.AutoWalk || _isDragging || _isMenuOpen || _starActive) return;
        if (_dockEdge != DockEdge.None || _state != PetState.Idle || _walkTargetX.HasValue) return;

        double roll = _rng.NextDouble();
        if (roll < 0.50)
        {
            // Autonomous gentle stroll along taskbar!
            var work = SystemParameters.WorkArea;
            double padX = (Width - SpriteHost.Width) / 2.0;
            double minLeft = work.Left - padX + 36;
            double maxLeft = work.Right - padX - SpriteHost.Width - 36;
            if (maxLeft <= minLeft + 40) return;

            double delta = (120 + _rng.NextDouble() * 240) * (_rng.NextDouble() < 0.5 ? -1 : 1);
            double target = Math.Clamp(Left + delta, minLeft, maxLeft);
            if (Math.Abs(target - Left) < 55)
                target = Left < (minLeft + maxLeft) / 2.0 ? Math.Min(maxLeft, Left + 180) : Math.Max(minLeft, Left - 180);

            _walkTargetX = target;
            _facingDir = target >= Left ? -1.0 : 1.0; // Flip playfully toward walk direction
            Top = work.Bottom - Height + 4;
            _walkStepAccum = 0;
        }
        else if (roll < 0.68)
        {
            // Silent cozy stretch
            SetState(PetState.Stretch);
            TriggerSquash(-0.08);
            _stateRevertTimer.Stop();
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.0);
            _stateRevertTimer.Start();
        }
        else if (roll < 0.84)
        {
            // Silent little snack nibble
            SetState(PetState.Eat);
            SpawnBurstParticles(3, snackMode: true);
            _stateRevertTimer.Stop();
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.2);
            _stateRevertTimer.Start();
        }
        else
        {
            // Silent curious look around
            SetState(PetState.Curious);
            _stateRevertTimer.Stop();
            _stateRevertTimer.Interval = TimeSpan.FromSeconds(2.8);
            _stateRevertTimer.Start();
        }
    }

    private void AnimTimer_Tick(object? sender, EventArgs e)
    {
        const double dt = 0.016;
        _elapsedSec += dt;

        // 1. Edge peek smooth slide-in / slide-out animation
        if (_dockEdge != DockEdge.None && !_isDragging)
        {
            double targetX;
            if (_isPeekExpanded)
            {
                targetX = GetEdgeFullX(_dockEdge);
            }
            else
            {
                double hoverNudge = PetImage.IsMouseOver ? (_dockEdge == DockEdge.Left ? 6 : -6) : 0;
                targetX = GetEdgePeekX(_dockEdge) + hoverNudge;
            }
            double diff = targetX - Left;
            if (Math.Abs(diff) > 0.4)
                Left += diff * 0.18;
            else
                Left = targetX;
            Top = _dockTopY;
        }

        // 2. Star toy chase (multi-pose sprint + 18% stumble easter egg!) OR autonomous taskbar stroll
        double walkBobY = 0;
        double walkSwayDeg = 0;
        if (_starActive && !_isDragging)
        {
            var work = SystemParameters.WorkArea;
            double padX = (Width - SpriteHost.Width) / 2.0;
            _starElapsed += dt;
            _starVy += 980.0 * dt;
            _starX += _starVx * dt;
            _starY += _starVy * dt;

            if (_starX < work.Left + 8)
            {
                _starX = work.Left + 8;
                _starVx = Math.Abs(_starVx) * 0.72;
            }
            else if (_starX > work.Right - 76)
            {
                _starX = work.Right - 76;
                _starVx = -Math.Abs(_starVx) * 0.72;
            }

            if (_starY >= _starGroundY)
            {
                _starY = _starGroundY;
                if (Math.Abs(_starVy) > 55)
                    _starVy = -_starVy * 0.54;
                else
                    _starVy = 0;
                _starVx *= 0.92;
            }

            _starAngle += (_starVx * 0.55 + 95) * dt;
            _starToyWindow?.UpdateTransform(_starX, _starY, _starAngle, 1.0 + Math.Sin(_starElapsed * 8) * 0.06);

            double starCenterX = _starX + 34.0;
            double catCenterX = Left + Width / 2.0;
            double diff = starCenterX - catCenterX;

            if (_starTripRemainSec > 0)
            {
                // Cute comical stumble & determined recovery!
                _starTripRemainSec -= dt;
                Left = Math.Clamp(Left + _starTripSlideVx * dt, work.Left - padX, work.Right - padX - SpriteHost.Width);
                _starTripSlideVx *= 0.88;
                walkSwayDeg = Math.Sin(_elapsedSec * 9.0) * 2.5;
                if (_starTripRemainSec <= 0)
                {
                    TriggerJump(1, 200);
                    TriggerSquash(0.14);
                    SetState(PetState.Run);
                    SpawnBurstParticles(6);
                }
            }
            else
            {
                if (_starTripPlanned && !_starTrippedAlready && _starElapsed > 0.55 && Math.Abs(diff) > 95 && Math.Abs(diff) < 290)
                {
                    _starTrippedAlready = true;
                    _starTripRemainSec = 1.45;
                    _starTripSlideVx = Math.Sign(diff) * 115.0;
                    SetState(PetState.Trip);
                    TriggerSquash(0.18);
                    SpawnTripStars();
                    PlayLineWithCustomPriority("trip", "trip", "trip", 4.6);
                }
                else
                {
                    double runSpeed = _starTrippedAlready ? 205.0 : 172.0;
                    double runDir = diff >= 0 ? 1.0 : -1.0;
                    if (Math.Abs(diff) > 10)
                    {
                        _facingDir = runDir > 0 ? -1.0 : 1.0;
                        double step = runDir * Math.Min(Math.Abs(diff), runSpeed * dt);
                        Left += step;
                        _walkStepAccum += dt * 1.9;
                        walkBobY = -Math.Abs(Math.Sin(_walkStepAccum * 9.5)) * 10.5;
                        walkSwayDeg = runDir * 7.0 + Math.Sin(_walkStepAccum * 9.5) * 4.5;

                        int phase = (int)(_walkStepAccum * 2.8) % 4;
                        if (phase != _runPosePhase)
                        {
                            _runPosePhase = phase;
                            SetState(phase switch
                            {
                                1 => PetState.Wave,
                                3 => PetState.Happy,
                                _ => PetState.Run
                            });
                        }

                        _runDustAccum += dt;
                        if (_runDustAccum >= 0.18)
                        {
                            _runDustAccum = 0;
                            SpawnRunDust(runDir);
                        }
                    }

                    double catchDist = Math.Max(48, SpriteHost.Width * 0.28);
                    bool caught = (_starElapsed > 0.35 && Math.Abs(diff) < catchDist && Math.Abs(_starY - _starGroundY) < 105)
                                  || _starElapsed > 8.5;
                    if (caught)
                    {
                        _starActive = false;
                        _starToyWindow?.Hide();
                        _facingDir = 1.0;
                        SetState(_rng.NextDouble() < 0.5 ? PetState.Dance : PetState.Happy);
                        TriggerJump(1, 240);
                        TriggerSquash(0.16);
                        SpawnBurstParticles(14);
                        PlayLineWithCustomPriority("pet", "starcatch", "starCatch", 4.6);
                        AddAffection(5, "star", 10.0, isStarCatch: true);
                        _stateRevertTimer.Stop();
                        _stateRevertTimer.Interval = TimeSpan.FromSeconds(3.8);
                        _stateRevertTimer.Start();
                    }
                }
            }
        }
        else if (_walkTargetX.HasValue && !_isDragging && _dockEdge == DockEdge.None)
        {
            double diff = _walkTargetX.Value - Left;
            const double walkSpeed = 82.0;
            if (Math.Abs(diff) <= walkSpeed * dt + 1.0)
            {
                Left = _walkTargetX.Value;
                _walkTargetX = null;
                _facingDir = 1.0;
                SetState(PetState.Idle);
                SaveSettings();
            }
            else
            {
                Left += Math.Sign(diff) * walkSpeed * dt;
                _walkStepAccum += dt;
                walkBobY = -Math.Abs(Math.Sin(_walkStepAccum * 9.5)) * 7.8;
                walkSwayDeg = Math.Sin(_walkStepAccum * 9.5) * 3.8;
                int strollPhase = (int)(_walkStepAccum * 2.1) % 3;
                if (strollPhase != _runPosePhase)
                {
                    _runPosePhase = strollPhase;
                    SetState(strollPhase switch
                    {
                        0 => PetState.Wave,
                        1 => PetState.Idle,
                        _ => PetState.Run
                    });
                }
            }
        }

        // 3. Natural automatic blinking in Idle state
        if (_state == PetState.Idle && _idleBlinkSprite != null && !_isDragging && !_walkTargetX.HasValue)
        {
            if (_isBlinking)
            {
                _blinkRemainSec -= dt;
                if (_blinkRemainSec <= 0)
                {
                    _isBlinking = false;
                    if (_sprites.TryGetValue(PetState.Idle, out var idleBmp))
                        PetImage.Source = idleBmp;
                    if (_doubleBlinkPending)
                    {
                        _doubleBlinkPending = false;
                        _nextBlinkSec = 0.16;
                    }
                    else
                    {
                        _nextBlinkSec = 2.8 + _rng.NextDouble() * 2.6;
                    }
                }
            }
            else
            {
                _nextBlinkSec -= dt;
                if (_nextBlinkSec <= 0)
                {
                    _isBlinking = true;
                    _blinkRemainSec = 0.13;
                    _doubleBlinkPending = _rng.NextDouble() < 0.25 && _nextBlinkSec > -0.05;
                    PetImage.Source = _idleBlinkSprite;
                }
            }
        }

        // 4. Gravity jump physics
        if (_jumpY > 0 || _jumpVy > 0)
        {
            _jumpVy -= 920.0 * dt;
            _jumpY += _jumpVy * dt;
            if (_jumpY <= 0)
            {
                _jumpY = 0;
                if (_jumpsLeft > 0)
                {
                    _jumpsLeft--;
                    _jumpVy = 215.0;
                    TriggerSquash(0.10);
                }
                else
                {
                    _jumpVy = 0;
                    TriggerSquash(0.12);
                }
            }
        }

        // 5. Spring squash & stretch decay
        double accel = -190.0 * _squashOffset - 13.0 * _squashVelocity;
        _squashVelocity += accel * dt;
        _squashOffset += _squashVelocity * dt;

        // 6. 2.5D playful spin factor
        double spinScaleX = 1.0;
        if (_spinRemainSec > 0)
        {
            _spinRemainSec = Math.Max(0, _spinRemainSec - dt);
            double p = 1.0 - (_spinRemainSec / SpinDurationSec);
            spinScaleX = Math.Cos(p * 2.0 * Math.PI);
            if (Math.Abs(spinScaleX) < 0.08) spinScaleX = spinScaleX >= 0 ? 0.08 : -0.08;
        }

        // 7. Smooth facing mirror interpolation
        _currentFacingScale += (_facingDir - _currentFacingScale) * 0.22;

        // 8. State-specific ambient motion
        double breathAmp = _state == PetState.Sleep ? 0.022 : 0.015;
        double breathFreq = _state == PetState.Sleep ? 1.4 : 2.3;
        double breath = Math.Sin(_elapsedSec * breathFreq) * breathAmp;
        double stateStretchY = 0;
        double stateBobY = 0;
        double targetAngle = 0;

        if (_state == PetState.Drag)
        {
            double angAccel = -140.0 * _dragAngle - 11.0 * _dragAngleVel;
            _dragAngleVel += angAccel * dt;
            _dragAngle += _dragAngleVel * dt;
            targetAngle = Math.Clamp(_dragAngle, -22, 22);
        }
        else if (IsPeekingCollapsed() && _state != PetState.Sleep)
        {
            if (_edgePeekSprite != null && !ReferenceEquals(PetImage.Source, _edgePeekSprite))
                PetImage.Source = _edgePeekSprite;
            _facingDir = _dockEdge == DockEdge.Left ? -1.0 : 1.0; // Right edge faces left, left edge mirrors to face right!
            targetAngle = Math.Sin(_elapsedSec * 1.4) * 0.6; // Stay flush against the screen bezel while breathing gently!
        }
        else if (_walkTargetX.HasValue || _starActive)
        {
            targetAngle = walkSwayDeg;
            stateBobY = walkBobY;
        }
        else
        {
            switch (_state)
            {
                case PetState.Sleep:
                    targetAngle = Math.Sin(_elapsedSec * 0.9) * 1.4;
                    _sleepZzzAccum += dt;
                    if (_sleepZzzAccum >= 1.9) { _sleepZzzAccum = 0; SpawnZzzParticle(); }
                    break;
                case PetState.Happy:
                    targetAngle = Math.Sin(_elapsedSec * 6.5) * 3.0;
                    break;
                case PetState.Shy:
                    targetAngle = Math.Sin(_elapsedSec * 4.5) * 3.2;
                    break;
                case PetState.Wink:
                    targetAngle = Math.Sin(_elapsedSec * 3.8) * 2.8;
                    break;
                case PetState.Eat:
                    stateStretchY = Math.Sin(_elapsedSec * 10.5) * 0.022;
                    targetAngle = Math.Sin(_elapsedSec * 5.2) * 1.6;
                    break;
                case PetState.Stretch:
                    stateStretchY = 0.045 + Math.Sin(_elapsedSec * 2.8) * 0.025;
                    break;
                case PetState.Curious:
                    targetAngle = 4.5 + Math.Sin(_elapsedSec * 1.8) * 1.8;
                    break;
                case PetState.Wave:
                    targetAngle = Math.Sin(_elapsedSec * 5.8) * 2.6;
                    break;
                case PetState.Run:
                    targetAngle = 5.5 + Math.Sin(_elapsedSec * 8.5) * 2.8;
                    stateBobY = -Math.Abs(Math.Sin(_elapsedSec * 8.5)) * 5.0;
                    break;
                case PetState.Trip:
                    targetAngle = Math.Sin(_elapsedSec * 9.0) * 2.6;
                    break;
                case PetState.Dance:
                    targetAngle = Math.Sin(_elapsedSec * 6.8) * 5.2;
                    stateBobY = -Math.Abs(Math.Sin(_elapsedSec * 6.8)) * 7.5;
                    break;
                case PetState.Pout:
                    targetAngle = Math.Sin(_elapsedSec * 7.5) * 1.6;
                    break;
                default:
                    targetAngle = Math.Sin(_elapsedSec * 1.15) * 1.3;
                    break;
            }
        }

        double baseScaleX = 1.0 + _squashOffset - breath * 0.45 - stateStretchY * 0.35;
        PetScale.ScaleX = baseScaleX * _currentFacingScale * spinScaleX;
        PetScale.ScaleY = 1.0 - _squashOffset + breath + stateStretchY;
        PetRotate.Angle += (targetAngle - PetRotate.Angle) * 0.25;
        PetTranslate.Y = -_jumpY + stateBobY;

        // 9. Smooth bubble fade
        _bubbleCurrentOpacity += (_bubbleTargetOpacity - _bubbleCurrentOpacity) * 0.16;
        if (Math.Abs(_bubbleTargetOpacity - _bubbleCurrentOpacity) < 0.005)
            _bubbleCurrentOpacity = _bubbleTargetOpacity;
        BubbleContainer.Opacity = _bubbleCurrentOpacity;
        BubbleTranslate.Y = (1.0 - _bubbleCurrentOpacity) * 10.0;

        // 10. Floating particles
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            if (p.Age >= p.MaxAge)
            {
                ParticleCanvas.Children.Remove(p.Visual);
                _particles.RemoveAt(i);
                continue;
            }
            double t = p.Age / p.MaxAge;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            p.Vx *= 0.96;
            p.Vy *= 0.97;
            Canvas.SetLeft(p.Visual, p.X);
            Canvas.SetTop(p.Visual, p.Y);
            p.Visual.Opacity = t < 0.2 ? t / 0.2 : Math.Max(0, 1.0 - (t - 0.2) / 0.8);
            double s = p.BaseScale * (0.85 + Math.Sin(t * Math.PI) * 0.35);
            p.Visual.RenderTransform = new ScaleTransform(s, s);
        }
    }

    private void PetImage_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_dockEdge != DockEdge.None && !_isDragging)
        {
            _peekRetractTimer.Stop();
        }
    }

    private void PetImage_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_dockEdge != DockEdge.None && _isPeekExpanded && !_isDragging && !_isMenuOpen && _settingsWindow == null && _quotesWindow == null)
        {
            _peekRetractTimer.Stop();
            _peekRetractTimer.Start();
        }
    }

    private Point GetScreenMousePos()
    {
        var p = Forms.Control.MousePosition;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            var dpi = source.CompositionTarget.TransformFromDevice;
            return dpi.Transform(new Point(p.X, p.Y));
        }
        return new Point(p.X, p.Y);
    }

    private void PetImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isPointerDown = true;
        _isDragging = false;
        _pointerDownScreen = GetScreenMousePos();
        _windowStartPos = new Point(Left, Top);
        _prevDragX = _pointerDownScreen.X;
        _peekRetractTimer.Stop();
        PetImage.CaptureMouse();
        e.Handled = true;
    }

    private void PetImage_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPointerDown) return;

        var cur = GetScreenMousePos();
        double totalDx = cur.X - _pointerDownScreen.X;
        double totalDy = cur.Y - _pointerDownScreen.Y;

        if (!_isDragging && (Math.Abs(totalDx) > 5 || Math.Abs(totalDy) > 5))
        {
            _isDragging = true;
            _walkTargetX = null;
            CancelStarChase();
            _dockEdge = DockEdge.None;
            _isPeekExpanded = false;
            _facingDir = 1.0;
            _spinRemainSec = 0;
            _stateBeforeDrag = _state == PetState.Sleep ? PetState.Idle : _state;
            _stateRevertTimer.Stop();
            SetState(PetState.Drag);
            ShowBubble(_sound.PlayInteraction("drag", "drag") ?? _quotes.Pick("drag"), 2.6);
        }

        if (_isDragging)
        {
            double stepDx = cur.X - _prevDragX;
            _prevDragX = cur.X;
            Left = _windowStartPos.X + totalDx;
            Top = _windowStartPos.Y + totalDy;
            _dragAngleVel = Math.Clamp(_dragAngleVel - stepDx * 7.5, -240, 240);
        }
    }

    private void PetImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPointerDown) return;
        _isPointerDown = false;
        PetImage.ReleaseMouseCapture();

        if (_isDragging)
        {
            _isDragging = false;
            var work = SystemParameters.WorkArea;
            double padX = (Width - SpriteHost.Width) / 2.0;
            double spriteLeft = Left + padX;
            double spriteRight = spriteLeft + SpriteHost.Width;

            _dragAngle = 0;
            _dragAngleVel = 0;
            _lastInteractionSec = _elapsedSec;

            // Auto-dock onto left or right screen edge only when truly pressed against the border!
            double edgeMargin = SpriteHost.Width * 0.105; // 标准 210px 时约 22px，30% 迷你时约 6.6px
            if (_settings.EdgePeekEnabled && spriteLeft <= work.Left - edgeMargin)
            {
                DockToEdge(DockEdge.Left, startCollapsed: true, announce: true);
                TriggerSquash(0.12);
                return;
            }
            if (_settings.EdgePeekEnabled && spriteRight >= work.Right + edgeMargin)
            {
                DockToEdge(DockEdge.Right, startCollapsed: true, announce: true);
                TriggerSquash(0.12);
                return;
            }

            _dockEdge = DockEdge.None;
            double bottomDist = Math.Abs((Top + Height) - work.Bottom);
            if (bottomDist < 64)
                Top = work.Bottom - Height + 4;
            Left = Math.Clamp(Left, work.Left - padX, work.Right - padX - SpriteHost.Width);
            Top = Math.Clamp(Top, work.Top - 20, work.Bottom - Height + 8);
            SaveSettings();

            SetState(_stateBeforeDrag == PetState.Drag ? PetState.Idle : _stateBeforeDrag);
            TriggerSquash(0.14);
        }
        else
        {
            // Every click triggers lively petting/actions (NO accidental double-click sleep!)
            PerformHeadPat();
        }
        e.Handled = true;
    }

    private void PetImage_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_wpfMenu != null)
        {
            _peekRetractTimer.Stop();
            SyncMenuChecks();
            _wpfMenu.IsOpen = true;
        }
        e.Handled = true;
    }

    private void ToggleTopmost()
    {
        _settings.Topmost = !_settings.Topmost;
        Topmost = _settings.Topmost;
        SaveSettings();
        SyncMenuChecks();
    }

    private void ToggleAutoChatter()
    {
        _settings.AutoChatter = !_settings.AutoChatter;
        SaveSettings();
        SyncMenuChecks();
    }

    private void ToggleAutoWalk()
    {
        _settings.AutoWalk = !_settings.AutoWalk;
        if (!_settings.AutoWalk && _walkTargetX.HasValue)
        {
            _walkTargetX = null;
            _facingDir = 1.0;
            SetState(PetState.Idle);
        }
        SaveSettings();
        SyncMenuChecks();
    }

    private void ToggleEdgePeekEnabled()
    {
        _settings.EdgePeekEnabled = !_settings.EdgePeekEnabled;
        if (!_settings.EdgePeekEnabled && _dockEdge != DockEdge.None)
        {
            Left = GetEdgeFullX(_dockEdge);
            _dockEdge = DockEdge.None;
            _isPeekExpanded = false;
            SetState(PetState.Idle);
        }
        SaveSettings();
        SyncMenuChecks();
    }

    private void ToggleSoundEnabled()
    {
        SetSoundEnabled(!_settings.SoundEnabled, playPreview: true);
    }

    public void SetSoundEnabled(bool enabled, bool playPreview = true)
    {
        _settings.SoundEnabled = enabled;
        _sound.Enabled = enabled;
        SaveSettings();
        SyncMenuChecks();
        if (enabled && playPreview && _settings.SoundVolume > 0.001)
            _sound.PlayChimeOnly("pet");
    }

    public void SetSoundVolume(double vol, bool playPreview = true, bool save = true)
    {
        vol = Math.Clamp(vol, 0.0, 1.0);
        _settings.SoundVolume = vol;
        _sound.Volume = vol;
        bool shouldEnable = vol > 0.001;
        _settings.SoundEnabled = shouldEnable;
        _sound.Enabled = shouldEnable;
        if (save) SaveSettings();
        SyncMenuChecks();
        if (playPreview && shouldEnable)
            _sound.PlayChimeOnly("pet");
    }

    public void PlayPreviewChime()
    {
        if (_settings.SoundEnabled && _settings.SoundVolume > 0.001)
            _sound.PlayChimeOnly("pet");
    }

    public void SaveSettingsNow() => SaveSettings();

    public void ApplyBehaviorSettings(
        bool topmost,
        bool edgePeek,
        bool autoWalk,
        bool autoChatter,
        bool hourlyChime,
        bool breakReminder,
        int breakMinutes)
    {
        _settings.Topmost = topmost;
        Topmost = topmost;

        _settings.AutoWalk = autoWalk;
        if (!autoWalk && _walkTargetX.HasValue)
        {
            _walkTargetX = null;
            _facingDir = 1.0;
            SetState(PetState.Idle);
        }

        _settings.EdgePeekEnabled = edgePeek;
        if (!edgePeek && _dockEdge != DockEdge.None)
        {
            Left = GetEdgeFullX(_dockEdge);
            _dockEdge = DockEdge.None;
            _isPeekExpanded = false;
            SetState(PetState.Idle);
        }

        _settings.AutoChatter = autoChatter;
        _settings.HourlyChimeEnabled = hourlyChime;

        int clampedMins = Math.Clamp(breakMinutes, 15, 180);
        bool resetBreakTimer = (!_settings.BreakReminderEnabled && breakReminder)
                               || _settings.BreakReminderMinutes != clampedMins;
        _settings.BreakReminderEnabled = breakReminder;
        _settings.BreakReminderMinutes = clampedMins;
        if (resetBreakTimer)
            _nextBreakUtc = DateTime.UtcNow.AddMinutes(clampedMins);

        SaveSettings();
        SyncMenuChecks();
    }

    public void SetVoiceMode(VoiceSourceMode mode)
    {
        _settings.VoiceMode = mode;
        _sound.VoiceMode = mode;
        SaveSettings();
        _settingsWindow?.RefreshFromOwner();
        _quotesWindow?.RefreshVoiceModeOnly();
    }

    public void OpenQuotesEditor()
    {
        _peekRetractTimer.Stop();
        if (_quotesWindow != null)
        {
            if (!_quotesWindow.IsVisible) _quotesWindow.Show();
            _quotesWindow.Activate();
            _quotesWindow.RefreshAll();
            return;
        }

        _quotesWindow = new QuotesEditorWindow(this);
        _quotesWindow.Closed += (_, _) =>
        {
            _quotesWindow = null;
            if (_dockEdge != DockEdge.None && _isPeekExpanded && !PetImage.IsMouseOver && _settingsWindow == null)
            {
                _peekRetractTimer.Stop();
                _peekRetractTimer.Start();
            }
        };
        _quotesWindow.Show();
        _quotesWindow.Activate();
    }

    public void OpenUserQuotesFromSettings() => OpenQuotesEditor();

    public void OpenRawQuotesInNotepad() => OpenQuotesFile();

    public void OpenUserDataFolder()
    {
        try
        {
            _quotes.EnsureUserQuotesFile();
            _sound.EnsureUserSoundsGuide();
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_userDataDir}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开本地数据目录：{ex.Message}", "星夜猫耳桌宠");
        }
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool showDialogWhenLatest = true)
    {
        if (_isCheckingUpdate)
        {
            return new UpdateCheckResult(
                Success: false,
                HasUpdate: false,
                CurrentVersion: UpdateChecker.CurrentVersionText,
                LatestVersion: UpdateChecker.CurrentVersionText,
                ReleaseUrl: UpdateChecker.ReleasesPageUrl,
                DownloadUrl: null,
                Summary: null,
                ErrorMessage: "正在检查更新中，请稍候…");
        }

        _isCheckingUpdate = true;
        try
        {
            var result = await UpdateChecker.CheckAsync();
            if (!result.Success)
            {
                var openWeb = MessageBox.Show(
                    $"暂未连上 GitHub：{result.ErrorMessage}\n\n是否直接打开 Releases 发布页面手动查看？",
                    "星夜猫猫 - 检查更新",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (openWeb == MessageBoxResult.Yes)
                    OpenExternalUrl(UpdateChecker.ReleasesPageUrl);
                return result;
            }

            if (result.HasUpdate)
            {
                _sound.PlayChimeOnly("wake");
                ShowBubble($"发现星夜猫猫新版本 {result.LatestVersion} 啦，快来看看有什么新惊喜吧✨", 5.2);
                string summaryBlock = string.IsNullOrWhiteSpace(result.Summary)
                    ? string.Empty
                    : $"\n\n更新内容：\n{result.Summary}";
                var ans = MessageBox.Show(
                    $"发现新版本啦！\n当前版本：{result.CurrentVersion}\n最新版本：{result.LatestVersion}{summaryBlock}\n\n是否立即在浏览器打开新版发布页面下载？",
                    "星夜猫猫 - 发现新版本",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (ans == MessageBoxResult.Yes)
                    OpenExternalUrl(result.ReleaseUrl);
                return result;
            }

            _sound.PlayChimeOnly("pet");
            ShowBubble($"已经是最新版本 {result.CurrentVersion} 啦，猫猫一直保持最新状态喵～✨", 4.5);
            if (showDialogWhenLatest)
            {
                MessageBox.Show(
                    $"当前已经是最新版本（{result.CurrentVersion}）啦！",
                    "星夜猫猫 - 检查更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            return result;
        }
        finally
        {
            _isCheckingUpdate = false;
        }
    }

    private static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开浏览器：{ex.Message}", "星夜猫耳桌宠");
        }
    }

    private void OpenSettingsWindow()
    {
        _peekRetractTimer.Stop();
        if (_settingsWindow != null)
        {
            if (!_settingsWindow.IsVisible) _settingsWindow.Show();
            _settingsWindow.Activate();
            _settingsWindow.RefreshFromOwner();
            return;
        }

        _settingsWindow = new SettingsWindow(this);
        var work = SystemParameters.WorkArea;
        const double estW = 404;
        const double estH = 690;
        double desiredX = _dockEdge == DockEdge.Left
            ? work.Left + 240
            : _dockEdge == DockEdge.Right
                ? work.Right - estW - 240
                : Left - estW - 12;
        if (desiredX < work.Left + 16)
            desiredX = Left + Width + 12;
        if (desiredX + estW > work.Right - 16)
            desiredX = (work.Left + work.Right - estW) / 2.0;

        double desiredY = Math.Clamp(Top + Height - estH, work.Top + 24, work.Bottom - estH - 24);
        _settingsWindow.WindowStartupLocation = WindowStartupLocation.Manual;
        _settingsWindow.Left = Math.Clamp(desiredX, work.Left + 16, Math.Max(work.Left + 16, work.Right - estW - 16));
        _settingsWindow.Top = Math.Clamp(desiredY, work.Top + 16, Math.Max(work.Top + 16, work.Bottom - estH - 16));

        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            if (_dockEdge != DockEdge.None && _isPeekExpanded && !PetImage.IsMouseOver)
            {
                _peekRetractTimer.Stop();
                _peekRetractTimer.Start();
            }
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ToggleVisibility()
    {
        if (IsVisible) Hide();
        else { Show(); Activate(); }
        SyncMenuChecks();
    }

    private void OpenQuotesFile()
    {
        try
        {
            string userQuotes = _quotes.EnsureUserQuotesFile();
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{userQuotes}\"")
            {
                UseShellExecute = true
            });
            _sound.PlayChimeOnly("peek");
            ShowBubble("已打开私人台词文件～修改或新增句子后保存，就会优先显示你的专属台词哦✨", 5.2);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开私人台词文件：{ex.Message}", "星夜猫耳桌宠");
        }
    }

    private void ExitApp()
    {
        _careTimer.Stop();
        _starToyWindow?.Close();
        _starToyWindow = null;
        _quotesWindow?.Close();
        _quotesWindow = null;
        _settingsWindow?.Close();
        _settingsWindow = null;
        SaveSettings();
        _sound.Dispose();
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        Application.Current.Shutdown();
    }

    private void SyncMenuChecks()
    {
        if (_wpfTopmostItem != null) _wpfTopmostItem.IsChecked = _settings.Topmost;
        if (_wpfAutoChatItem != null) _wpfAutoChatItem.IsChecked = _settings.AutoChatter;
        if (_wpfAutoWalkItem != null) _wpfAutoWalkItem.IsChecked = _settings.AutoWalk;
        if (_wpfEdgePeekItem != null) _wpfEdgePeekItem.IsChecked = _settings.EdgePeekEnabled;
        if (_wpfSoundItem != null) _wpfSoundItem.IsChecked = _settings.SoundEnabled;
        if (_wpfToggleVisItem != null) _wpfToggleVisItem.Header = IsVisible ? "隐藏猫猫" : "显示猫猫";

        if (_trayTopmostItem != null) _trayTopmostItem.Checked = _settings.Topmost;
        if (_trayAutoChatItem != null) _trayAutoChatItem.Checked = _settings.AutoChatter;
        if (_trayAutoWalkItem != null) _trayAutoWalkItem.Checked = _settings.AutoWalk;
        if (_trayEdgePeekItem != null) _trayEdgePeekItem.Checked = _settings.EdgePeekEnabled;
        if (_traySoundItem != null) _traySoundItem.Checked = _settings.SoundEnabled;
        if (_trayToggleVisItem != null) _trayToggleVisItem.Text = IsVisible ? "隐藏猫猫" : "显示猫猫";
        _settingsWindow?.RefreshFromOwner();
    }

    private void BuildWpfContextMenu()
    {
        var menu = new ContextMenu();
        menu.Opened += (_, _) => _isMenuOpen = true;
        menu.Closed += (_, _) =>
        {
            _isMenuOpen = false;
            if (_dockEdge != DockEdge.None && !PetImage.IsMouseOver)
            {
                _peekRetractTimer.Stop();
                _peekRetractTimer.Start();
            }
        };

        menu.Items.Add(MakeWpfItem("打开设置面板 (音量 / 体型) ⚙️", (_, _) => OpenSettingsWindow()));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeWpfItem("抛一颗小星星 ✨", (_, _) => ThrowStarToy()));
        menu.Items.Add(MakeWpfItem("投喂星光小鱼干 🐟", (_, _) => FeedSnack()));
        menu.Items.Add(MakeWpfItem("给猫猫比个心 💖", (_, _) => DoWinkKiss()));
        menu.Items.Add(MakeWpfItem("听猫猫说句情话 ✨", (_, _) => SaySweetQuote()));
        menu.Items.Add(MakeWpfItem("摸摸猫猫头 💕", (_, _) => PerformHeadPat()));
        menu.Items.Add(new Separator());

        var actionMenu = new MenuItem { Header = "动作展示" };
        actionMenu.Items.Add(MakeWpfItem("元气待机", (_, _) => DemoAction(PetState.Idle)));
        actionMenu.Items.Add(MakeWpfItem("开心跳跃", (_, _) => DemoAction(PetState.Happy)));
        actionMenu.Items.Add(MakeWpfItem("害羞脸红", (_, _) => DemoAction(PetState.Shy)));
        actionMenu.Items.Add(MakeWpfItem("Wink 比心", (_, _) => DemoAction(PetState.Wink)));
        actionMenu.Items.Add(MakeWpfItem("啃小鱼干", (_, _) => DemoAction(PetState.Eat)));
        actionMenu.Items.Add(MakeWpfItem("伸懒腰", (_, _) => DemoAction(PetState.Stretch)));
        actionMenu.Items.Add(MakeWpfItem("歪头好奇", (_, _) => DemoAction(PetState.Curious)));
        actionMenu.Items.Add(MakeWpfItem("挥手打招呼", (_, _) => DemoAction(PetState.Wave)));
        actionMenu.Items.Add(MakeWpfItem("元气冲刺跑", (_, _) => DemoAction(PetState.Run)));
        actionMenu.Items.Add(MakeWpfItem("摔倒揉脑袋", (_, _) => DemoAction(PetState.Trip)));
        actionMenu.Items.Add(MakeWpfItem("开心转圈舞", (_, _) => DemoAction(PetState.Dance)));
        actionMenu.Items.Add(MakeWpfItem("叉腰鼓嘴傲娇", (_, _) => DemoAction(PetState.Pout)));
        actionMenu.Items.Add(MakeWpfItem("哄猫猫睡觉 🌙", (_, _) => PutToSleep()));
        menu.Items.Add(actionMenu);

        var dockMenu = new MenuItem { Header = "贴边探头" };
        dockMenu.Items.Add(MakeWpfItem("贴到左边缘探头", (_, _) => DockToEdge(DockEdge.Left)));
        dockMenu.Items.Add(MakeWpfItem("贴到右边缘探头", (_, _) => DockToEdge(DockEdge.Right)));
        dockMenu.Items.Add(MakeWpfItem("回到右下角桌面", (_, _) => SnapToBottomRight()));
        menu.Items.Add(dockMenu);

        _wpfEdgePeekItem = new MenuItem { Header = "自动吸附边缘探头", IsCheckable = true, IsChecked = _settings.EdgePeekEnabled };
        _wpfEdgePeekItem.Click += (_, _) => ToggleEdgePeekEnabled();
        menu.Items.Add(_wpfEdgePeekItem);

        _wpfAutoWalkItem = new MenuItem { Header = "自主散步与小动作", IsCheckable = true, IsChecked = _settings.AutoWalk };
        _wpfAutoWalkItem.Click += (_, _) => ToggleAutoWalk();
        menu.Items.Add(_wpfAutoWalkItem);

        var sizeMenu = new MenuItem { Header = "体型大小" };
        sizeMenu.Items.Add(MakeWpfItem("迷你 (60%)", (_, _) => ApplySizePreset(0)));
        sizeMenu.Items.Add(MakeWpfItem("标准 (100% · 默认)", (_, _) => ApplySizePreset(1)));
        sizeMenu.Items.Add(MakeWpfItem("大号 (130%)", (_, _) => ApplySizePreset(2)));
        sizeMenu.Items.Add(new Separator());
        sizeMenu.Items.Add(MakeWpfItem("自由调整 (30% ~ 150%)...", (_, _) => OpenSettingsWindow()));
        menu.Items.Add(sizeMenu);

        _wpfTopmostItem = new MenuItem { Header = "总是置顶", IsCheckable = true, IsChecked = _settings.Topmost };
        _wpfTopmostItem.Click += (_, _) => ToggleTopmost();
        menu.Items.Add(_wpfTopmostItem);

        _wpfAutoChatItem = new MenuItem { Header = "自动撒娇气泡", IsCheckable = true, IsChecked = _settings.AutoChatter };
        _wpfAutoChatItem.Click += (_, _) => ToggleAutoChatter();
        menu.Items.Add(_wpfAutoChatItem);

        _wpfSoundItem = new MenuItem { Header = "开启互动音效", IsCheckable = true, IsChecked = _settings.SoundEnabled };
        _wpfSoundItem.Click += (_, _) => ToggleSoundEnabled();
        menu.Items.Add(_wpfSoundItem);

        var volMenu = new MenuItem { Header = "音效音量" };
        volMenu.Items.Add(MakeWpfItem("静音 (0%)", (_, _) => SetSoundVolume(0.0)));
        volMenu.Items.Add(MakeWpfItem("轻声 (35%)", (_, _) => SetSoundVolume(0.35)));
        volMenu.Items.Add(MakeWpfItem("适中 (75%)", (_, _) => SetSoundVolume(0.75)));
        volMenu.Items.Add(MakeWpfItem("响亮 (100%)", (_, _) => SetSoundVolume(1.0)));
        volMenu.Items.Add(new Separator());
        volMenu.Items.Add(MakeWpfItem("自由调整 (0 ~ 100)...", (_, _) => OpenSettingsWindow()));
        menu.Items.Add(volMenu);

        _wpfToggleVisItem = MakeWpfItem("隐藏猫猫", (_, _) => ToggleVisibility());
        menu.Items.Add(_wpfToggleVisItem);

        menu.Items.Add(new Separator());
        menu.Items.Add(MakeWpfItem("台词与私人语音工坊 🎵", (_, _) => OpenQuotesEditor()));
        menu.Items.Add(MakeWpfItem($"检查更新 ({UpdateChecker.CurrentVersionText})", (_, _) => _ = CheckForUpdatesAsync(showDialogWhenLatest: true)));
        menu.Items.Add(MakeWpfItem("退出桌宠", (_, _) => ExitApp()));

        _wpfMenu = menu;
    }

    private static MenuItem MakeWpfItem(string header, RoutedEventHandler onClick)
    {
        var item = new MenuItem { Header = header };
        item.Click += onClick;
        return item;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private Drawing.Icon CreateTrayIcon()
    {
        string icoPath = Path.Combine(_baseDir, "Assets", "app.ico");
        if (File.Exists(icoPath))
        {
            try { return new Drawing.Icon(icoPath, 32, 32); } catch { }
        }
        string iconPng = Path.Combine(_baseDir, "Assets", "idle.png");
        if (File.Exists(iconPng))
        {
            using var src = new Drawing.Bitmap(iconPng);
            using var resized = new Drawing.Bitmap(32, 32);
            using (var g = Drawing.Graphics.FromImage(resized))
            {
                g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.Clear(Drawing.Color.Transparent);
                g.DrawImage(src, 0, 0, 32, 32);
            }
            IntPtr hIcon = resized.GetHicon();
            try
            {
                return (Drawing.Icon)Drawing.Icon.FromHandle(hIcon).Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
        return Drawing.SystemIcons.Application;
    }

    private void BuildTrayIcon()
    {
        var trayMenu = new Forms.ContextMenuStrip();
        trayMenu.Items.Add("打开设置面板 (音量 / 体型) ⚙️", null, (_, _) => Dispatcher.Invoke(OpenSettingsWindow));
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("抛一颗小星星 ✨", null, (_, _) => Dispatcher.Invoke(ThrowStarToy));
        trayMenu.Items.Add("投喂星光小鱼干 🐟", null, (_, _) => Dispatcher.Invoke(FeedSnack));
        trayMenu.Items.Add("给猫猫比个心 💖", null, (_, _) => Dispatcher.Invoke(DoWinkKiss));
        trayMenu.Items.Add("听猫猫说句情话 ✨", null, (_, _) => Dispatcher.Invoke(SaySweetQuote));
        trayMenu.Items.Add("摸摸猫猫头 💕", null, (_, _) => Dispatcher.Invoke(PerformHeadPat));
        trayMenu.Items.Add(new Forms.ToolStripSeparator());

        var actionItem = new Forms.ToolStripMenuItem("动作展示");
        actionItem.DropDownItems.Add("元气待机", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Idle)));
        actionItem.DropDownItems.Add("开心跳跃", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Happy)));
        actionItem.DropDownItems.Add("害羞脸红", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Shy)));
        actionItem.DropDownItems.Add("Wink 比心", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Wink)));
        actionItem.DropDownItems.Add("啃小鱼干", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Eat)));
        actionItem.DropDownItems.Add("伸懒腰", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Stretch)));
        actionItem.DropDownItems.Add("歪头好奇", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Curious)));
        actionItem.DropDownItems.Add("挥手打招呼", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Wave)));
        actionItem.DropDownItems.Add("元气冲刺跑", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Run)));
        actionItem.DropDownItems.Add("摔倒揉脑袋", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Trip)));
        actionItem.DropDownItems.Add("开心转圈舞", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Dance)));
        actionItem.DropDownItems.Add("叉腰鼓嘴傲娇", null, (_, _) => Dispatcher.Invoke(() => DemoAction(PetState.Pout)));
        actionItem.DropDownItems.Add("哄猫猫睡觉 🌙", null, (_, _) => Dispatcher.Invoke(PutToSleep));
        trayMenu.Items.Add(actionItem);

        var dockItem = new Forms.ToolStripMenuItem("贴边探头");
        dockItem.DropDownItems.Add("贴到左边缘探头", null, (_, _) => Dispatcher.Invoke(() => DockToEdge(DockEdge.Left)));
        dockItem.DropDownItems.Add("贴到右边缘探头", null, (_, _) => Dispatcher.Invoke(() => DockToEdge(DockEdge.Right)));
        dockItem.DropDownItems.Add("回到右下角桌面", null, (_, _) => Dispatcher.Invoke(SnapToBottomRight));
        trayMenu.Items.Add(dockItem);

        _trayEdgePeekItem = new Forms.ToolStripMenuItem("自动吸附边缘探头") { Checked = _settings.EdgePeekEnabled };
        _trayEdgePeekItem.Click += (_, _) => Dispatcher.Invoke(ToggleEdgePeekEnabled);
        trayMenu.Items.Add(_trayEdgePeekItem);

        _trayAutoWalkItem = new Forms.ToolStripMenuItem("自主散步与小动作") { Checked = _settings.AutoWalk };
        _trayAutoWalkItem.Click += (_, _) => Dispatcher.Invoke(ToggleAutoWalk);
        trayMenu.Items.Add(_trayAutoWalkItem);

        var sizeItem = new Forms.ToolStripMenuItem("体型大小");
        sizeItem.DropDownItems.Add("迷你 (60%)", null, (_, _) => Dispatcher.Invoke(() => ApplySizePreset(0)));
        sizeItem.DropDownItems.Add("标准 (100% · 默认)", null, (_, _) => Dispatcher.Invoke(() => ApplySizePreset(1)));
        sizeItem.DropDownItems.Add("大号 (130%)", null, (_, _) => Dispatcher.Invoke(() => ApplySizePreset(2)));
        sizeItem.DropDownItems.Add(new Forms.ToolStripSeparator());
        sizeItem.DropDownItems.Add("自由调整 (30% ~ 150%)...", null, (_, _) => Dispatcher.Invoke(OpenSettingsWindow));
        trayMenu.Items.Add(sizeItem);

        _trayTopmostItem = new Forms.ToolStripMenuItem("总是置顶") { Checked = _settings.Topmost };
        _trayTopmostItem.Click += (_, _) => Dispatcher.Invoke(ToggleTopmost);
        trayMenu.Items.Add(_trayTopmostItem);

        _trayAutoChatItem = new Forms.ToolStripMenuItem("自动撒娇气泡") { Checked = _settings.AutoChatter };
        _trayAutoChatItem.Click += (_, _) => Dispatcher.Invoke(ToggleAutoChatter);
        trayMenu.Items.Add(_trayAutoChatItem);

        _traySoundItem = new Forms.ToolStripMenuItem("开启互动音效") { Checked = _settings.SoundEnabled };
        _traySoundItem.Click += (_, _) => Dispatcher.Invoke(ToggleSoundEnabled);
        trayMenu.Items.Add(_traySoundItem);

        var trayVolItem = new Forms.ToolStripMenuItem("音效音量");
        trayVolItem.DropDownItems.Add("静音 (0%)", null, (_, _) => Dispatcher.Invoke(() => SetSoundVolume(0.0)));
        trayVolItem.DropDownItems.Add("轻声 (35%)", null, (_, _) => Dispatcher.Invoke(() => SetSoundVolume(0.35)));
        trayVolItem.DropDownItems.Add("适中 (75%)", null, (_, _) => Dispatcher.Invoke(() => SetSoundVolume(0.75)));
        trayVolItem.DropDownItems.Add("响亮 (100%)", null, (_, _) => Dispatcher.Invoke(() => SetSoundVolume(1.0)));
        trayVolItem.DropDownItems.Add(new Forms.ToolStripSeparator());
        trayVolItem.DropDownItems.Add("自由调整 (0 ~ 100)...", null, (_, _) => Dispatcher.Invoke(OpenSettingsWindow));
        trayMenu.Items.Add(trayVolItem);

        _trayToggleVisItem = new Forms.ToolStripMenuItem("隐藏猫猫");
        _trayToggleVisItem.Click += (_, _) => Dispatcher.Invoke(ToggleVisibility);
        trayMenu.Items.Add(_trayToggleVisItem);

        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("台词与私人语音工坊 🎵", null, (_, _) => Dispatcher.Invoke(OpenQuotesEditor));
        trayMenu.Items.Add($"检查更新 ({UpdateChecker.CurrentVersionText})", null, (_, _) => Dispatcher.Invoke(() => _ = CheckForUpdatesAsync(showDialogWhenLatest: true)));
        trayMenu.Items.Add("退出桌宠", null, (_, _) => Dispatcher.Invoke(ExitApp));

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "星夜猫耳桌宠",
            Icon = CreateTrayIcon(),
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() =>
        {
            if (!IsVisible) Show();
            Activate();
            SaySweetQuote();
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        _careTimer.Stop();
        _starToyWindow?.Close();
        _starToyWindow = null;
        _quotesWindow?.Close();
        _quotesWindow = null;
        _settingsWindow?.Close();
        _settingsWindow = null;
        _sound.Dispose();
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        base.OnClosed(e);
    }
}
