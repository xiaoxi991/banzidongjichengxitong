using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;
using Microsoft.Win32;

namespace EndfieldIndustry.Pages;

public partial class SettingsPage : UserControl, IRefreshablePage
{
    private readonly DispatcherTimer _phoneTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    public SettingsPage()
    {
        InitializeComponent();
        _phoneTimer.Tick += (_, _) => RefreshPhoneCard();
        Loaded += (_, _) => { RefreshData(); _phoneTimer.Start(); };
        Unloaded += (_, _) => _phoneTimer.Stop();
    }

    public void RefreshData(object? argument = null)
    {
        LabApiRootBox.Text = AppServices.Settings.LabApiRoot;
        PortBox.Text = AppServices.Settings.Port.ToString();
        ServerRootBox.Text = AppServices.Settings.ServerRoot;
        RestartTaskBox.Text = AppServices.Settings.RestartTaskName;
        SaveStatusText.Text = "";
        RefreshPhoneCard();
        UpdateChecks();
    }

    private void RefreshPhoneCard()
    {
        if (PhoneBridgeService.IsRunning)
        {
            PhoneBridgeStatusText.Text = "手机桥接：运行中 · 电脑端端口 " + PhoneBridgeService.Port;
            PhoneBridgeAddressText.Text = string.Join("    ", PhoneBridgeService.GetLanUrls());
            PhonePairCodeText.Text = PhoneBridgeService.PairCode;
        }
        else
        {
            PhoneBridgeStatusText.Text = "手机桥接：未运行（检查 Data\\phone_bridge.json 或端口是否被占用）";
            PhoneBridgeAddressText.Text = "—";
            PhonePairCodeText.Text = "------";
        }

        bool online = RemoteTunnelService.IsOnline;
        string status = RemoteTunnelService.StatusText;
        RemoteTunnelStatusText.Text = online
            ? "● 公网连接：在线 · 手机用移动网络 / 其他 Wi-Fi 也能连接"
            : "○ 公网连接：" + status;
        RemoteTunnelStatusText.Foreground = (System.Windows.Media.Brush)FindResource(online ? "Teal" : "Orange");
        string url = RemoteTunnelService.PhoneInputUrl;
        RemoteTunnelUrlBox.Text = online ? url : (string.IsNullOrEmpty(status) ? "正在连接公网中转…" : status);
        string err = RemoteTunnelService.LastError;
        RemoteTunnelHintText.Text =
            "电脑必须保持开机、联网并且终末地工业半自动集成系统后台/窗口开着，公网地址才能使用。这里是临时公网 HTTPS 中转地址，重启软件或连接中断后地址可能会变化；关闭电脑端软件后手机立即连接不上。请只把这个地址和配对码告诉信任的人。手机端「电脑端地址」栏请直接粘贴上面这个带 :443 的完整地址。" +
            (!online && !string.IsNullOrWhiteSpace(err) ? "\n最近提示：" + err : "");
    }

    private void UpdateChecks()
    {
        bool lab = Directory.Exists(AppServices.Settings.LabApiRoot);
        bool plugins = Directory.Exists(AppServices.PluginDir);
        bool configs = Directory.Exists(AppServices.ConfigDir);
        bool managed = File.Exists(AppServices.Settings.ManagedLabApiDll);
        bool remote = File.Exists(AppServices.Settings.RemoteAdminFile);
        bool logs = Directory.Exists(AppServices.Settings.LocalAdminLogDir);
        ChecksText.Text =
            $"{(lab ? "✔" : "✘")} LabAPI 根目录\n" +
            $"{(plugins ? "✔" : "✘")} 插件目录：{AppServices.PluginDir}\n" +
            $"{(configs ? "✔" : "✘")} 配置目录：{AppServices.ConfigDir}\n" +
            $"{(managed ? "✔" : "✘")} Managed / LabAPI.dll（离线测试和编译依赖）\n" +
            $"{(remote ? "✔" : "✘")} 人员文本：{AppServices.Settings.RemoteAdminFile}\n" +
            $"{(logs ? "✔" : "✘")} 服务器日志目录：{AppServices.Settings.LocalAdminLogDir}";
    }

