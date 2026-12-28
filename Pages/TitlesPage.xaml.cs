using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class TitlesPage : UserControl, IRefreshablePage
{
    private readonly Dictionary<string, Button> _colorButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _styleButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _previewClock = new();
    private readonly TranslateTransform _previewOffset = new();
    private CustomTitlesConfig _config = new();
    private CustomTitleEntry? _selected;
    private string _selectedColor = "pink";
    private string _selectedStyle = "decode";
    private bool _loading;

    public TitlesPage()
    {
        _loading = true;
        InitializeComponent();
        _loading = false;
        PreviewText.RenderTransform = _previewOffset;
        BuildStyleButtons();
        BuildColorPalette();
        _previewTimer.Tick += (_, _) => RenderPreviewFrame();
        Loaded += (_, _) =>
        {
            _previewClock.Restart();
            _previewTimer.Start();
            RefreshData();
        };
        Unloaded += (_, _) => _previewTimer.Stop();
    }

    public void RefreshData(object? argument = null)
    {
        _config = CustomTitleService.Load();
        int selectedIndex = TitlesGrid.SelectedIndex;
        _loading = true;
        TitlesGrid.ItemsSource = null;
        TitlesGrid.ItemsSource = _config.Titles;
        _loading = false;
        RuleCountText.Text = _config.Titles.Count + " 条";
        EmptyHint.Visibility = _config.Titles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshPluginStatus();
        if (_config.Titles.Count > 0)
        {
            TitlesGrid.SelectedIndex = selectedIndex >= 0 && selectedIndex < _config.Titles.Count ? selectedIndex : 0;
            if (TitlesGrid.SelectedItem is CustomTitleEntry e) LoadEditor(e);
        }
        else
        {
            ClearEditor();
        }
    }

    private void RefreshPluginStatus()
    {
        bool installed = CustomTitleService.IsPluginInstalled;
        PluginStatusText.Text = installed ? "运行插件：已安装" : "运行插件：未安装";
        PluginStatusText.Foreground = (Brush)FindResource(installed ? "Green" : "Orange");
        MissingPluginBanner.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        LegacyWarning.Visibility = CustomTitleService.IsLegacyBadgeActive() ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildStyleButtons()
    {
        StylePanel.Children.Clear();
        _styleButtons.Clear();
        for (int i = 0; i < TitleStyleCatalog.All.Length; i++)
        {
            var opt = TitleStyleCatalog.All[i];
            string label = i < TitleStyleCatalog.Styles.Length ? $"{i + 1:00} {opt.Name}" : "原版 · " + opt.Name;
            var b = new Button
            {
                Content = label, Tag = opt.Key, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 5, 5),
                Style = (Style)FindResource("SmallButton"), ToolTip = opt.Description, Cursor = Cursors.Hand,
                FontSize = 10.5, Foreground = (Brush)FindResource("TextMain")
            };
            b.Click += StyleButton_Click;
            _styleButtons[opt.Key] = b;
            StylePanel.Children.Add(b);
        }
    }

    private void StyleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;
        _selectedStyle = key;
        RefreshStyleButtonState();
        UpdatePreview();
    }

    private void RefreshStyleButtonState()
    {
        foreach (var (key, b) in _styleButtons)
        {
            bool isSelected = key.Equals(_selectedStyle, StringComparison.OrdinalIgnoreCase);
            b.BorderBrush = (Brush)FindResource(isSelected ? "Accent" : "Line");
            b.BorderThickness = new Thickness(isSelected ? 1.5 : 1);
        }
        var opt = TitleStyleCatalog.Find(_selectedStyle);
        int idx = Array.IndexOf(TitleStyleCatalog.Styles, opt);
        StyleHintText.Text = (idx >= 0 ? $"{idx + 1:00} " : "原版 · ") + opt.Name + " · " + opt.Description;
    }

    private void BuildColorPalette()
    {
        ColorPanel.Children.Clear();
        _colorButtons.Clear();
        foreach (var opt in CustomTitleService.Palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(opt.Hex);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock
            {
                Text = opt.Label, FontSize = 10.5, Foreground = (Brush)FindResource("TextMain"), VerticalAlignment = VerticalAlignment.Center
            });
            var b = new Button
            {
                Content = content, Tag = opt.Name, Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(0, 0, 5, 5),
                Style = (Style)FindResource("SmallButton"), ToolTip = opt.Name, Cursor = Cursors.Hand
            };
            b.Click += ColorButton_Click;
            _colorButtons[opt.Name] = b;
            ColorPanel.Children.Add(b);
        }
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name }) return;
        _selectedColor = name;
        RefreshColorButtonState();
        UpdatePreview();
    }

    private void RefreshColorButtonState()
    {
        foreach (var (name, b) in _colorButtons)
        {
            b.BorderBrush = (Brush)FindResource(name.Equals(_selectedColor, StringComparison.OrdinalIgnoreCase) ? "Accent" : "Line");
            b.BorderThickness = new Thickness(name.Equals(_selectedColor, StringComparison.OrdinalIgnoreCase) ? 1.5 : 1);
        }
        var opt = CustomTitleService.Palette.FirstOrDefault(x => x.Name.Equals(_selectedColor, StringComparison.OrdinalIgnoreCase));
        ColorPickText.Text = $"当前：{opt?.Label ?? _selectedColor} ({_selectedColor})";
    }

    private void TitlesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (TitlesGrid.SelectedItem is CustomTitleEntry entry) LoadEditor(entry);
    }

    private void UpdateStyleSection()
    {
        StyleSection.Visibility = DynamicCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadEditor(CustomTitleEntry entry)
    {
        _selected = entry;
        _loading = true;
        TargetBox.Text = entry.Target;
        TitleTextBox.Text = entry.Text;
        DynamicCheck.IsChecked = entry.Dynamic;
        ColorfulCheck.IsChecked = entry.Colorful;
        EnabledCheck.IsChecked = entry.Enabled;
        _selectedColor = entry.Color;
        if (!_colorButtons.ContainsKey(_selectedColor)) _selectedColor = "pink";
        _selectedStyle = string.IsNullOrWhiteSpace(entry.Style) ? "decode" : entry.Style.ToLowerInvariant();
        if (!_styleButtons.ContainsKey(_selectedStyle)) _selectedStyle = "decode";
        _loading = false;
        EditModeText.Text = "编辑称号";
        DeleteButton.Visibility = Visibility.Visible;
        RefreshStyleButtonState();
        RefreshColorButtonState();
        UpdateStyleSection();
        UpdatePreview();
    }

    private void ClearEditor()
    {
        _selected = null;
        _loading = true;
        TargetBox.Text = "";
        TitleTextBox.Text = "";
        DynamicCheck.IsChecked = true;
        ColorfulCheck.IsChecked = true;
        EnabledCheck.IsChecked = true;
        _selectedColor = "pink";
        _selectedStyle = "typewriter";
        _loading = false;
        EditModeText.Text = "新建称号";
        DeleteButton.Visibility = Visibility.Collapsed;
        RefreshStyleButtonState();
        RefreshColorButtonState();
        UpdateStyleSection();
        UpdatePreview();
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        TitlesGrid.SelectedItem = null;
        ClearEditor();
        TargetBox.Focus();
        SaveStatusText.Text = "正在新建称号：选好动态风格后点「保存称号」。下面预览会实时播放。";
    }

    private void Option_Click(object sender, RoutedEventArgs e)
    {
        UpdateStyleSection();
        UpdatePreview();
    }

    private void TitleTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loading) UpdatePreview();
    }

    private void UpdatePreview()
    {
        _previewClock.Restart();
        RenderPreviewFrame();
    }

    private void RenderPreviewFrame()
    {
        if (!IsLoaded) return;
        string text = TitleTextBox.Text;
        bool hasText = !string.IsNullOrWhiteSpace(text);
        float t = (float)_previewClock.Elapsed.TotalSeconds;
        bool dynamic = DynamicCheck.IsChecked == true;
        string display = hasText ? text : "称号预览文字";
        if (hasText && dynamic) display = TitleStyleAnimator.Frame(_selectedStyle, text, t);
        if (string.IsNullOrEmpty(display)) display = " ";
        if (PreviewText.Text != display) PreviewText.Text = display;
        PreviewText.FontSize = Math.Clamp(400.0 / Math.Max(1, display.Length), 8.5, 21.0);

        // 彩色动态风格使用原版演示的配色；静态彩色 / 原版解码风使用 20 色板循环。
        string colorName;
        if (ColorfulCheck.IsChecked == true)
        {
            string? styleColor = dynamic && hasText ? TitleStyleAnimator.StyleColor(_selectedStyle, t) : null;
            if (styleColor != null)
            {
                colorName = styleColor;
            }
            else
            {
                double interval = Math.Max(0.1, _config.ColorIntervalMs / 1000.0);
                colorName = CustomTitleService.Palette[((int)(t / interval)) % CustomTitleService.Palette.Length].Name;
            }
        }
        else
        {
            colorName = _selectedColor;
        }
        var opt = CustomTitleService.Palette.FirstOrDefault(x => x.Name.Equals(colorName, StringComparison.OrdinalIgnoreCase)) ?? CustomTitleService.Palette[15];
        PreviewText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(opt.Hex));
        _previewOffset.Y = dynamic && hasText && _selectedStyle == "wave" ? 4.0 * Math.Sin(t * 8.0 + 1.2) : 0.0;
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        SaveStatusText.Text = "";
        RefreshData();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string target = TargetBox.Text.Trim();
        string text = TitleTextBox.Text.Trim();
        if (target.Length == 0) { MessageBox.Show("请输入目标玩家：昵称关键字、完整 UserId 或 *。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (text.Length == 0) { MessageBox.Show("请输入称号文字。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (text.Length > 32) { MessageBox.Show("称号文字最多 32 个字。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var duplicate = _config.Titles.FirstOrDefault(x => !ReferenceEquals(x, _selected) && x.Target.Equals(target, StringComparison.OrdinalIgnoreCase));
        if (duplicate != null)
        {
            MessageBox.Show("这个目标玩家已经有一条称号规则。请先选中它修改，避免同一玩家同时被多条规则改写。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool isNew = _selected == null;
        var entry = _selected ?? new CustomTitleEntry();
        entry.Target = target;
        entry.Text = text;
        entry.Dynamic = DynamicCheck.IsChecked == true;
        entry.Colorful = ColorfulCheck.IsChecked == true;
        entry.Color = _selectedColor;
        entry.Style = _selectedStyle;
        entry.Enabled = EnabledCheck.IsChecked == true;
        if (isNew) _config.Titles.Add(entry);
        try
        {
            CustomTitleService.Save(_config);
        }
        catch (Exception ex)
        {
            MessageBox.Show("保存失败：" + ex.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        AppLogger.Info($"自定义称号保存：目标={entry.Target} 文字={entry.Text} 模式={(entry.Dynamic ? "动态" : "静态")}/{(entry.Colorful ? "彩色" : "单色")} 风格={TitleStyleCatalog.GetName(entry.Style)} 颜色={entry.Color}");
        RuleCountText.Text = _config.Titles.Count + " 条";
        EmptyHint.Visibility = Visibility.Collapsed;
        TitlesGrid.ItemsSource = null;
        TitlesGrid.ItemsSource = _config.Titles;
        TitlesGrid.SelectedItem = entry;
        LoadEditor(entry);
        SaveStatusText.Text = "已保存。运行插件会在约 1 秒内读取新称号；动态风格会实时播放，首次安装插件后请重启服务器。";
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        var entry = _selected;
        var ans = MessageBox.Show($"确定删除「{entry.Text}」（目标：{entry.Target}）的称号吗？\n保存后插件会还原该玩家原来的称号。", "删除称号",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ans != MessageBoxResult.Yes) return;
        _config.Titles.Remove(entry);
        try { CustomTitleService.Save(_config); }
        catch (Exception ex) { MessageBox.Show("删除失败：" + ex.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Error); return; }
        AppLogger.Info("自定义称号删除：目标=" + entry.Target + " 文字=" + entry.Text);
        RefreshData();
        SaveStatusText.Text = "已删除。插件会在约 1 秒内还原该玩家原来的称号。";
    }

    private void InstallPlugin_Click(object sender, RoutedEventArgs e)
    {
        bool changed = CustomTitleService.EnsurePluginInstalled(out string msg);
        MessageBox.Show(msg, "终末地工业半自动集成系统", MessageBoxButton.OK, changed ? MessageBoxImage.Information : MessageBoxImage.None);
        RefreshPluginStatus();
    }

    private void DisableLegacy_Click(object sender, RoutedEventArgs e)
    {
        var item = PluginService.Scan().Plugins.FirstOrDefault(p => p.ConfigName.Equals("DynamicBadge", StringComparison.OrdinalIgnoreCase));
        if (item == null) { MessageBox.Show("没有找到已安装的 DynamicBadge 插件。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (!item.IsEnabled) { RefreshPluginStatus(); return; }
        var ans = MessageBox.Show("停用旧版 DynamicBadge 会改它的 is_enabled，并需要重启服务器。停用后，已经迁移到 CustomTitles 的称号会在新插件加载后生效。\n\n确定停用吗？",
            "停用旧版 DynamicBadge", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ans != MessageBoxResult.Yes) return;
        var res = PluginService.SetEnabled(item, false);
        MessageBox.Show(res.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, res.Success ? MessageBoxImage.Information : MessageBoxImage.Error);
        RefreshPluginStatus();
    }
}
