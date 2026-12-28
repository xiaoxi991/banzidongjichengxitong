using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public sealed class ToggleResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public bool NeedsRestart { get; set; } = true;
}

public static class PluginService
{
    private static string Normalize(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in text.ToLowerInvariant())
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    private static string StripSuffix(string s, string suffix)
        => s.EndsWith(suffix, StringComparison.Ordinal) && s.Length > suffix.Length ? s[..^suffix.Length] : s;

    private static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    private static double NameScore(string dllStem, string configName)
    {
        string a = Normalize(dllStem), b = Normalize(configName);
        if (a.Length == 0 || b.Length == 0) return 0;
        string[] left = { a, StripSuffix(StripSuffix(StripSuffix(a, "labapi"), "host"), "plugin") };
        string[] right = { b, StripSuffix(b, "config") };
        double best = 0;
        foreach (string x0 in left)
        foreach (string y0 in right)
        {
            string x = x0, y = y0;
            if (x == y) return 1.0;
            double ratio = Math.Min(x.Length, y.Length) / (double)Math.Max(x.Length, y.Length);
            if (x.EndsWith(y, StringComparison.Ordinal) || y.EndsWith(x, StringComparison.Ordinal))
                best = Math.Max(best, 0.86 + 0.12 * ratio);
            else if (x.Contains(y, StringComparison.Ordinal) || y.Contains(x, StringComparison.Ordinal))
                best = Math.Max(best, 0.75 + 0.12 * ratio);
            else
            {
                int dist = Levenshtein(x, y);
                best = Math.Max(best, 0.80 * (1.0 - dist / (double)Math.Max(x.Length, y.Length)));
            }
        }
        return best;
    }

    public static PluginScanResult Scan()
    {
        var result = new PluginScanResult();
        if (!Directory.Exists(AppServices.PluginDir)) return result;

        var configFolders = Directory.Exists(AppServices.ConfigDir)
            ? Directory.GetDirectories(AppServices.ConfigDir)
                .Select(d => new { Dir = d, Name = Path.GetFileName(d), Props = Path.Combine(d, "properties.yml") })
                .Where(x => File.Exists(x.Props)).ToList()
            : new();

        var imported = ImportService.GetImportedDllNames();
        var files = Directory.EnumerateFiles(AppServices.PluginDir, "*.dll").ToList();
        files.AddRange(Directory.EnumerateFiles(AppServices.PluginDir, "*.dll.disabled"));
        files = files.OrderBy(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase).ToList();

        foreach (string path in files)
        {
            string fileName = Path.GetFileName(path);
            bool presenceEnabled = !fileName.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
            string normalName = presenceEnabled ? fileName : fileName[..^".disabled".Length];
            string stem = Path.GetFileNameWithoutExtension(normalName);

            // 选择相似度最高且有充分把握的配置目录。
            var best = configFolders.Select(c => new { c.Dir, c.Name, c.Props, Score = NameScore(stem, c.Name) })
                .OrderByDescending(x => x.Score).FirstOrDefault();
            bool hasConfig = best != null && best.Score >= 0.78;

            bool isLabApiPlugin = AssemblyInspector.ReferencesLabApiQuick(path);
            if (!hasConfig && !isLabApiPlugin)
            {
                result.DependencyCount++;
                continue;
            }

            bool isEnabled = presenceEnabled;
            string source = "DLL 文件存在性";
            if (hasConfig)
            {
                bool? flag = ReadEnabledFlag(best!.Props);
                if (flag.HasValue)
                {
                    isEnabled = presenceEnabled && flag.Value;
                    source = flag.Value ? "is_enabled: true" : "is_enabled: false";
                }
            }

            string versionText;
            try
            {
                var an = AssemblyName.GetAssemblyName(path);
                versionText = an.Version?.ToString() ?? "—";
            }
            catch { versionText = "—"; }

            DateTime modified = File.GetLastWriteTime(path);
            var info = new FileInfo(path);
            result.Plugins.Add(new PluginInfo
            {
                DisplayName = hasConfig ? best!.Name : stem,
                FileName = fileName,
                FullPath = path,
                VersionText = versionText,
                SizeText = info.Length >= 1024 * 1024
                    ? (info.Length / 1024.0 / 1024.0).ToString("0.00") + " MB"
                    : (info.Length / 1024.0).ToString("0.0") + " KB",
                UpdatedText = modified.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture),
                ConfigName = hasConfig ? best!.Name : "",
                PropertiesPath = hasConfig ? best!.Props : "",
                KindText = hasConfig ? "插件" : (isLabApiPlugin ? "未加载 · 文件模式" : "依赖组件"),
                ToggleSourceText = source,
                IsPlugin = true,
                IsEnabled = isEnabled,
                StateSource = source,
                IsImportedByApp = imported.Contains(normalName)
            });
        }
        return result;
    }

    public static bool? ReadEnabledFlag(string propertiesPath)
    {
        try
        {
            foreach (var line in File.ReadLines(propertiesPath))
            {
                var m = Regex.Match(line, @"^\s*is_enabled\s*:\s*(true|false)\s*$", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { }
        return null;
    }

    public static ToggleResult SetEnabled(PluginInfo item, bool enabled)
    {
        try
        {
            if (item.HasProperties)
            {
                string text = File.ReadAllText(item.PropertiesPath);
                var regex = new Regex(@"(?m)^(\s*is_enabled\s*:\s*)(true|false)(\s*)$", RegexOptions.IgnoreCase);
                if (!regex.IsMatch(text))
                    return new ToggleResult { Success = false, Message = "没有在 properties.yml 中找到 is_enabled 项。" };

                string backup = Path.Combine(AppServices.BackupsDir, "PluginConfigs",
                    DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "_" + item.ConfigName.Replace(' ', '_') + "_properties.yml");
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                File.Copy(item.PropertiesPath, backup, true);

                text = regex.Replace(text, m => m.Groups[1].Value + (enabled ? "true" : "false"), 1);
                byte[] raw = File.ReadAllBytes(item.PropertiesPath);
                bool bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
                File.WriteAllText(item.PropertiesPath, text, new UTF8Encoding(bom));
                AppLogger.Info($"插件 {(enabled ? "启用" : "停用")}：{item.DisplayName}（is_enabled → {(enabled ? "true" : "false")}）· 需重启生效");
                return new ToggleResult
                {
                    Success = true,
                    Message = $"{item.DisplayName} 已{(enabled ? "启用" : "停用")}。配置已写入 LabAPI 的 properties.yml，重启服务器后生效。",
                    NeedsRestart = true
                };
            }

            if (enabled)
            {
                string target = item.FullPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
                    ? item.FullPath[..^".disabled".Length] : item.FullPath;
                if (File.Exists(target))
                    return new ToggleResult { Success = false, Message = "目标 DLL 已经存在，无法启用。" };
                File.Move(item.FullPath, target);
                AppLogger.Info($"插件启用（文件模式）：{item.DisplayName}");
            }
            else
            {
                string target = item.FullPath + ".disabled";
                if (File.Exists(target))
                    return new ToggleResult { Success = false, Message = "已存在 .disabled 文件，无法停用。" };
                File.Move(item.FullPath, target);
                AppLogger.Info($"插件停用（文件模式）：{item.DisplayName}");
            }
            return new ToggleResult { Success = true, Message = "已保存。重启服务器后生效。", NeedsRestart = true };
        }
        catch (Exception ex)
        {
            AppLogger.Error("切换插件状态失败: " + ex.Message);
            return new ToggleResult { Success = false, Message = "切换失败：" + ex.Message };
        }
    }
}
