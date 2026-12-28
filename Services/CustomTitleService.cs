using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public sealed class TitleColorOption
{
    public string Name { get; set; } = "";
    public string Label { get; set; } = "";
    public string Hex { get; set; } = "";
}

public static class CustomTitleService
{
    public static readonly TitleColorOption[] Palette =
    {
        new() { Name="red", Label="红", Hex="#FF5555" },
        new() { Name="tomato", Label="番茄", Hex="#FF6347" },
        new() { Name="orange", Label="橙", Hex="#FFA500" },
        new() { Name="brown", Label="棕", Hex="#B5651D" },
        new() { Name="pumpkin", Label="南瓜", Hex="#FF8C2B" },
        new() { Name="yellow", Label="黄", Hex="#FFE45C" },
        new() { Name="army_green", Label="军绿", Hex="#758F52" },
        new() { Name="lime", Label="青柠", Hex="#9EF01A" },
        new() { Name="light_green", Label="浅绿", Hex="#7BEA73" },
        new() { Name="green", Label="绿", Hex="#44D17A" },
        new() { Name="mint", Label="薄荷", Hex="#73F2C0" },
        new() { Name="emerald", Label="翡翠", Hex="#2ED9A6" },
        new() { Name="blue_green", Label="蓝绿", Hex="#28B8C7" },
        new() { Name="aqua", Label="水蓝", Hex="#48E3E3" },
        new() { Name="cyan", Label="青", Hex="#55D9F5" },
        new() { Name="pink", Label="粉", Hex="#FF8BCB" },
        new() { Name="magenta", Label="洋红", Hex="#FF5CE1" },
        new() { Name="deep_pink", Label="深粉", Hex="#FF4F9A" },
        new() { Name="crimson", Label="绯红", Hex="#FF5A80" },
        new() { Name="carmine", Label="胭脂红", Hex="#FF4D67" }
    };

    public static string TitlesDir => Path.Combine(AppServices.ConfigDir, "CustomTitles");
    public static string TitlesPath => Path.Combine(TitlesDir, "titles.json");
    public static string PluginPath => Path.Combine(AppServices.PluginDir, "CustomTitles.dll");
    public static string LegacyBadgeProperties => Path.Combine(AppServices.ConfigDir, "DynamicBadge", "properties.yml");

    public static CustomTitlesConfig Load()
    {
        try
        {
            if (File.Exists(TitlesPath))
            {
                var cfg = JsonSerializer.Deserialize<CustomTitlesConfig>(File.ReadAllText(TitlesPath)) ?? new();
                cfg.Titles ??= new List<CustomTitleEntry>();
                if (cfg.ColorIntervalMs < 100) cfg.ColorIntervalMs = 420;
                return cfg;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("读取称号配置失败: " + ex.Message);
        }
        return new CustomTitlesConfig();
    }

    public static void Save(CustomTitlesConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(TitlesDir);
            string tmp = TitlesPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, AppServices.JsonOptions), new UTF8Encoding(false));
            File.Move(tmp, TitlesPath, true);
            AppLogger.Info("自定义称号配置已保存 · 规则数=" + cfg.Titles.Count + "（插件将在约 1 秒内自动读取）");
        }
        catch (Exception ex)
        {
            AppLogger.Error("保存称号配置失败: " + ex.Message);
            throw;
        }
    }

    public static bool IsPluginInstalled => File.Exists(PluginPath);

    public static bool IsLegacyBadgeActive() => PluginService.ReadEnabledFlag(LegacyBadgeProperties) == true;

    /// <summary>Writes the embedded CustomTitles.dll next to LabAPI's other plugins.</summary>
    public static bool EnsurePluginInstalled(out string message)
    {
        try
        {
            Directory.CreateDirectory(AppServices.PluginDir);
            byte[] embedded;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("EndfieldIndustry.CustomTitles.dll"))
            {
                if (stream == null)
                    throw new InvalidOperationException("软件内嵌的 CustomTitles 插件资源缺失。");
                embedded = new byte[stream.Length];
                stream.ReadExactly(embedded);
            }
            string hashNew = Convert.ToHexString(SHA256.HashData(embedded));
            if (File.Exists(PluginPath))
            {
                string hashOld = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(PluginPath)));
                if (hashOld == hashNew)
                {
                    message = "CustomTitles 运行插件已是最新。";
                    return false;
                }
                string backupDir = Path.Combine(AppServices.BackupsDir, "CustomTitles");
                Directory.CreateDirectory(backupDir);
                File.Copy(PluginPath, Path.Combine(backupDir, "CustomTitles_" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".dll"), true);
                File.WriteAllBytes(PluginPath, embedded);
                AppLogger.Warn("已更新 CustomTitles.dll（旧版已备份）· 重启服务器后生效");
                message = "CustomTitles 运行插件已更新。请重启服务器后生效。";
                return true;
            }
            File.WriteAllBytes(PluginPath, embedded);
            AppLogger.Info("已安装内嵌的 CustomTitles.dll · 重启服务器后生效");
            message = "CustomTitles 运行插件已安装。请重启服务器后生效。";
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("安装 CustomTitles 插件失败: " + ex.Message);
            message = "安装失败：" + ex.Message;
            return false;
        }
    }
}
