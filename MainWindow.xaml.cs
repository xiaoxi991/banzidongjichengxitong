using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using EndfieldIndustry.Pages;
using EndfieldIndustry.Services;

namespace EndfieldIndustry;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private readonly Dictionary<string, (string Title, string Subtitle)> _headers = new()
    {
        ["dashboard"] = ("总览", "服务器与插件运行概况"),
        ["monitor"] = ("服务器监控", "实时人数 / TPS / 延迟 / 对局时长 · 管理员操作记录 · 自动备份 · 封禁管理"),
        ["plugins"] = ("插件管理", "扫描、查看、启用或停用 LabAPI 插件"),
        ["titles"] = ("自定义称号", "20 款动态风格 + 静态 / 单色 / 彩色称号 · 实时预览，保存后实时生效"),
        ["archive"] = ("插件导入流水线", "固定流程：放入压缩包 → 自动解压 → 离线测试 → 测试通过后自动加入服务器"),
        ["tests"] = ("离线测试", "在隔离沙盒里自动检查插件兼容性，不触碰在线服务器"),
        ["logs"] = ("运行日志", "服务器、离线测试与软件日志 · 报错自动标红并附中文诊断"),
        ["admins"] = ("管理员系统", "读写服务器人员文本，管理 owner / admin 等权限角色"),
        ["settings"] = ("环境设置", "设置 LabAPI、服务器和重启任务路径")
    };
    public string CurrentKey { get; private set; } = "";
    private bool _initialized;
    private bool _navigating;
    internal bool BypassAdminWarningForSmoke { get; set; }
    internal bool BypassEnvironmentScanForSmoke { get; set; }
    private readonly DispatcherTimer _serverTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow()
    {
        InitializeComponent();
        _serverTimer.Tick += (_, _) => RefreshServerStatus();
        IsVisibleChanged += (_, _) => { if (IsVisible) { RefreshServerStatus(); _serverTimer.Start(); } else _serverTimer.Stop(); };
        Closed += (_, _) => _serverTimer.Stop();
        _initialized = true;
        Navigate("dashboard");
    }

    private void RefreshServerStatus()
    {
        bool running = AppServices.IsServerRunning();
        ServerStatusDot.Fill = (Brush)FindResource(running ? "Green" : "Red");
        ServerStatusText.Text = running
            ? $"服务器 {AppServices.Settings.Port} · 运行中"
            : $"服务器 {AppServices.Settings.Port} · 未运行";
        ServerStatusBadge.BorderBrush = (Brush)FindResource(running ? "Green" : "Red");
        ServerStatusBadge.Opacity = 0.9;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!_initialized || _navigating || sender is not ToggleButton button) return;
        if (button.Tag is not string key) return;
        if (CurrentKey == key && _pages.ContainsKey(key)) return;
        Navigate(key);
    }

    public void Navigate(string key, object? argument = null)
    {
        if (_navigating) return;
        if (!_headers.ContainsKey(key)) key = "dashboard";

        // 管理员系统：每次进入前都必须完整阅读警告并单独确认；拒绝/关闭 = 返回总览主页。
        if (key == "admins" && CurrentKey != "admins" && !BypassAdminWarningForSmoke)
        {
            var warning = new AdminWarningWindow { Owner = this };
            bool accepted = warning.ShowDialog() == true && warning.Accepted;
            if (!accepted)
            {
                AppLogger.Info("管理员权限警告未确认，已返回主页面");
                Navigate("dashboard");
                return;
            }
        }

        // 环境设置：首次点击「环境设置」时自动扫描本机环境并强制确认或取消；
        // 取消/关闭只返回原页面，不修改设置，下次点击仍会弹出扫描。
        if (key == "settings" && CurrentKey != "settings" && !AppServices.Settings.EnvironmentSetupConfirmed && !BypassEnvironmentScanForSmoke)
        {
            var scan = EnvironmentScanner.Scan();
            var environmentWindow = new EnvironmentSetupWindow(scan) { Owner = this };
            bool accepted = environmentWindow.ShowDialog() == true;
            if (!accepted)
            {
                AppLogger.Info("环境设置自动扫描：已取消，返回原页面");
                foreach (var b in new[] { NavDashboard, NavMonitor, NavPlugins, NavTitles, NavArchive, NavTests, NavLogs, NavAdmins, NavSettings })
                    b.IsChecked = (b.Tag as string) == CurrentKey;
                return;
            }
        }

        _navigating = true;
        try
        {
            CurrentKey = key;
            foreach (var b in new[] { NavDashboard, NavMonitor, NavPlugins, NavTitles, NavArchive, NavTests, NavLogs, NavAdmins, NavSettings })
                b.IsChecked = (b.Tag as string) == key;

            if (!_pages.TryGetValue(key, out var page))
            {
                page = key switch
                {
                    "dashboard" => new DashboardPage(),
                    "monitor" => new ServerMonitorPage(),
                    "plugins" => new PluginsPage(),
                    "titles" => new TitlesPage(),
                    "archive" => new ArchivePage(),
                    "tests" => new OfflineTestPage(),
                    "logs" => new LogsPage(),
                    "admins" => new AdminsPage(),
                    "settings" => new SettingsPage(),
                    _ => new DashboardPage()
                };
                _pages[key] = page;
                if (page is DashboardPage dash) dash.NavigationRequested += (k) => Navigate(k);
                if (page is ArchivePage archive)
                {
                    archive.Installed = () => Navigate("plugins");
                    archive.TestRequested = RunTests;
                }
                if (page is PluginsPage pluginsPage) pluginsPage.TestRequested = RunTests;
                if (page is OfflineTestPage testsPage) testsPage.ViewLogsRequested = () => Navigate("logs");
            }

            PageTitleText.Text = _headers[key].Title;
            PageSubtitleText.Text = _headers[key].Subtitle;
            PageHost.Content = page;
            if (page is IRefreshablePage refresh) refresh.RefreshData(argument);
            AppLogger.Info("打开页面：" + _headers[key].Title);
            RefreshServerStatus();
        }
        finally
        {
            _navigating = false;
        }
    }

    private void OpenTutorial_Click(object sender, RoutedEventArgs e)
    {
        new TutorialWindow { Owner = this }.ShowDialog();
    }

    private void OpenGitHubIssues_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppServices.GitHubIssuesUrl) { UseShellExecute = true }); }
        catch (Exception ex) { AppLogger.Error("打开 GitHub Issues 失败: " + ex.Message); }
    }

    private void RunTests(List<Models.PluginInfo> items)
    {
        Navigate("tests");
        if (_pages.TryGetValue("tests", out var page) && page is OfflineTestPage tests) tests.QueueAndRun(items);
    }
}

public interface IRefreshablePage
{
    void RefreshData(object? argument = null);
}
