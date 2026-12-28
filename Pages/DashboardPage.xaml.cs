using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class DashboardPage : UserControl, IRefreshablePage
{
    public event Action<string>? NavigationRequested;

    public DashboardPage()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshData();
    }

    public void RefreshData(object? argument = null)
    {
        try
        {
            var scan = PluginService.Scan();
            PluginsCountText.Text = scan.Plugins.Count.ToString();
            PluginsCountHint.Text = $"另有 {scan.DependencyCount} 个依赖 / 未识别 DLL";
            EnabledCountText.Text = scan.Plugins.Count(p => p.IsEnabled).ToString();
            DisabledCountText.Text = scan.Plugins.Count(p => !p.IsEnabled).ToString();

            LogBundle logs;
            try { logs = LogService.ReadAll(); } catch { logs = new LogBundle(); }
            int errors = logs.Lines.Count(l => l.Severity == LogSeverity.Error);
            ErrorCountText.Text = errors.ToString();
            ErrorCountHint.Text = errors == 0 ? "当前快照未发现错误" : "已自动标红，请到运行日志查看";

            PluginDirText.Text = AppServices.PluginDir;
            ConfigDirText.Text = AppServices.ConfigDir;
            ServerDirText.Text = AppServices.Settings.ServerRoot;
            PluginDirText.ToolTip = AppServices.PluginDir;
            ConfigDirText.ToolTip = AppServices.ConfigDir;
            ServerDirText.ToolTip = AppServices.Settings.ServerRoot;
            RecentLogs.ItemsSource = logs.Lines.Where(l => l.Source == "软件").TakeLast(5).Reverse().ToList();
        }
        catch (Exception ex)
        {
            AppLogger.Error("总览刷新失败: " + ex.Message);
        }
    }

    private void Rescan_Click(object sender, RoutedEventArgs e) => RefreshData();
    private void QuickPlugins_Click(object sender, RoutedEventArgs e) => NavigationRequested?.Invoke("plugins");
    private void QuickArchive_Click(object sender, RoutedEventArgs e) => NavigationRequested?.Invoke("archive");
    private void QuickTests_Click(object sender, RoutedEventArgs e) => NavigationRequested?.Invoke("tests");
    private void QuickAdmins_Click(object sender, RoutedEventArgs e) => NavigationRequested?.Invoke("admins");
    private void QuickLogs_Click(object sender, RoutedEventArgs e) => NavigationRequested?.Invoke("logs");
    private void QuickSettings_Click(object sender, RoutedEventArgs e) => NavigationRequested?.Invoke("settings");
    private void Tutorial_Click(object sender, RoutedEventArgs e)
    {
        var w = new TutorialWindow { Owner = Window.GetWindow(this) };
        w.ShowDialog();
    }

    private void OpenPluginDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppServices.PluginDir);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { AppServices.PluginDir } });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开插件目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
