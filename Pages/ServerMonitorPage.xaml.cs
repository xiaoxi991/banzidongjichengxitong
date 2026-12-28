using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class ServerMonitorPage : UserControl, IRefreshablePage
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string _auditSig = "";
    private string _banSig = "";
    private bool _restarting;

    public ServerMonitorPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => { RefreshStatus(); LoadAuditIfChanged(); LoadBansIfChanged(); LoadBackupUi(); };
        Loaded += (_, _) => { RefreshData(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public void RefreshData(object? argument = null)
    {
        RefreshStatus();
        LoadAuditIfChanged(true);
        LoadBansIfChanged(true);
        LoadBackupUi();
    }

    private void RefreshStatus()
    {
        try
        {
            var s = MonitorService.ReadStatus();
            if (s == null)
            {
                PlayerCountText.Text = "—";
                PlayerCountHint.Text = "没有遥测数据 · 需要 EndfieldMonitor 插件 + 重启服务器";
                TpsText.Text = "—";
                LatencyText.Text = "—";
                RoundTimeText.Text = "—";
                RoundStateHint.Text = "等待对局开始";
                SourceStatusText.Text = "遥测：未收到 EndfieldMonitor 数据（" + MonitorService.MonitorDir + "）";
                SourceStatusText.Foreground = (System.Windows.Media.Brush)FindResource("Orange");
                return;
            }
            PlayerCountText.Text = s.PlayerCount.ToString();
            PlayerCountHint.Text = $"最高 {s.MaxPlayers} 人 · 存活 {s.AlivePlayers}";
            TpsText.Text = s.TpsText;
            TpsHint.Text = s.Tps > 0 ? "实时服务器刻率" : "等待服务器数据";
            LatencyText.Text = s.RttMs > 0 ? s.RttText : "—";
            RoundTimeText.Text = s.RoundText;
            RoundStateHint.Text = s.RoundStarted ? (s.RoundInProgress ? "对局进行中" : "对局已开始") : "未开始 · 等待玩家";
            SourceStatusText.Text = (s.IsFresh ? "● 遥测在线 · 更新于 " : "● 遥测数据过期 · 最后更新 ") + s.UpdatedAt;
            SourceStatusText.Foreground = (System.Windows.Media.Brush)FindResource(s.IsFresh ? "Teal" : "Orange");
            try
            {
                RestartHintText.Text = "重启服务器：直接关闭后台 SCPSL / LocalAdmin 进程 → 等待 6 秒 → 自动运行计划任务「" +
                    (string.IsNullOrWhiteSpace(AppServices.Settings.RestartTaskName) ? "未设置" : AppServices.Settings.RestartTaskName) +
                    "」重新启动。在线玩家会被断开。";
            }
            catch { }
        }
        catch (Exception ex) { SourceStatusText.Text = "遥测读取失败: " + ex.Message; }
    }

    private static string Stamp(params string[] paths)
    {
        try { return string.Join("|", paths.Select(p => { var f = new FileInfo(p); return f.Exists ? f.LastWriteTimeUtc.Ticks + ":" + f.Length : "x"; })); }
        catch { return Guid.NewGuid().ToString(); }
    }

    private void LoadAuditIfChanged(bool force = false)
    {
        try
        {
            string sig = Stamp(MonitorService.AuditPath);
            if (!force && sig == _auditSig) return;
            _auditSig = sig;
            var list = MonitorService.ReadAudit(250);
            AuditGrid.ItemsSource = list;
            int spawns = list.Count(a => a.Kind == "spawn");
            AuditSummaryText.Text = list.Count == 0
                ? "暂无管理员操作记录（EndfieldMonitor 会监听服务器 / 远程管理控制台指令；客户端聊天不会记录）"
                : $"共 {list.Count} 条最近记录 · 其中生成/给予类 {spawns} 条 · 管理员控制台指令实时追加";
        }
        catch (Exception ex) { AuditSummaryText.Text = "读取管理员操作记录失败: " + ex.Message; }
    }

    private void LoadBansIfChanged(bool force = false)
    {
        try
        {
            string sig = Stamp(MonitorService.UserIdBansPath, MonitorService.IpBansPath);
            if (!force && sig == _banSig) return;
            _banSig = sig;
            var list = MonitorService.ReadBans();
            BansGrid.ItemsSource = list;
            int active = list.Count(b => !b.Expired), expired = list.Count(b => b.Expired);
            BanSummaryText.Text = list.Count == 0
                ? "当前没有封禁记录（读取 " + MonitorService.UserIdBansPath + " 和 IpBans.txt）"
                : $"共 {list.Count} 条封禁 · 生效中 {active} 条 · 已过期 {expired} 条（选中一条后点下方按钮可手动解除）";
        }
        catch (Exception ex) { BanSummaryText.Text = "读取封禁列表失败: " + ex.Message; }
    }

    private void LoadBackupUi()
    {
        try
        {
            AutoBackupCheck.IsChecked = AppServices.Settings.AutoBackupEnabled;
            if (!BackupHoursBox.IsKeyboardFocusWithin) BackupHoursBox.Text = AppServices.Settings.AutoBackupHours.ToString("0.##");
            var last = AutoBackupService.LastBackupTime();
            var hours = Math.Max(0.25, AppServices.Settings.AutoBackupHours);
            string lastText = last == DateTime.MinValue ? "尚未备份" : last.ToString("yyyy-MM-dd HH:mm:ss");
            string nextText = AppServices.Settings.AutoBackupEnabled
                ? (last == DateTime.MinValue ? "将在软件启动后自动执行首次备份" : "下一次约 " + last.AddHours(hours).ToString("MM-dd HH:mm"))
                : "自动备份已关闭";
            BackupSummaryText.Text = $"上次备份：{lastText}   ·   {nextText}   ·   间隔 {hours:0.##} 小时";
        }
        catch { }
    }

    private void SaveBackup_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(BackupHoursBox.Text.Trim(), out double h) || h < 0.25 || h > 168)
        {
            BackupTipText.Text = "备份间隔请填 0.25–168 小时之间的数字（例如 3）。";
            return;
        }
        AppServices.Settings.AutoBackupEnabled = AutoBackupCheck.IsChecked == true;
        AppServices.Settings.AutoBackupHours = h;
        AppServices.SaveSettings();
        BackupTipText.Text = $"已保存：{(AppServices.Settings.AutoBackupEnabled ? "每 " + h.ToString("0.##") + " 小时自动备份" : "自动备份已关闭")}。";
        LoadBackupUi();
        AutoBackupService.Check();
        LoadBackupUi();
    }

    private async void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        BackupTipText.Text = "正在备份 LabAPI 配置、插件与 SCP 配置到 Data\\Backups\\Auto …";
        string result = await Task.Run(() => AutoBackupService.RunBackup("手动备份"));
        BackupTipText.Text = result;
        LoadBackupUi();
    }

    private void OpenBackups_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(AutoBackupService.AutoDir); Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { AutoBackupService.AutoDir } }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开备份目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void RestartServer_Click(object sender, RoutedEventArgs e)
    {
        if (_restarting) return;
        var confirm = MessageBox.Show(
            "确定要重启服务器吗？\n\n会直接结束后台的 SCPSL / LocalAdmin 进程，等待 6 秒后自动运行计划任务 " +
            (string.IsNullOrWhiteSpace(AppServices.Settings.RestartTaskName) ? "(未设置)" : AppServices.Settings.RestartTaskName) +
            " 重新启动。\n\n在线玩家会被断开，通常约 2 分钟后可重新进入。",
            "重启服务器", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        _restarting = true;
        try
        {
            RestartServerButton.IsEnabled = false;
            RestartServerButton.Content = "重启中…";
            RestartTipText.Text = "正在关闭后台进程，等待 6 秒后自动启动计划任务…";
            string result = await AppServices.RestartServerAsync();
            RestartTipText.Text = result + "（" + DateTime.Now.ToString("HH:mm:ss") + "）";
        }
        catch (Exception ex)
        {
            RestartTipText.Text = "重启失败：" + ex.Message;
            AppLogger.Error("服务器监控页重启失败: " + ex.Message);
        }
        finally
        {
            _restarting = false;
            RestartServerButton.IsEnabled = true;
            RestartServerButton.Content = "重启服务器";
            RefreshStatus();
        }
    }

    private void RefreshBans_Click(object sender, RoutedEventArgs e) => LoadBansIfChanged(true);

    private void OpenBans_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppServices.Settings.ScpConfigDir);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { AppServices.Settings.ScpConfigDir } });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开封禁目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void UnbanSelected_Click(object sender, RoutedEventArgs e)
    {
        if (BansGrid.SelectedItem is not BanEntry b)
        {
            BanTipText.Text = "请先在表格里选中一条封禁记录，再点「手动解除选中的封禁」。";
            return;
        }
        var confirm = MessageBox.Show(
            $"确定要手动解除这条封禁吗？\n\n玩家：{b.OriginalName}\nID：{b.Id}\n原因：{b.Reason}\n封禁人：{b.Issuer}\n解除时间：{b.ExpiresText}",
            "手动解除服务器封禁", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        BanTipText.Text = "正在向服务器提交解除封禁请求…";
        string result = MonitorService.Unban(b);
        BanTipText.Text = result;
        _banSig = "";
        LoadBansIfChanged(true);
    }
}
