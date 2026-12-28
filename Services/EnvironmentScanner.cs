using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace EndfieldIndustry.Services;

public sealed class EnvironmentScanResult
{
    public string LabApiRoot { get; set; } = "";
    public int Port { get; set; }
    public string ServerRoot { get; set; } = "";
    public string RestartTaskName { get; set; } = "";
    public bool LabApiFound { get; set; }
    public bool ServerRootFound { get; set; }
    public bool PortFound { get; set; }
    public bool RestartTaskFound { get; set; }
    public int PluginDllCount { get; set; }
    public DateTime ScannedAt { get; set; } = DateTime.Now;
    public List<string> Notes { get; set; } = new();
    public string ServerRootSource { get; set; } = "";
    public string RestartTaskSource { get; set; } = "";

    public bool AllFound => LabApiFound && ServerRootFound && PortFound && RestartTaskFound;
    public string Summary => AllFound
        ? "扫描完成：已找到完整的服务器环境，请确认后使用。"
        : "扫描完成：有部分项目未自动识别，仍可确认后到「环境设置」手动补充。";
}

internal sealed class ScannedTask
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string State { get; set; } = "";
    public string Execute { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string WorkingDirectory { get; set; } = "";
    public string ExtraText { get; set; } = "";
    public string SearchText => (Execute + " " + Arguments + " " + WorkingDirectory + " " + ExtraText).ToLowerInvariant();
}

public static class EnvironmentScanner
{
    private static readonly Regex ServerPathRegex = new(@"[A-Za-z]:\\[^\r\n""]*?SCP Secret Laboratory Dedicated Server", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static EnvironmentScanResult Scan()
    {
        var r = new EnvironmentScanResult { ScannedAt = DateTime.Now };
        var notes = r.Notes;
        List<ScannedTask> tasks = new();
        try { tasks = GetScannedTasks(notes); }
        catch (Exception ex) { notes.Add("计划任务扫描失败：" + ex.Message); }

        // ---------- SCP:SL 专用服务器根目录 ----------
        var serverCandidates = new List<(string Path, string Source)>();
        void AddServer(string? path, string source)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = Path.GetFullPath(path.Trim().Trim('"').TrimEnd('\\'));
                if (!IsServerRoot(full)) return;
                if (serverCandidates.Any(c => string.Equals(c.Path, full, StringComparison.OrdinalIgnoreCase))) return;
                serverCandidates.Add((full, source));
                notes.Add("✔ 服务器目录候选：" + full + "（" + source + "）");
            }
            catch { }
        }

