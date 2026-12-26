using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace StarlitNekoPet;

public partial class SettingsWindow : Window
{
    private readonly MainWindow _owner;
    private bool _isSyncing;
    private double _lastNonZeroVolumePercent = 75;
    private long _lastPreviewChimeMs;
    private int _selectedBreakMinutes = 45;
    private double _lastAffectionProgress;

    public SettingsWindow(MainWindow owner)
    {
        _owner = owner;
        _isSyncing = true;
        try
        {
            InitializeComponent();
        }
        finally
        {
            _isSyncing = false;
        }
        RefreshFromOwner();
    }

    public void RefreshFromOwner()
    {
        if (_isSyncing) return;
        _isSyncing = true;
        try
        {
            var s = _owner.CurrentSettings;
            VersionBadgeText.Text = UpdateChecker.CurrentVersionText;

            // Affection bond card
            var aff = _owner.GetAffectionStatus();
            AffectionTitleText.Text = $"Lv.{aff.Level} · {aff.Title}";
            AffectionProgressText.Text = aff.NextTierMin.HasValue
                ? $"{aff.Points} / {aff.NextTierMin.Value}"
                : $"{aff.Points} (MAX)";
            AffectionStatsText.Text = $"🐟 投喂 {aff.SnacksFed} 次 · ✨ 抓星星 {aff.StarsCaught} 次";
            if (aff.IsMaxLevel)
                AffectionDailyText.Text = "✦ 已达成永恒满羁绊，每天都会一直宠着你～";
            else if (aff.DailyGained >= aff.DailyCap)
                AffectionDailyText.Text = $"✦ 今日心动已满 (+{aff.DailyGained} / {aff.DailyCap}) · 明天继续攒星光哦";
            else
                AffectionDailyText.Text = $"今日心动 +{aff.DailyGained} / {aff.DailyCap}（每天零点重置）";
            _lastAffectionProgress = aff.Progress;
            UpdateAffectionBarWidth();

            if (aff.Multiplier > 1.01)
            {
                MultiplierBadge.Visibility = Visibility.Visible;
                string multText = Math.Abs(aff.Multiplier - Math.Round(aff.Multiplier)) < 0.01
                    ? $"{Math.Round(aff.Multiplier):0}x"
                    : $"{aff.Multiplier:0.#}x";
                MultiplierBadgeText.Text = $"✦ 专属 {multText} 心动";
            }
            else
            {
                MultiplierBadge.Visibility = Visibility.Collapsed;
            }

            // Sound settings
            int volPercent = (int)Math.Round(Math.Clamp(s.SoundVolume, 0.0, 1.0) * 100.0);
            if (volPercent > 0)
                _lastNonZeroVolumePercent = volPercent;

            SoundEnabledCheck.IsChecked = s.SoundEnabled && volPercent > 0;
            VolumeSlider.Value = s.SoundEnabled ? volPercent : 0;
            UpdateVolumeLabel(s.SoundEnabled ? volPercent : 0, s.SoundEnabled && volPercent > 0);

            // Size settings
            int sizePercent = _owner.CurrentSizePercent;
            SizeSlider.Value = sizePercent;
            UpdateSizeLabel(sizePercent);

            // Companion & reminder settings
            TopmostCheck.IsChecked = s.Topmost;
            StartupCheck.IsChecked = StartupHelper.IsEnabled();
            EdgePeekCheck.IsChecked = s.EdgePeekEnabled;
            AutoWalkCheck.IsChecked = s.AutoWalk;
            AutoChatterCheck.IsChecked = s.AutoChatter;
            HourlyChimeCheck.IsChecked = s.HourlyChimeEnabled;
            BreakReminderCheck.IsChecked = s.BreakReminderEnabled;

            _selectedBreakMinutes = Math.Clamp(s.BreakReminderMinutes, 15, 180);
            UpdateBreakIntervalButtons();
            UpdateVoiceModeButtons();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void UpdateAffectionBarWidth()
    {
        if (AffectionProgressTrack == null || AffectionProgressBar == null) return;
        double trackW = AffectionProgressTrack.ActualWidth > 0 ? AffectionProgressTrack.ActualWidth : 230;
        AffectionProgressBar.Width = Math.Max(_lastAffectionProgress > 0 ? 8 : 0, trackW * _lastAffectionProgress);
    }

    private void AffectionProgressTrack_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateAffectionBarWidth();
    }

    private void UpdateBreakIntervalButtons()
    {
        Button[] buttons = [Break30Btn, Break45Btn, Break60Btn, Break90Btn];
        foreach (var btn in buttons)
        {
            if (btn == null) continue;
            bool selected = int.TryParse(btn.Tag?.ToString(), out int mins) && mins == _selectedBreakMinutes;
            btn.Background = new SolidColorBrush(selected ? Color.FromRgb(58, 50, 117) : Color.FromRgb(36, 32, 72));
            btn.BorderBrush = new SolidColorBrush(selected ? Color.FromRgb(154, 224, 255) : Color.FromRgb(76, 69, 130));
            btn.Foreground = new SolidColorBrush(selected ? Colors.White : Color.FromRgb(232, 228, 255));
        }
    }

    private void UpdateVoiceModeButtons()
    {
        var mode = _owner.SoundManager.VoiceMode;
        Button[] buttons = [VoiceCustomFirstBtn, VoiceOfficialBtn, VoiceCustomOnlyBtn];
        foreach (var btn in buttons)
        {
            if (btn == null) continue;
            bool selected = int.TryParse(btn.Tag?.ToString(), out int m) && (VoiceSourceMode)m == mode;
            btn.Background = new SolidColorBrush(selected ? Color.FromRgb(58, 50, 117) : Color.FromRgb(36, 32, 72));
            btn.BorderBrush = new SolidColorBrush(selected ? Color.FromRgb(154, 224, 255) : Color.FromRgb(76, 69, 130));
            btn.Foreground = new SolidColorBrush(selected ? Colors.White : Color.FromRgb(232, 228, 255));
        }
    }

    private void VoiceModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int m)) return;
        _owner.SetVoiceMode((VoiceSourceMode)m);
        UpdateVoiceModeButtons();
    }

    private void UpdateVolumeLabel(int percent, bool enabled)
    {
        if (!enabled || percent <= 0)
            VolumeValueText.Text = "已静音 (0%)";
        else
            VolumeValueText.Text = $"{percent}%";
    }

    private void UpdateSizeLabel(int percent)
    {
        int px = (int)Math.Round(MainWindow.BaseSpriteSize * percent / 100.0);
        string tag = percent < 80 ? "迷你" : percent <= 115 ? "标准" : "大号";
        SizeValueText.Text = $"{percent}% · {tag} ({px}px)";
    }

    private void ApplyAllBehavior()
    {
        _owner.ApplyBehaviorSettings(
            topmost: TopmostCheck.IsChecked == true,
            edgePeek: EdgePeekCheck.IsChecked == true,
            autoWalk: AutoWalkCheck.IsChecked == true,
            autoChatter: AutoChatterCheck.IsChecked == true,
            hourlyChime: HourlyChimeCheck.IsChecked == true,
            breakReminder: BreakReminderCheck.IsChecked == true,
            breakMinutes: _selectedBreakMinutes);
    }

    private void SoundEnabledCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        _isSyncing = true;
        try
        {
            bool enabled = SoundEnabledCheck.IsChecked == true;
            if (enabled)
            {
                int restorePct = (int)Math.Round(Math.Clamp(_lastNonZeroVolumePercent, 25, 100));
                if (VolumeSlider.Value <= 0)
                {
                    VolumeSlider.Value = restorePct;
                    _owner.SetSoundVolume(restorePct / 100.0, playPreview: false, save: false);
                }
                _owner.SetSoundEnabled(true, playPreview: true);
                UpdateVolumeLabel((int)Math.Round(VolumeSlider.Value), true);
            }
            else
            {
                if (VolumeSlider.Value > 0)
                    _lastNonZeroVolumePercent = Math.Round(VolumeSlider.Value);
                VolumeSlider.Value = 0;
                _owner.SetSoundEnabled(false, playPreview: false);
                UpdateVolumeLabel(0, false);
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncing || !IsInitialized || VolumeValueText == null || SoundEnabledCheck == null) return;
        _isSyncing = true;
        try
        {
            int pct = (int)Math.Round(e.NewValue);
            if (pct > 0)
                _lastNonZeroVolumePercent = pct;

            bool enabled = pct > 0;
            SoundEnabledCheck.IsChecked = enabled;
            UpdateVolumeLabel(pct, enabled);
            _owner.SetSoundVolume(pct / 100.0, playPreview: false, save: false);
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void CommitVolumeChange()
    {
        if (_isSyncing || !IsInitialized) return;
        _owner.SaveSettingsNow();
        if (_owner.CurrentSettings.SoundEnabled && _owner.CurrentSettings.SoundVolume > 0.001)
        {
            long now = Environment.TickCount64;
            if (now - _lastPreviewChimeMs > 180)
            {
                _lastPreviewChimeMs = now;
                _owner.PlayPreviewChime();
            }
        }
    }

    private void VolumeSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        CommitVolumeChange();
    }

    private void VolumeSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        CommitVolumeChange();
    }

    private void VolumeSlider_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            CommitVolumeChange();
    }

    private void TestSoundButton_Click(object sender, RoutedEventArgs e)
    {
        _isSyncing = true;
        try
        {
            int pct = (int)Math.Round(VolumeSlider.Value);
            if (!_owner.CurrentSettings.SoundEnabled || pct <= 0)
            {
                int restorePct = pct > 0 ? pct : (int)Math.Round(Math.Clamp(_lastNonZeroVolumePercent, 25, 100));
                VolumeSlider.Value = restorePct;
                SoundEnabledCheck.IsChecked = true;
                UpdateVolumeLabel(restorePct, true);
                _owner.SetSoundVolume(restorePct / 100.0, playPreview: false, save: true);
            }
            _owner.PlayPreviewChime();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncing || !IsInitialized || SizeValueText == null) return;
        _isSyncing = true;
        try
        {
            int pct = (int)Math.Round(e.NewValue);
            UpdateSizeLabel(pct);
            _owner.ApplySizePercent(pct, save: false);
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void SizeSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        _owner.SaveSettingsNow();
    }

    private void SizeSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        _owner.SaveSettingsNow();
    }

    private void SizeSlider_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            _owner.SaveSettingsNow();
    }

    private void SizePresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int target))
            return;

        _isSyncing = true;
        try
        {
            SizeSlider.Value = target;
            UpdateSizeLabel(target);
            _owner.ApplySizePercent(target, save: true);
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void StartupCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        bool wantEnable = StartupCheck.IsChecked == true;
        if (!StartupHelper.TrySetEnabled(wantEnable, out string? error))
        {
            _isSyncing = true;
            try
            {
                StartupCheck.IsChecked = !wantEnable;
            }
            finally
            {
                _isSyncing = false;
            }
            MessageBox.Show($"设置开机自启失败：{error}", "星夜猫猫设置", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BehaviorCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        _isSyncing = true;
        try
        {
            ApplyAllBehavior();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void BreakIntervalButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int mins))
            return;

        _isSyncing = true;
        try
        {
            _selectedBreakMinutes = mins;
            UpdateBreakIntervalButtons();
            ApplyAllBehavior();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void ThrowStarButton_Click(object sender, RoutedEventArgs e)
    {
        _owner.ThrowStarToy();
    }

    private void EditQuotesButton_Click(object sender, RoutedEventArgs e)
    {
        _owner.OpenUserQuotesFromSettings();
    }

    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        CheckUpdateButton.Content = "检查中…";
        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(191, 185, 230));
        UpdateStatusText.Text = "正在查询 GitHub 最新版本…";
        try
        {
            var res = await _owner.CheckForUpdatesAsync(showDialogWhenLatest: false);
            if (res.HasUpdate)
            {
                UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(255, 230, 128));
                UpdateStatusText.Text = $"✦ 发现新版本 {res.LatestVersion}（当前 {res.CurrentVersion}）";
            }
            else if (res.Success)
            {
                UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(124, 232, 200));
                UpdateStatusText.Text = $"✦ 已是最新版 {res.CurrentVersion}";
            }
            else
            {
                UpdateStatusText.Foreground = new SolidColorBrush(Color.FromRgb(255, 158, 181));
                UpdateStatusText.Text = $"暂未连上 GitHub：{res.ErrorMessage}";
            }
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
            CheckUpdateButton.Content = "检查更新";
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
