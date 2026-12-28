using System.Diagnostics;
using System.Text.RegularExpressions;

namespace EndfieldIndustry.Services;

/// <summary>
/// 公网手机连接：用本机 ssh 客户端连接 localhost.run 的匿名 SSH 反向隧道，
/// 把本机 PhoneBridgeService (127.0.0.1:17666) 临时映射到公网 HTTPS 地址。
/// 隧道是电脑端软件的子进程/后台任务；软件关闭或电脑休眠后立即失效。
/// </summary>
public static class RemoteTunnelService
{
    private static readonly object Gate = new();
    private static CancellationTokenSource? _cts;
    private static Task? _loopTask;
    private static Process? _ssh;
    private static string _publicUrl = "";
    private static string _status = "未启动";
    private static DateTime _lastChange = DateTime.MinValue;

    public static bool IsOnline { get { lock (Gate) return _publicUrl.Length > 0; } }
    public static string PublicUrl { get { lock (Gate) return _publicUrl; } }
    public static string StatusText { get { lock (Gate) return _publicUrl.Length > 0 ? "公网中转在线" : _status; } }
    public static DateTime LastChange { get { lock (Gate) return _lastChange; } }

    /// <summary>手机端现有地址栏会为没有端口的地址追加 :17666；这里给出带 :443 的写法可直接粘贴。</summary>
    public static string PhoneInputUrl
    {
        get
        {
            string u = PublicUrl;
            if (u.Length == 0) return "";
            try { var uri = new Uri(u); return "https://" + uri.Host + ":443"; } catch { return u; }
        }
    }

    public static string LastError { get; private set; } = "";

