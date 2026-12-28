using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class LogsPage : UserControl, IRefreshablePage
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private List<LogLine> _all = new();
    private int _source; // 0 all, 1 server, 2 offline test, 3 app
    private bool _setting;
    private string _fingerprint = "";
    private string _serverPath = "", _testPath = "";

    public LogsPage()
    {
        _setting = true; // XAML sets SourceAll.IsChecked=true before all named fields exist.
        InitializeComponent();
        _setting = false;
        Loaded += (_, _) => { _timer.Tick += Timer_Tick; _timer.Start(); RefreshData(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public void RefreshData(object? argument = null)
    {
        try
        {
            var bundle = LogService.ReadAll();
            _all = bundle.Lines;
            _serverPath = bundle.LatestServerLog;
            _testPath = bundle.LatestTestLog;
            _fingerprint = Fingerprint();
            AutoRefreshCheck.IsChecked = AppServices.Settings.AutoRefreshLogs;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLogger.Error("读取运行日志失败: " + ex.Message);
            CountText.Text = "读取日志失败：" + ex.Message;
        }
    }

    private string Fingerprint()
    {
        string stamp = "";
        foreach (string p in new[] { _serverPath, _testPath, AppServices.AppLogPath })
        {
            try
            {
                var fi = new FileInfo(p);
                if (fi.Exists) stamp += $"{p}:{fi.Length}:{fi.LastWriteTimeUtc.Ticks};";
            }
            catch { }
        }
        return stamp;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (AutoRefreshCheck.IsChecked != true) return;
        var b = LogService.ReadBundlePathsOnly();
        string newFp = b.fp;
        if (newFp != _fingerprint) RefreshData();
    }

    private void ApplyFilter()
    {
        IEnumerable<LogLine> query = _all;
        if (_source == 1) query = query.Where(l => l.Source == "服务器");
        else if (_source == 2) query = query.Where(l => l.Source == "离线测试");
        else if (_source == 3) query = query.Where(l => l.Source == "软件");
        if (OnlyProblemsCheck.IsChecked == true) query = query.Where(l => l.Severity != LogSeverity.Info);
        var rows = query.ToList();
        LogList.ItemsSource = null;
        LogList.ItemsSource = rows;
        EmptyState.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = $"显示 {rows.Count} 条 / 共读取 {_all.Count} 条";
        ErrorCountText.Text = "错误 " + rows.Count(l => l.Severity == LogSeverity.Error);
        WarnCountText.Text = "警告 " + rows.Count(l => l.Severity == LogSeverity.Warning);
        string path = _source switch { 1 => _serverPath, 2 => _testPath, 3 => AppServices.AppLogPath, _ => _serverPath };
        SourcePathText.Text = string.IsNullOrEmpty(path) ? "未找到日志文件" : path;
        SourcePathText.ToolTip = path;
        if (AutoScrollCheck.IsChecked == true && rows.Count > 0)
            Dispatcher.BeginInvoke(new Action(() => LogList.ScrollIntoView(rows[^1])), DispatcherPriority.Background);
    }

    private void Source_Checked(object sender, RoutedEventArgs e)
    {
        if (_setting || sender is not ToggleButton tb) return;
        _setting = true;
        SourceAll.IsChecked = ReferenceEquals(tb, SourceAll);
        SourceServer.IsChecked = ReferenceEquals(tb, SourceServer);
        SourceTest.IsChecked = ReferenceEquals(tb, SourceTest);
        SourceApp.IsChecked = ReferenceEquals(tb, SourceApp);
        _source = ReferenceEquals(tb, SourceServer) ? 1 : ReferenceEquals(tb, SourceTest) ? 2 : ReferenceEquals(tb, SourceApp) ? 3 : 0;
        _setting = false;
        ApplyFilter();
    }

    private void FilterOption_Click(object sender, RoutedEventArgs e) => ApplyFilter();
    private void AutoRefresh_Click(object sender, RoutedEventArgs e) => AppServices.Settings.AutoRefreshLogs = AutoRefreshCheck.IsChecked == true;
    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshData();

    private void OpenLogDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = _source switch
            {
                2 when !string.IsNullOrEmpty(_testPath) => Path.GetDirectoryName(_testPath)!,
                3 => AppServices.LogsDir,
                _ => !string.IsNullOrEmpty(_serverPath) ? Path.GetDirectoryName(_serverPath)! : AppServices.LogsDir
            };
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { dir } });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开日志目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