    private void BrowseLabApi_Click(object sender, RoutedEventArgs e) => BrowseInto(LabApiRootBox, "选择 LabAPI 根目录");
    private void BrowseServer_Click(object sender, RoutedEventArgs e) => BrowseInto(ServerRootBox, "选择 SCP:SL 专用服务器根目录");

    private void BrowseInto(TextBox target, string title)
    {
        try
        {
            var dlg = new OpenFolderDialog { Title = title, Multiselect = false };
            string current = target.Text.Trim();
            if (Directory.Exists(current)) dlg.InitialDirectory = current;
            if (dlg.ShowDialog() == true) target.Text = dlg.FolderName;
        }
        catch (Exception ex) { MessageBox.Show("无法打开目录选择框：" + ex.Message, "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PortBox.Text.Trim(), out int port) || port < 1 || port > 65535)
        {
            MessageBox.Show("端口必须是 1–65535 的数字，例如 7777。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        string lab = LabApiRootBox.Text.Trim(), server = ServerRootBox.Text.Trim();
        if (lab.Length == 0 || server.Length == 0)
        {
            MessageBox.Show("LabAPI 根目录和服务器根目录不能为空。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        AppServices.Settings.LabApiRoot = lab;
        AppServices.Settings.Port = port;
        AppServices.Settings.ServerRoot = server;
        AppServices.Settings.RestartTaskName = RestartTaskBox.Text.Trim();
        AppServices.SaveSettings();
        SaveStatusText.Text = $"已保存 · {DateTime.Now:HH:mm:ss} · 请刷新其他页面查看新扫描结果";
        UpdateChecks();
        AppLogger.Info("环境设置已保存");
    }

    private void AutoScan_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var scan = EnvironmentScanner.Scan();
            LabApiRootBox.Text = scan.LabApiRoot;
            PortBox.Text = scan.Port.ToString();
            ServerRootBox.Text = scan.ServerRoot;
            RestartTaskBox.Text = scan.RestartTaskName;
            SaveStatusText.Text = $"自动扫描完成（{scan.ScannedAt:HH:mm:ss}）：已填入扫描结果，请核对后点「保存并重新扫描」。";
            UpdateChecks();
            AppLogger.Info("环境设置：手动触发自动扫描 · AllFound=" + scan.AllFound);
        }
        catch (Exception ex)
        {
            SaveStatusText.Text = "自动扫描失败：" + ex.Message;
            AppLogger.Error("环境设置：自动扫描失败 " + ex.Message);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var defaults = new AppSettings();
        LabApiRootBox.Text = defaults.LabApiRoot;
        PortBox.Text = defaults.Port.ToString();
        ServerRootBox.Text = defaults.ServerRoot;
        RestartTaskBox.Text = defaults.RestartTaskName;
        SaveStatusText.Text = "已填入默认值，点「保存并重新扫描」后生效。";
    }

    private void OpenPluginDir_Click(object sender, RoutedEventArgs e) => OpenDir(AppServices.PluginDir);
    private void OpenDataDir_Click(object sender, RoutedEventArgs e) => OpenDir(AppServices.DataDir);
    private static void OpenDir(string dir)
    {
        try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { dir } }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void OpenWarningFile_Click(object sender, RoutedEventArgs e)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "管理员权限警告.txt");
        if (File.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        else
            MessageBox.Show(AdminService.WarningText, "管理员权限操作警告", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void CopyRemoteUrl_Click(object sender, RoutedEventArgs e)
    {
        string url = RemoteTunnelService.PhoneInputUrl;
        if (string.IsNullOrEmpty(url))
        {
            SaveStatusText.Text = "公网连接还没就绪：" + RemoteTunnelService.StatusText;
            return;
        }
        try
        {
            Clipboard.SetText(url);
            SaveStatusText.Text = "已复制公网手机端地址：" + url + "（粘到手机端「电脑端地址」栏）";
        }
        catch (Exception ex) { MessageBox.Show("复制失败：" + ex.Message, "复制公网地址", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void RestartRemoteTunnel_Click(object sender, RoutedEventArgs e)
    {
        if (!PhoneBridgeService.IsRunning)
        {
            SaveStatusText.Text = "手机桥接未运行，无法建立公网连接。";
            return;
        }
        SaveStatusText.Text = "正在重启公网连接；新地址生成后会自动显示…";
        RemoteTunnelService.Restart();
        RefreshPhoneCard();
    }

}
