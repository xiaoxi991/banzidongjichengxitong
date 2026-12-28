using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class OfflineTestPage : UserControl, IRefreshablePage
{
    public Action? ViewLogsRequested { get; set; }
    private List<PluginInfo> _items = new();
    private OfflineTestReport? _lastReport;
    private bool _running;

    public OfflineTestPage()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshData();
    }

    public void RefreshData(object? argument = null)
    {
        var kept = _items.Where(x => x.IsSelected).Select(x => x.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _items = PluginService.Scan().Plugins;
        foreach (var item in _items) item.IsSelected = kept.Contains(item.FileName);
        PluginChooser.ItemsSource = null;
        PluginChooser.ItemsSource = _items;
        UpdateSelectionSummary();
        if (_lastReport != null)
        {
            ResultSummaryText.Text = "上次结果：" + (_lastReport.FailCount == 0 ? "全部通过" : $"{_lastReport.FailCount} 个失败");
        }
    }

    public void QueueAndRun(List<PluginInfo> items)
    {
        RefreshData();
        var wanted = items.Select(i => i.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _items) item.IsSelected = wanted.Contains(item.FileName);
        RefreshChooserSelection(force: true);
        UpdateSelectionSummary();
        _ = RunSelectedAsync();
    }

    private void RefreshChooserSelection(bool force = false)
    {
        PluginChooser.Items.Refresh();
    }

    private void UpdateSelectionSummary()
    {
        int selected = _items.Count(i => i.IsSelected);
        SelectedCountHeader.Text = selected + " 个插件";
        SelectionHint.Text = selected == 0 ? "请先勾选至少一个插件。" : $"已选 {selected} 个。开始后会复制插件环境并在后台测试。";
    }

    private void PluginCheck_Click(object sender, RoutedEventArgs e) => UpdateSelectionSummary();

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = true;
        RefreshChooserSelection();
        UpdateSelectionSummary();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.IsSelected = false;
        RefreshChooserSelection();
        UpdateSelectionSummary();
    }

    private async void StartTest_Click(object sender, RoutedEventArgs e) => await RunSelectedAsync();

    private async Task RunSelectedAsync()
    {
        if (_running) return;
        var targets = _items.Where(i => i.IsSelected).ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show("请先在左侧勾选要测试的插件。", "离线测试", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _running = true;
        StartButton.IsEnabled = false;
        StartButton.Content = "正在测试…";
        EmptyState.Visibility = Visibility.Collapsed;
        OutcomeGrid.Visibility = Visibility.Collapsed;
        ResultSummaryText.Text = $"正在隔离沙盒中测试 {targets.Count} 个插件…";
        AppLogger.Info($"开始离线测试：{string.Join(", ", targets.Select(t => t.DisplayName))}");
        try
        {
            var report = await OfflineTestService.RunAsync(targets);
            _lastReport = report;
            OutcomeGrid.ItemsSource = report.Outcomes;
            OutcomeGrid.Visibility = Visibility.Visible;
            OutcomeGrid.SelectedIndex = report.Outcomes.Count > 0 ? 0 : -1;
            DetailsDivider.Visibility = Visibility.Visible;
            ResultSummaryText.Text = $"测试完成 · {report.Outcomes.Count} 个插件：{report.PassCount} 通过 / {report.FailCount} 失败 · 共 {report.TotalPassChecks} 通过 / {report.TotalWarnChecks} 警告 / {report.TotalFailChecks} 失败";
            LogPathText.Text = report.LogPath;
            LogPathText.ToolTip = report.LogPath;
            if (OutcomeGrid.SelectedItem is TestOutcome first) ShowChecks(first);
        }
        catch (Exception ex)
        {
            AppLogger.Error("离线测试异常: " + ex);
            MessageBox.Show("离线测试失败：" + ex.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Error);
            ResultSummaryText.Text = "离线测试异常，请查看运行日志。";
        }
        finally
        {
            _running = false;
            StartButton.IsEnabled = true;
            StartButton.Content = "▶  开始离线测试";
        }
    }

    private void OutcomeGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (OutcomeGrid.SelectedItem is TestOutcome outcome) ShowChecks(outcome);
    }

    private void ShowChecks(TestOutcome outcome)
    {
        DetailHeaderText.Text = $"检查明细 · {outcome.PluginName}";
        CheckList.ItemsSource = outcome.Checks;
        CheckList.Visibility = Visibility.Visible;
        if (CheckList.Items.Count > 0) CheckList.ScrollIntoView(CheckList.Items[0]);
    }

    private void ViewLogs_Click(object sender, RoutedEventArgs e) => ViewLogsRequested?.Invoke();

    private void OpenTestDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = _lastReport?.RunDir ?? AppServices.OfflineTestsDir;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { dir } });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开测试目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
