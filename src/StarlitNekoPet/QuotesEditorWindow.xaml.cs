using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace StarlitNekoPet;

public sealed record CategoryRowView(string Key, string Label, string VoiceCategory, string Hint, string Badges);
public sealed record VoiceRowView(string FileName, string FullPath, string Caption, string CaptionDisplay);

public partial class QuotesEditorWindow : Window
{
    private readonly MainWindow _owner;
    private bool _isSyncing;
    private bool _hasUnsavedText;
    private QuoteCategoryInfo _currentCategory = QuoteManager.Categories[0];
    private string? _editingCaptionFileName;

    public QuotesEditorWindow(MainWindow owner)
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
        RefreshAll();
    }

    public void RefreshAll()
    {
        if (_isSyncing) return;
        _isSyncing = true;
        try
        {
            UpdateVoiceModeButtons();
            ReloadCategoryListKeepSelection();
            LoadCurrentCategoryContent();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    public void RefreshVoiceModeOnly()
    {
        if (_isSyncing || !IsInitialized) return;
        UpdateVoiceModeButtons();
    }

    private void UpdateVoiceModeButtons()
    {
        var mode = _owner.SoundManager.VoiceMode;
        Button[] buttons = [ModeCustomFirstBtn, ModeOfficialBtn, ModeCustomOnlyBtn];
        foreach (var btn in buttons)
        {
            if (btn == null) continue;
            bool selected = int.TryParse(btn.Tag?.ToString(), out int m) && (VoiceSourceMode)m == mode;
            btn.Background = new SolidColorBrush(selected ? Color.FromRgb(58, 50, 117) : Color.FromRgb(36, 32, 72));
            btn.BorderBrush = new SolidColorBrush(selected ? Color.FromRgb(154, 224, 255) : Color.FromRgb(76, 69, 130));
            btn.Foreground = new SolidColorBrush(selected ? Colors.White : Color.FromRgb(232, 228, 255));
        }
    }

    private void ReloadCategoryListKeepSelection()
    {
        string targetKey = _currentCategory.Key;
        var rows = QuoteManager.Categories
            .Select(info =>
            {
                bool hasCustomText = _owner.QuoteManager.IsCategoryCustomized(info.Key);
                bool hasCustomVoice = _owner.SoundManager.HasCustomVoices(info.VoiceCategory);
                string badges = (hasCustomText ? "✦" : "") + (hasCustomVoice ? "♪" : "");
                return new CategoryRowView(info.Key, info.Label, info.VoiceCategory, info.Hint, badges);
            })
            .ToList();

        CategoryListBox.ItemsSource = rows;
        int idx = rows.FindIndex(r => r.Key == targetKey);
        CategoryListBox.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private void LoadCurrentCategoryContent()
    {
        CategoryTitleText.Text = _currentCategory.Label;
        CategoryKeyText.Text = _currentCategory.Key;
        CategoryHintText.Text = $"触发时机：{_currentCategory.Hint}";

        var lines = _owner.QuoteManager.GetLinesForEdit(_currentCategory.Key);
        QuotesTextBox.Text = string.Join(Environment.NewLine, lines);
        _hasUnsavedText = false;
        SaveFeedbackText.Text = "";

        CaptionEditBar.Visibility = Visibility.Collapsed;
        _editingCaptionFileName = null;
        LoadCustomVoiceList();
    }

    private void LoadCustomVoiceList()
    {
        var items = _owner.SoundManager.GetCustomVoices(_currentCategory.VoiceCategory);
        VoiceCountText.Text = $"（{items.Count} 条）";
        if (items.Count == 0)
        {
            EmptyVoiceHintText.Visibility = Visibility.Visible;
            VoiceScrollViewer.Visibility = Visibility.Collapsed;
            CustomVoiceItemsControl.ItemsSource = null;
            return;
        }

        EmptyVoiceHintText.Visibility = Visibility.Collapsed;
        VoiceScrollViewer.Visibility = Visibility.Visible;
        CustomVoiceItemsControl.ItemsSource = items
            .Select(v => new VoiceRowView(
                v.FileName,
                v.FullPath,
                v.Caption,
                string.IsNullOrWhiteSpace(v.Caption) ? "未设同步字幕（播放时使用上方台词）" : $"字幕：{v.Caption}"))
            .ToList();
    }

    private void SaveCurrentText(bool showFeedback)
    {
        string[] lines = QuotesTextBox.Text.Replace("\r\n", "\n").Split('\n');
        _owner.QuoteManager.SaveCategoryLines(_currentCategory.Key, lines);
        _hasUnsavedText = false;

        _isSyncing = true;
        try
        {
            ReloadCategoryListKeepSelection();
        }
        finally
        {
            _isSyncing = false;
        }

        if (showFeedback)
        {
            SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(124, 232, 200));
            SaveFeedbackText.Text = "✓ 已保存，立刻生效啦！";
        }
    }

    private void CategoryListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        if (CategoryListBox.SelectedItem is not CategoryRowView row) return;

        if (_hasUnsavedText)
            SaveCurrentText(showFeedback: false);

        var next = QuoteManager.Categories.FirstOrDefault(c => c.Key == row.Key);
        if (next == null) return;

        _isSyncing = true;
        try
        {
            _currentCategory = next;
            LoadCurrentCategoryContent();
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void QuotesTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isSyncing || !IsInitialized) return;
        _hasUnsavedText = true;
        SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(255, 224, 130));
        SaveFeedbackText.Text = "● 有未保存修改";
    }

    private void SaveCategoryButton_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentText(showFeedback: true);
    }

    private void ResetCategoryButton_Click(object sender, RoutedEventArgs e)
    {
        var ans = MessageBox.Show(
            $"确定把「{_currentCategory.Label}」恢复为官方默认台词吗？",
            "星夜台词工坊",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (ans != MessageBoxResult.Yes) return;

        _owner.QuoteManager.ResetCategoryToDefault(_currentCategory.Key);
        _isSyncing = true;
        try
        {
            ReloadCategoryListKeepSelection();
            LoadCurrentCategoryContent();
            SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(154, 224, 255));
            SaveFeedbackText.Text = "✓ 已恢复本分类默认";
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void ResetAllButton_Click(object sender, RoutedEventArgs e)
    {
        var ans = MessageBox.Show(
            "确定把所有分类的台词都恢复为官方默认吗？\n（已导入的私人语音文件不会被删除）",
            "星夜台词工坊",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (ans != MessageBoxResult.Yes) return;

        _owner.QuoteManager.ResetAllToDefault();
        _isSyncing = true;
        try
        {
            ReloadCategoryListKeepSelection();
            LoadCurrentCategoryContent();
            SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(154, 224, 255));
            SaveFeedbackText.Text = "✓ 全部台词已恢复默认";
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void VoiceModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int m)) return;
        _owner.SetVoiceMode((VoiceSourceMode)m);
        UpdateVoiceModeButtons();
    }

    private void ImportVoiceButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = $"为「{_currentCategory.Label}」导入私人语音",
            Filter = "音频文件 (*.wav;*.mp3)|*.wav;*.mp3",
            Multiselect = true
        };
        if (dlg.ShowDialog(this) != true) return;

        int imported = 0;
        string? lastImportedName = null;
        foreach (string path in dlg.FileNames)
        {
            try
            {
                var item = _owner.SoundManager.ImportCustomVoice(_currentCategory.VoiceCategory, path);
                imported++;
                lastImportedName = item.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导入失败：{ex.Message}", "星夜语音工坊", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        if (imported > 0)
        {
            _isSyncing = true;
            try
            {
                ReloadCategoryListKeepSelection();
                LoadCustomVoiceList();
                if (imported == 1 && lastImportedName != null)
                {
                    _editingCaptionFileName = lastImportedName;
                    CaptionEditTextBox.Text = "";
                    CaptionEditBar.Visibility = Visibility.Visible;
                    CaptionEditTextBox.Focus();
                }
                SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(124, 232, 200));
                SaveFeedbackText.Text = $"♪ 已导入 {imported} 条私人语音";
            }
            finally
            {
                _isSyncing = false;
            }
        }
    }

    private void PreviewVoiceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string fullPath) return;
        _owner.SoundManager.PreviewFile(fullPath);
    }

    private void EditVoiceCaptionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string fileName) return;
        var item = _owner.SoundManager.GetCustomVoices(_currentCategory.VoiceCategory)
            .FirstOrDefault(v => string.Equals(v.FileName, fileName, StringComparison.OrdinalIgnoreCase));
        if (item == null) return;

        _editingCaptionFileName = item.FileName;
        CaptionEditTextBox.Text = item.Caption;
        CaptionEditBar.Visibility = Visibility.Visible;
        CaptionEditTextBox.Focus();
        CaptionEditTextBox.SelectAll();
    }

    private void SaveVoiceCaptionButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_editingCaptionFileName)) return;
        _owner.SoundManager.UpdateCustomVoiceCaption(_editingCaptionFileName, CaptionEditTextBox.Text);
        _editingCaptionFileName = null;
        CaptionEditBar.Visibility = Visibility.Collapsed;
        LoadCustomVoiceList();
        SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(124, 232, 200));
        SaveFeedbackText.Text = "✓ 同步字幕已保存";
    }

    private void CancelVoiceCaptionButton_Click(object sender, RoutedEventArgs e)
    {
        _editingCaptionFileName = null;
        CaptionEditBar.Visibility = Visibility.Collapsed;
    }

    private void DeleteVoiceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string fileName) return;
        var ans = MessageBox.Show(
            $"确定删除这条私人语音吗？\n{fileName}",
            "星夜语音工坊",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (ans != MessageBoxResult.Yes) return;

        _owner.SoundManager.DeleteCustomVoice(fileName);
        if (string.Equals(_editingCaptionFileName, fileName, StringComparison.OrdinalIgnoreCase))
        {
            _editingCaptionFileName = null;
            CaptionEditBar.Visibility = Visibility.Collapsed;
        }

        _isSyncing = true;
        try
        {
            ReloadCategoryListKeepSelection();
            LoadCustomVoiceList();
            SaveFeedbackText.Foreground = new SolidColorBrush(Color.FromRgb(154, 224, 255));
            SaveFeedbackText.Text = "已删除该条私人语音";
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
    {
        _owner.OpenUserDataFolder();
    }

    private void OpenRawJsonButton_Click(object sender, RoutedEventArgs e)
    {
        if (_hasUnsavedText) SaveCurrentText(showFeedback: false);
        _owner.OpenRawQuotesInNotepad();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_hasUnsavedText) SaveCurrentText(showFeedback: false);
        Close();
    }
}
