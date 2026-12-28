using System.Windows;
using System.Windows.Threading;
using EndfieldIndustry.Services;

namespace EndfieldIndustry;

public partial class App : Application
{
    private const string InstanceMutexName = "Local\\EndfieldIndustry.SingleInstance.7D2C9A4B";
    private const string InstanceActivateEventName = "Local\\EndfieldIndustry.Activate.7D2C9A4B";
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _instanceActivateEvent;
    private bool _ownsInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppServices.Initialize();
        AutoBackupService.Start();
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        if (e.Args.Any(x => x.StartsWith("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            string output = e.Args.FirstOrDefault(x => x.StartsWith("--selftest=", StringComparison.OrdinalIgnoreCase))
                            ?.Substring("--selftest=".Length)
                            ?? Path.Combine(AppServices.DataDir, "selftest.txt");
            try
            {
                SelfTest.Run(output);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(output, "SELFTEST FAILED\n" + ex);
                Shutdown(1);
            }
            return;
        }
        if (e.Args.Any(x => x.StartsWith("--uismoke", StringComparison.OrdinalIgnoreCase)))
        {
            string dir = e.Args.FirstOrDefault(x => x.StartsWith("--uismoke=", StringComparison.OrdinalIgnoreCase))
                         ?.Substring("--uismoke=".Length) ?? Path.Combine(AppServices.DataDir, "uismoke");
            try
            {
                UiSmokeTest.Run(dir);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "uismoke-error.txt"), ex.ToString());
                Shutdown(1);
            }
            return;
        }
        if (e.Args.Any(x => x.StartsWith("--envtest", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                string testPath = e.Args.FirstOrDefault(x => x.StartsWith("--envtest=", StringComparison.OrdinalIgnoreCase))?.Substring("--envtest=".Length)
                                  ?? Path.Combine(AppServices.DataDir, "envtest.txt");
                var scan = EnvironmentScanner.Scan();
                var report = new System.Text.StringBuilder();
                report.AppendLine("time=" + scan.ScannedAt.ToString("yyyy-MM-dd HH:mm:ss"));
                report.AppendLine("LabApiRoot=" + scan.LabApiRoot);
                report.AppendLine("LabApiFound=" + scan.LabApiFound);
                report.AppendLine("ServerRoot=" + scan.ServerRoot);
                report.AppendLine("ServerRootFound=" + scan.ServerRootFound);
                report.AppendLine("ServerRootSource=" + scan.ServerRootSource);
                report.AppendLine("Port=" + scan.Port);
                report.AppendLine("PortFound=" + scan.PortFound);
                report.AppendLine("RestartTaskName=" + scan.RestartTaskName);
                report.AppendLine("RestartTaskFound=" + scan.RestartTaskFound);
                report.AppendLine("RestartTaskSource=" + scan.RestartTaskSource);
                report.AppendLine("PluginDllCount=" + scan.PluginDllCount);
                report.AppendLine("AllFound=" + scan.AllFound);
                report.AppendLine("---- notes ----");
                report.AppendLine(string.Join(Environment.NewLine, scan.Notes));
                File.WriteAllText(testPath, report.ToString(), new System.Text.UTF8Encoding(false));
                Shutdown(0);
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppServices.DataDir, "envtest-error.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        // 禁止以管理员身份打开：本机 Administrator 账户的 Explorer 也是提权令牌，
        // 所以被管理员启动时自动用 Windows 受限令牌（Basic User）重新打开，原进程退出。
        if (PrivilegeGuard.IsRunningAsAdministrator())
        {
            AppLogger.Warn("检测到管理员启动，禁止以管理员身份运行；正在用受限普通权限重新打开软件");
            if (PrivilegeGuard.TryRelaunchWithRestrictedToken(out string guardError))
            {
                Shutdown(0);
                return;
            }
            AppLogger.Error("切换普通权限失败: " + guardError);
            MessageBox.Show("本软件禁止以管理员身份启动，并且切换到普通权限失败。\n\n" + guardError,
                "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(0);
            return;
        }
        AppLogger.Info("权限检查通过：当前不是管理员权限");

        // 单实例：同一时间只允许一个软件窗口；再次双击只把已有窗口叫到前面，然后本进程退出。
        if (!AcquireSingleInstance())
        {
            SignalExistingInstance();
            AppLogger.Info("检测到软件已经在运行，已激活已有窗口并退出本进程");
            Shutdown(0);
            return;
        }

        // 启动手机桥接（局域网直连 + 公网远程）。
        PhoneBridgeService.Start();
        if (PhoneBridgeService.IsRunning) RemoteTunnelService.Start();

        // 第一次启动：先显示使用教程（只显示一次）；随后每次启动都显示使用警告。
        if (!AppServices.Settings.HasSeenTutorial)
        {
            var tutorial = new TutorialWindow();
            tutorial.ShowDialog();
            AppServices.Settings.HasSeenTutorial = true;
            AppServices.SaveSettings();
        }

        var usageWarning = new UsageWarningWindow();
        bool accepted = usageWarning.ShowDialog() == true;
        if (!accepted)
        {
            // 拒绝或直接关闭警告窗口：直接退出软件
            Shutdown(0);
            return;
        }

        var main = new MainWindow();
        MainWindow = main;
        PhoneBridgeService.Start();
        if (PhoneBridgeService.IsRunning) RemoteTunnelService.Start();
        main.Closed += (_, _) => { RemoteTunnelService.Stop(); PhoneBridgeService.Stop(); Shutdown(); };
        main.Show();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try { AppLogger.Error("未处理异常: " + e.Exception); } catch { }
        MessageBox.Show("终末地工业半自动集成系统遇到未处理的错误：\n\n" + e.Exception.Message +
                        "\n\n详细信息已写入运行日志。", "终末地工业半自动集成系统",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private bool AcquireSingleInstance()
    {
        try
        {
            _singleInstanceMutex = new Mutex(true, InstanceMutexName, out bool createdNew);
            if (!createdNew)
            {
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                return false;
            }
            _ownsInstanceMutex = true;
            try
            {
                _instanceActivateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceActivateEventName);
                var listener = new Thread(() =>
                {
                    try
                    {
                        while (_instanceActivateEvent.WaitOne())
                        {
                            try { Dispatcher.BeginInvoke(new Action(BringExistingWindowToFront)); } catch { }
                        }
                    }
                    catch { }
                }) { IsBackground = true, Name = "EndfieldIndustry.ActivateListener" };
                listener.Start();
            }
            catch { }
            return true;
        }
        catch
        {
            return true; // 极少数系统限制 Mutex 时不要阻塞软件正常启动
        }
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(InstanceActivateEventName);
            ev.Set();
        }
        catch { }
    }

    private void BringExistingWindowToFront()
    {
        try
        {
            var w = Windows.OfType<Window>().FirstOrDefault(x => x.IsVisible) ?? MainWindow;
            if (w == null) return;
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            if (!w.IsVisible) w.Show();
            w.Activate();
            w.Topmost = true;
            w.Topmost = false;
            w.Focus();
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        RemoteTunnelService.Stop();
        PhoneBridgeService.Stop();
        try { if (_ownsInstanceMutex) _singleInstanceMutex?.ReleaseMutex(); } catch { }
        try { _singleInstanceMutex?.Dispose(); } catch { }
        try { _instanceActivateEvent?.Dispose(); } catch { }
        _singleInstanceMutex = null;
        _instanceActivateEvent = null;
        base.OnExit(e);
    }
}
