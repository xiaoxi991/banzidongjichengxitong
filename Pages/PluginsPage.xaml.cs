using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class PluginsPage : UserControl, IRefreshablePage
{
    public Action<List<PluginInfo>>? TestRequested { get; set; }
    private List<PluginInfo> _all = new();
    private int _filter; // 0 all, 1 enabled, 2 disabled
    private bool _loading;

    public PluginsPage()
    {
        _loading = true; // XAML sets FilterAll.IsChecked=true before all named fields exist.
        InitializeComponent();
        _loading = false;
        Loaded += (_, _) => RefreshData();
    }

    public void RefreshData(object? argument = null)
    {
        try
        {
            var scan = PluginService.Scan();
            _all = scan.Plugins;
            SummaryText.Text = $"{_all.Count} 个插件 · {_all.Count(p => p.IsEnabled)} 启用 / {_all.Count(p => !p.IsEnabled)} 停用";
            DependencyHintText.Text = $"另有 {scan.DependencyCount} 个依赖组件未列入管理列表";
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLogger.Error("扫描插件失败: " + ex.Message);
            MessageBox.Show("扫描插件失败：" + ex.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ApplyFilter()
    {
        string search = SearchBox.Text?.Trim() ?? "";
        IEnumerable<PluginInfo> query = _all;
        if (!string.IsNullOrEmpty(search))
            query = query.Where(p => p.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)
                                     || p.FileName.Contains(search, StringComparison.OrdinalIgnoreCase)
                                     || p.ConfigName.Contains(search, StringComparison.OrdinalIgnoreCase));
        if (_filter == 1) query = query.Where(p => p.IsEnabled);
        if (_filter == 2) query = query.Where(p => !p.IsEnabled);
        PluginGrid.ItemsSource = query.ToList();
    }

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not ToggleButton tb) return;
        _loading = true;
        FilterAll.IsChecked = ReferenceEquals(tb, FilterAll);
        FilterEnabled.IsChecked = ReferenceEquals(tb, FilterEnabled);
        FilterDisabled.IsChecked = ReferenceEquals(tb, FilterDisabled);
        _filter = ReferenceEquals(tb, FilterEnabled) ? 1 : ReferenceEquals(tb, FilterDisabled) ? 2 : 0;
        _loading = false;
        ApplyFilter();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private void Rescan_Click(object sender, RoutedEventArgs e)
    {
        AppLogger.Info("手动重新扫描插件目录");
        RefreshData();
    }

    private void TogglePlugin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PluginInfo item }) return;
        bool newState = !item.IsEnabled;
        string action = newState ? "启用" : "停用";
        string extra = item.HasProperties
            ? "会修改它的 LabAPI properties.yml 里的 is_enabled。"
            : "该插件没有匹配到 properties.yml，会通过改文件名（.dll ↔ .dll.disabled）来开关。";
        var answer = MessageBox.Show(
            $"确定要{action}「{item.DisplayName}」吗？\n\n{extra}\n\n修改后需要重启服务器才会生效。",
            "确认" + action + "插件", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        var result = PluginService.SetEnabled(item, newState);
        if (result.Success)
            MessageBox.Show(result.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(result.Message, "操作失败", MessageBoxButton.OK, MessageBoxImage.Error);
        RefreshData();
    }

    private void OfflineSingle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PluginInfo item })
            TestRequested?.Invoke(new List<PluginInfo> { item });
    }

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "重启服务器会立刻断开当前所有玩家，并结束服务器目录下的 SCPSL / LocalAdmin 进程，\n" +
            $"然后运行 Windows 计划任务「{AppServices.Settings.RestartTaskName}」。\n\n" +
            "服务器通常需要约 2 分钟恢复。确定现在重启吗？",
            "确认重启服务器", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        RestartButton.IsEnabled = false;
        RestartButton.Content = "正在重启…";
        string msg = await AppServices.RestartServerAsync();
        RestartButton.IsEnabled = true;
        RestartButton.Content = "重启服务器";
        MessageBox.Show(msg, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information);
        RefreshData();
    }
}
