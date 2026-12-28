using System.IO.Compression;
using System.Text;
using System.Text.Json;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public static class AutoBackupService
{
    private static Timer? _timer;
    private static int _running;
    public static string AutoDir => Path.Combine(AppServices.BackupsDir, "Auto");
    public static string LastPath => Path.Combine(AutoDir, "last_backup.txt");

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(AutoDir);
            _timer?.Dispose();
            _timer = new Timer(_ => Check(), null, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(30));
        }
        catch (Exception ex) { AppLogger.Error("启动自动备份定时器失败: " + ex.Message); }
    }

    public static DateTime LastBackupTime()
    {
        try
        {
            if (File.Exists(LastPath) && DateTime.TryParse(File.ReadAllText(LastPath).Trim(), out var t)) return t;
            var latest = Directory.Exists(AutoDir) ? Directory.GetFiles(AutoDir, "server-backup-*.zip").OrderByDescending(File.GetLastWriteTime).FirstOrDefault() : null;
            return latest != null ? File.GetLastWriteTime(latest) : DateTime.MinValue;
        }
        catch { return DateTime.MinValue; }
    }

    public static void Check()
    {
        try
        {
            if (!AppServices.Settings.AutoBackupEnabled) return;
            double hours = Math.Max(0.25, AppServices.Settings.AutoBackupHours);
            if ((DateTime.Now - LastBackupTime()).TotalHours < hours) return;
            if (Interlocked.Exchange(ref _running, 1) == 1) return;
            try { RunBackup("自动定时备份"); } finally { Interlocked.Exchange(ref _running, 0); }
        }
        catch (Exception ex) { AppLogger.Error("自动备份检查失败: " + ex.Message); }
    }

    private static void CopyDir(string src, string dst)
    {
        if (!Directory.Exists(src)) return;
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src))
        {
            try { File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true); } catch { }
        }
        foreach (var d in Directory.GetDirectories(src))
        {
            try { CopyDir(d, Path.Combine(dst, Path.GetFileName(d))); } catch { }
        }
    }

    public static string RunBackup(string reason)
    {
        try
        {
            Directory.CreateDirectory(AutoDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string stage = Path.Combine(AutoDir, "_stage-" + stamp);
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            Directory.CreateDirectory(stage);
            CopyDir(AppServices.ConfigDir, Path.Combine(stage, "LabAPI_configs"));
            CopyDir(AppServices.PluginDir, Path.Combine(stage, "LabAPI_plugins"));
            CopyDir(AppServices.Settings.ScpConfigDir, Path.Combine(stage, "SCP_config"));
            try { if (File.Exists(AppServices.SettingsPath)) File.Copy(AppServices.SettingsPath, Path.Combine(stage, "settings.json"), true); } catch { }
            var manifest = new { created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), reason, port = AppServices.Settings.Port, labapi = AppServices.Settings.LabApiRoot, server = AppServices.Settings.ServerRoot };
            File.WriteAllText(Path.Combine(stage, "manifest.json"), JsonSerializer.Serialize(manifest, AppServices.JsonOptions), new UTF8Encoding(false));
            string zip = Path.Combine(AutoDir, "server-backup-" + stamp + ".zip");
            if (File.Exists(zip)) File.Delete(zip);
            ZipFile.CreateFromDirectory(stage, zip, CompressionLevel.Optimal, false);
            try { Directory.Delete(stage, true); } catch { }
            File.WriteAllText(LastPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                var old = Directory.GetFiles(AutoDir, "server-backup-*.zip").OrderByDescending(f => f).Skip(12).ToList();
                foreach (var f in old) { try { File.Delete(f); } catch { } }
            }
            catch { }
            AppLogger.Info($"备份完成（{reason}）：{Path.GetFileName(zip)}");
            return "备份完成：" + zip;
        }
        catch (Exception ex)
        {
            AppLogger.Error("备份失败: " + ex.Message);
            return "备份失败：" + ex.Message;
        }
    }
}
