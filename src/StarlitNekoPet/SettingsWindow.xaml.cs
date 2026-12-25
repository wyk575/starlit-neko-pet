using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace StarlitNekoPet;

public partial class SettingsWindow : Window
{
    private readonly MainWindow _owner;
    private bool _isSyncing;
    private double _lastNonZeroVolumePercent = 75;
    private long _lastPreviewChimeMs;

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
            int volPercent = (int)Math.Round(Math.Clamp(s.SoundVolume, 0.0, 1.0) * 100.0);
            if (volPercent > 0)
                _lastNonZeroVolumePercent = volPercent;

            SoundEnabledCheck.IsChecked = s.SoundEnabled && volPercent > 0;
            VolumeSlider.Value = s.SoundEnabled ? volPercent : 0;
            UpdateVolumeLabel(s.SoundEnabled ? volPercent : 0, s.SoundEnabled && volPercent > 0);

            int sizePercent = _owner.CurrentSizePercent;
            SizeSlider.Value = sizePercent;
            UpdateSizeLabel(sizePercent);

            TopmostCheck.IsChecked = s.Topmost;
            EdgePeekCheck.IsChecked = s.EdgePeekEnabled;
            AutoWalkCheck.IsChecked = s.AutoWalk;
            AutoChatterCheck.IsChecked = s.AutoChatter;
        }
        finally
        {
            _isSyncing = false;
        }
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

    private void BehaviorCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        _isSyncing = true;
        try
        {
            _owner.ApplyBehaviorSettings(
                topmost: TopmostCheck.IsChecked == true,
                edgePeek: EdgePeekCheck.IsChecked == true,
                autoWalk: AutoWalkCheck.IsChecked == true,
                autoChatter: AutoChatterCheck.IsChecked == true);
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void EditQuotesButton_Click(object sender, RoutedEventArgs e)
    {
        _owner.OpenUserQuotesFromSettings();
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
