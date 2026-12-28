using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public static class AppServices
{
    public const string AppTitle = "终末地工业半自动集成系统";
    public const string GitHubName = "xiaoxi991";
    public const string GitHubIssuesUrl = "https://github.com/xiaoxi991/banzidongjichengxitong/issues";

    // 便携数据目录：随软件目录保存，避免部分机器对 LocalAppData 的额外写入限制。
    public static string DataDir => Path.Combine(AppContext.BaseDirectory, "Data");
    public static string LogsDir => Path.Combine(DataDir, "logs");
    public static string OfflineTestsDir => Path.Combine(DataDir, "OfflineTests");
    public static string BackupsDir => Path.Combine(DataDir, "Backups");
    public static string StagingDir => Path.Combine(DataDir, "Staging");
    public static string SettingsPath => Path.Combine(DataDir, "settings.json");
    public static string ImportsPath => Path.Combine(DataDir, "imports.json");
    public static string AppLogPath => Path.Combine(LogsDir, $"app-{DateTime.Now:yyyyMMdd}.log");

    public static AppSettings Settings { get; private set; } = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static void Initialize()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(OfflineTestsDir);
        Directory.CreateDirectory(BackupsDir);
        Directory.CreateDirectory(StagingDir);
        LoadSettings();
        AppLogger.Info("终末地工业半自动集成系统启动 · 7777 端点待扫描");
    }

    public static void LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                Settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
            else
                Settings = new AppSettings();
        }
        catch
        {
            Settings = new AppSettings();
        }
    }

    public static void SaveSettings()
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, JsonOptions), new UTF8Encoding(false));
        AppLogger.Info($"设置已保存 · LabAPI={Settings.LabApiRoot} · 端口={Settings.Port}");
    }

    public static string PluginDir => Settings.PluginDir;
    public static string ConfigDir => Settings.ConfigDir;
    public static string ManagedDir => Settings.ManagedDir;
    public static bool IsServerRunning()
    {
        try
        {
            string root = Path.GetFullPath(Settings.ServerRoot).TrimEnd('\\') + "\\";
            foreach (string name in new[] { "SCPSL", "LocalAdmin" })
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        string? path = p.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path) &&
                            Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Restarts the dedicated server using the configured Windows scheduled task.
    /// Only processes under the configured ServerRoot are terminated.
    /// </summary>
    public static async Task<string> RestartServerAsync()
    {
        AppLogger.Info("收到重启服务器请求");
        return await Task.Run(() =>
        {
            try
            {
                string root = Path.GetFullPath(Settings.ServerRoot).TrimEnd('\\') + "\\";
                foreach (string name in new[] { "SCPSL", "LocalAdmin" })
                {
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        bool ours = false;
                        try { ours = p.MainModule?.FileName?.StartsWith(root, StringComparison.OrdinalIgnoreCase) == true; }
                        catch { }
                        if (ours)
                        {
                            try { p.Kill(entireProcessTree: true); } catch { }
                        }
                        p.Dispose();
                    }
                }

                Thread.Sleep(6000);
                string task = Settings.RestartTaskName;
                if (string.IsNullOrWhiteSpace(task))
                    return "没有配置服务器重启计划任务，未重启。";
                var psi = new ProcessStartInfo("schtasks.exe")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("/run");
                psi.ArgumentList.Add("/tn");
                psi.ArgumentList.Add(task);
                using var proc = Process.Start(psi);
                string output = proc?.StandardOutput.ReadToEnd() ?? "";
                string err = proc?.StandardError.ReadToEnd() ?? "";
                proc?.WaitForExit(5000);
                if (proc == null || proc.ExitCode != 0)
                {
                    AppLogger.Error("重启任务失败: " + err + " " + output);
                    return "重启任务失败：" + (string.IsNullOrWhiteSpace(err) ? output.Trim() : err.Trim());
                }
                AppLogger.Info("已发送服务器重启任务: " + task);
                return "已发送重启任务。服务器通常需要约 2 分钟启动，请稍后刷新。";
            }
            catch (Exception ex)
            {
                AppLogger.Error("重启服务器出错: " + ex.Message);
                return "重启服务器失败：" + ex.Message;
            }
        });
    }
}