    public static void Start()
    {
        lock (Gate)
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _status = "正在连接公网中转…";
            _lastChange = DateTime.Now;
            LastError = "";
            var ct = _cts.Token;
            _loopTask = Task.Run(() => RunLoopAsync(ct));
        }
        AppLogger.Info("手机端公网连接：后台任务已启动，目标 127.0.0.1:" + PhoneBridgeService.Port);
    }

    public static void Restart()
    {
        Stop();
        Start();
    }

    public static void Stop()
    {
        CancellationTokenSource? cts; Process? proc;
        lock (Gate)
        {
            cts = _cts; proc = _ssh; _cts = null; _ssh = null;
            _publicUrl = ""; _status = "未启动"; _lastChange = DateTime.Now;
        }
        try { cts?.Cancel(); } catch { }
        try { if (proc != null && !proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        try { cts?.Dispose(); } catch { }
        try { proc?.Dispose(); } catch { }
    }

    private static void SetStatus(string text, bool online, string url = "")
    {
        lock (Gate)
        {
            _status = text;
            _publicUrl = online ? url : "";
            _lastChange = DateTime.Now;
        }
    }

    private static string StripAnsi(string s)
    {
        try { return Regex.Replace(s, "\u001B\\[[0-9;?]*[ -/]*[@-~]", ""); } catch { return s; }
    }

    private static string? FindSsh()
    {
        var candidates = new List<string>();
        try
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            candidates.Add(Path.Combine(pf, "Git", "usr", "bin", "ssh.exe"));
            candidates.Add(Path.Combine(pf86, "Git", "usr", "bin", "ssh.exe"));
            candidates.Add(Path.Combine(pf, "Git", "bin", "ssh.exe"));
            candidates.Add(Path.Combine(pf86, "Git", "bin", "ssh.exe"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "OpenSSH", "ssh.exe"));
            candidates.Add(Path.Combine(AppContext.BaseDirectory, "tools", "ssh.exe"));
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in path.Split(';'))
            {
                try { if (dir.Trim().Length > 0) candidates.Add(Path.Combine(dir.Trim(), "ssh.exe")); } catch { }
            }
        }
        catch { }
        foreach (string c in candidates)
        {
            try { if (File.Exists(c)) return c; } catch { }
        }
        return null;
    }

    private static async Task RunLoopAsync(CancellationToken ct)
    {
        int attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            attempt++;
            Process? proc = null;
            try
            {
                string? sshPath = FindSsh();
                if (sshPath == null)
                {
                    SetStatus("未找到 ssh.exe：请安装 Git for Windows 后重启软件", false);
                    LastError = "未找到 ssh.exe";
                    await Task.Delay(20000, ct).ConfigureAwait(false);
                    continue;
                }
                if (attempt > 1) SetStatus("正在重新连接公网中转…", false);
                var psi = new ProcessStartInfo(sshPath)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                foreach (string a in new[] { "-o", "StrictHostKeyChecking=no", "-o", "UserKnownHostsFile=/dev/null", "-o", "ServerAliveInterval=30", "-o", "ServerAliveCountMax=3", "-o", "ExitOnForwardFailure=yes", "-o", "ConnectTimeout=15", "-o", "BatchMode=yes", "-R", "80:127.0.0.1:" + PhoneBridgeService.Port, "nokey@localhost.run" })
                    psi.ArgumentList.Add(a);
                proc = Process.Start(psi);
                if (proc == null) throw new InvalidOperationException("无法启动 ssh.exe");
                lock (Gate) _ssh = proc;

                var urlTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnLine(string? line)
                {
                    if (string.IsNullOrEmpty(line)) return;
                    string clean = StripAnsi(line);
                    var m = Regex.Match(clean, "[a-zA-Z0-9-]+\\.(?:app\\.)?lhr\\.life", RegexOptions.IgnoreCase);
                    if (m.Success && !urlTcs.Task.IsCompleted) urlTcs.TrySetResult("https://" + m.Value.ToLowerInvariant());
                    if (clean.Contains("failed", StringComparison.OrdinalIgnoreCase) || clean.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
                    { try { LastError = clean.Length > 300 ? clean[..300] : clean; } catch { } }
                }
                proc.OutputDataReceived += (_, e) => OnLine(e.Data);
                proc.ErrorDataReceived += (_, e) => OnLine(e.Data);
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                using var registration = ct.Register(() => { try { if (!proc.HasExited) proc.Kill(true); } catch { } urlTcs.TrySetCanceled(); });
                Task exitTask = proc.WaitForExitAsync(ct);
                Task timeoutTask = Task.Delay(35000, ct);
                Task first = await Task.WhenAny(urlTcs.Task, exitTask, timeoutTask).ConfigureAwait(false);
                if (first == urlTcs.Task)
                {
                    string url = await urlTcs.Task.ConfigureAwait(false);
                    SetStatus("公网中转在线", true, url);
                    AppLogger.Info("手机端公网连接已建立：" + url + "（手机地址填 " + PhoneInputUrl + "）");
                    await exitTask.ConfigureAwait(false);
                    if (ct.IsCancellationRequested) break;
                    SetStatus("公网中转已断开，正在重连…", false);
                    AppLogger.Warn("手机端公网连接已断开，将自动重连");
                }
                else if (first == timeoutTask)
                {
                    SetStatus("公网连接超时，正在重试…", false);
                    AppLogger.Warn("手机端公网连接超时，将重试");
                    try { if (!proc.HasExited) proc.Kill(true); } catch { }
                }
                else
                {
                    SetStatus("公网连接失败，正在重试…", false);
                    AppLogger.Warn("手机端公网连接失败：" + (LastError.Length > 0 ? LastError : "ssh 隧道进程已退出"));
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                LastError = ex.Message;
                SetStatus("公网连接失败，正在重试…", false);
                AppLogger.Warn("手机端公网连接异常：" + ex.Message);
            }
            finally
            {
                lock (Gate) { if (ReferenceEquals(_ssh, proc)) _ssh = null; }
                try { proc?.Dispose(); } catch { }
            }
            try { await Task.Delay(attempt < 3 ? 2000 : 5000, ct).ConfigureAwait(false); } catch { break; }
        }
    }
}