        AddServer(AppServices.Settings.ServerRoot, "已保存设置");
        foreach (string pn in new[] { "SCPSL", "LocalAdmin" })
        {
            foreach (var proc in Process.GetProcessesByName(pn))
            {
                try
                {
                    string? file = proc.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(file)) AddServer(Path.GetDirectoryName(file), "运行中的 " + pn + ".exe");
                }
                catch { }
                finally { proc.Dispose(); }
            }
        }

        var steamRoots = new List<string>();
        try
        {
            foreach (string regPath in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
            {
                object? v = Registry.GetValue(regPath, "SteamPath", null) ?? Registry.GetValue(regPath, "InstallPath", null);
                if (v is string s && !string.IsNullOrWhiteSpace(s) && Directory.Exists(s) && !steamRoots.Contains(s, StringComparer.OrdinalIgnoreCase)) steamRoots.Add(s);
            }
            foreach (string sr in steamRoots.ToList())
            {
                try
                {
                    string vdf = Path.Combine(sr, "steamapps", "libraryfolders.vdf");
                    if (!File.Exists(vdf)) continue;
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(lib) && !steamRoots.Contains(lib, StringComparer.OrdinalIgnoreCase)) steamRoots.Add(lib);
                    }
                }
                catch { }
            }
            foreach (string sr in steamRoots)
                AddServer(Path.Combine(sr, "steamapps", "common", "SCP Secret Laboratory Dedicated Server"), "Steam 库");
        }
        catch { }

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady) continue;
                string d = drive.RootDirectory.FullName;
                AddServer(Path.Combine(d, "steamcmd", "steamapps", "common", "SCP Secret Laboratory Dedicated Server"), "磁盘 steamcmd");
                AddServer(Path.Combine(d, "SteamLibrary", "steamapps", "common", "SCP Secret Laboratory Dedicated Server"), "磁盘 SteamLibrary");
                AddServer(Path.Combine(d, "steamapps", "common", "SCP Secret Laboratory Dedicated Server"), "磁盘 steamapps");
            }
        }
        catch { }

        foreach (var t in tasks)
        {
            foreach (Match m in ServerPathRegex.Matches(t.SearchText))
            {
                string raw = m.Value.Trim().TrimEnd('\\');
                AddServer(raw, "计划任务 " + t.Name);
            }
        }

        if (serverCandidates.Count > 0)
        {
            r.ServerRoot = serverCandidates[0].Path;
            r.ServerRootSource = serverCandidates[0].Source;
            r.ServerRootFound = true;
            notes.Add("✔ 已选择服务器目录：" + r.ServerRoot + "（来源：" + r.ServerRootSource + "）");
        }
        else notes.Add("✘ 未找到 SCP:SL 专用服务器根目录");

        // ---------- LabAPI 根目录 ----------
        var labCandidates = new List<string>();
        void AddLab(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { string full = Path.GetFullPath(path.Trim().TrimEnd('\\')); if (Directory.Exists(full) && !labCandidates.Contains(full, StringComparer.OrdinalIgnoreCase)) labCandidates.Add(full); } catch { }
        }
        AddLab(AppServices.Settings.LabApiRoot);
        AddLab(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCP Secret Laboratory", "LabAPI"));
        try
        {
            string parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCP Secret Laboratory");
            if (Directory.Exists(parent))
                foreach (var d in Directory.GetDirectories(parent))
                    if (Path.GetFileName(d).Equals("LabAPI", StringComparison.OrdinalIgnoreCase)) AddLab(d);
        }
        catch { }
        if (labCandidates.Count > 0)
        {
            r.LabApiRoot = labCandidates[0]; r.LabApiFound = true;
            notes.Add("✔ LabAPI 根目录：" + r.LabApiRoot);
        }
        else
        {
            r.LabApiRoot = AppServices.Settings.LabApiRoot;
            notes.Add("✘ 未找到 LabAPI 根目录");
        }

        // ---------- 端口 ----------
        string appDataSl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCP Secret Laboratory");
        string logsBase = Path.Combine(appDataSl, "LocalAdminLogs");
        bool IsPortKnown(int port)
        {
            if (port < 1 || port > 65535) return false;
            try
            {
                return (r.LabApiFound && (Directory.Exists(Path.Combine(r.LabApiRoot, "plugins", port.ToString())) || Directory.Exists(Path.Combine(r.LabApiRoot, "configs", port.ToString()))))
                    || Directory.Exists(Path.Combine(logsBase, port.ToString()));
            }
            catch { return false; }
        }
        int port = AppServices.Settings.Port;
        bool foundPort = IsPortKnown(port);
        if (foundPort) notes.Add("✔ 端口（已保存设置）：" + port);
        else
        {
            int bestPort = 0; DateTime best = DateTime.MinValue;
            try
            {
                if (Directory.Exists(logsBase))
                {
                    foreach (var d in Directory.GetDirectories(logsBase))
                    {
                        if (!int.TryParse(Path.GetFileName(d), out int n)) continue;
                        DateTime t = Directory.GetFiles(d).Select(File.GetLastWriteTime).DefaultIfEmpty(DateTime.MinValue).Max();
                        if (t > best) { best = t; bestPort = n; }
                    }
                }
            }
            catch { }
            if (bestPort == 0)
            {
                try
                {
                    if (r.LabApiFound)
                    {
                        string pd = Path.Combine(r.LabApiRoot, "plugins");
                        if (Directory.Exists(pd))
                        {
                            foreach (var d in Directory.GetDirectories(pd))
                            {
                                if (!int.TryParse(Path.GetFileName(d), out int n)) continue;
                                DateTime t = Directory.GetLastWriteTime(d);
                                if (t > best) { best = t; bestPort = n; }
                            }
                        }
                    }
                }
                catch { }
            }
            if (bestPort > 0) { port = bestPort; foundPort = true; notes.Add("✔ 端口（按最近活动自动识别）：" + port); }
            else notes.Add("✘ 未识别到服务器端口，将使用默认 7777");
        }
        if (port < 1 || port > 65535) port = 7777;
        r.Port = port; r.PortFound = foundPort;

        // ---------- 重启计划任务 ----------
        string existingTask = AppServices.Settings.RestartTaskName ?? "";
        ScannedTask? picked = null;
        if (!string.IsNullOrWhiteSpace(existingTask))
        {
            picked = tasks.FirstOrDefault(t => string.Equals(t.Name, existingTask, StringComparison.OrdinalIgnoreCase));
            if (picked != null) r.RestartTaskSource = "已保存设置";
        }
        if (picked == null && tasks.Count > 0)
        {
            ScannedTask? bestTask = null; int bestScore = -1;
            foreach (var t in tasks)
            {
                string st = t.SearchText;
                int score = 0;
                if (!string.IsNullOrEmpty(r.ServerRoot) && st.Contains(r.ServerRoot.ToLowerInvariant())) score += 4;
                if (st.Contains("localadmin")) score += 4;
                if (Regex.IsMatch(st, @"\b" + Regex.Escape(port.ToString()) + @"\b")) score += 2;
                string nl = t.Name.ToLowerInvariant();
                if (nl.Contains("restart") || nl.Contains("重启")) score += 3;
                if (nl.Contains("log") || nl.Contains("logon") || nl.Contains("start")) score += 1;
                if (t.State.Equals("Running", StringComparison.OrdinalIgnoreCase)) score += 1;
                if (score > bestScore) { bestScore = score; bestTask = t; }
            }
            if (bestTask != null && bestScore >= 3 && !string.IsNullOrEmpty(bestTask.Name))
            {
                picked = bestTask; r.RestartTaskSource = "计划任务自动识别（匹配度 " + bestScore + "）";
            }
        }
        if (picked != null)
        {
            r.RestartTaskName = picked.Name; r.RestartTaskFound = true;
            notes.Add("✔ 重启计划任务：" + picked.Name + "（" + r.RestartTaskSource + "，状态：" + picked.State + "）");
        }
        else
        {
            r.RestartTaskName = existingTask;
            notes.Add(string.IsNullOrWhiteSpace(existingTask) ? "✘ 未识别到重启服务器的计划任务" : "✘ 计划任务列表中未找到已保存的任务：" + existingTask);
        }

        // ---------- 统计 ----------
        try
        {
            string pluginDir = Path.Combine(r.LabApiRoot, "plugins", r.Port.ToString());
            if (Directory.Exists(pluginDir)) r.PluginDllCount = Directory.GetFiles(pluginDir, "*.dll").Length;
        }
        catch { }
        notes.Add("扫描时间：" + r.ScannedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        return r;
    }

    private static bool IsServerRoot(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return false;
            if (!Directory.Exists(Path.Combine(dir, "SCPSL_Data"))) return false;
            return File.Exists(Path.Combine(dir, "SCPSL.exe")) || File.Exists(Path.Combine(dir, "LocalAdmin.exe"));
        }
        catch { return false; }
    }

    private static List<ScannedTask> GetScannedTasks(List<string> notes)
    {
        var list = new List<ScannedTask>();
        try
        {
            string ps = "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; $items=@(Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\\Microsoft\\*' } | ForEach-Object { $a=@($_.Actions)[0]; [pscustomobject]@{n=[string]$_.TaskName;p=[string]$_.TaskPath;s=[string]$_.State;e=[string]$a.Execute;a=[string]$a.Arguments;w=[string]$a.WorkingDirectory} }); if($items.Count -eq 0){'[]'}else{$items|ConvertTo-Json -Compress -Depth 3}";
            string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("-NoProfile"); psi.ArgumentList.Add("-NonInteractive"); psi.ArgumentList.Add("-ExecutionPolicy"); psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-EncodedCommand"); psi.ArgumentList.Add(enc);
            using var proc = Process.Start(psi);
            if (proc == null) return list;
            string output = proc.StandardOutput.ReadToEnd();
            string err = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(20000)) { try { proc.Kill(true); } catch { } notes.Add("计划任务扫描超时"); return list; }
            if (string.IsNullOrWhiteSpace(output)) { if (!string.IsNullOrWhiteSpace(err)) notes.Add("计划任务扫描返回为空：" + err.Substring(0, Math.Min(160, err.Length))); return list; }
            using var doc = JsonDocument.Parse(output);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                notes.Add("计划任务扫描返回格式异常");
                return list;
            }
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                string g(string n) => el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                var t = new ScannedTask { Name = g("n"), Path = g("p"), State = g("s"), Execute = g("e"), Arguments = g("a"), WorkingDirectory = g("w") };
                t.ExtraText = ReadTaskScriptText(t);
                list.Add(t);
            }
            notes.Add("✔ 已扫描 Windows 计划任务 " + list.Count + " 个");
        }
        catch (Exception ex) { notes.Add("计划任务扫描异常：" + ex.Message); }
        return list;
    }

    private static string ReadTaskScriptText(ScannedTask t)
    {
        try
        {
            var words = new List<string> { t.Execute, t.Arguments };
            foreach (string wordRaw in words)
            {
                string word = wordRaw.Trim().Trim('"');
                if (word.Length == 0) continue;
                if (!(word.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || word.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || word.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))) continue;
                if (!File.Exists(word)) continue;
                var info = new FileInfo(word);
                if (info.Length > 200000) continue;
                return File.ReadAllText(word);
            }
        }
        catch { }
        return "";
    }
}
