using System.Reflection;
using System.Text;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public static class OfflineTestService
{
    private static string SafeName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name) sb.Append(char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_');
        return sb.ToString();
    }

    public static string LastReportPathPath => Path.Combine(AppServices.OfflineTestsDir, "last-test-path.txt");
    public static string LastReportJsonPath => Path.Combine(AppServices.OfflineTestsDir, "last-test.json");

    public static string? LatestTestLog => LogService.FindLatestTestLog();

    public static async Task<OfflineTestReport> RunAsync(IReadOnlyList<PluginInfo> targets)
    {
        return await Task.Run(() => Run(targets)).ConfigureAwait(false);
    }

    private static OfflineTestReport Run(IReadOnlyList<PluginInfo> targets)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string runDir = Path.Combine(AppServices.OfflineTestsDir, "run-" + stamp);
        int n = 1;
        while (Directory.Exists(runDir)) runDir = Path.Combine(AppServices.OfflineTestsDir, $"run-{stamp}-{n++}");
        string sandboxPlugins = Path.Combine(runDir, "sandbox", "plugins", "7777");
        string sandboxConfigs = Path.Combine(runDir, "sandbox", "configs", "7777");
        Directory.CreateDirectory(sandboxPlugins);
        Directory.CreateDirectory(sandboxConfigs);
        string logPath = Path.Combine(runDir, "test.log");

        var report = new OfflineTestReport { RunDir = runDir, LogPath = logPath, StartedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
        var log = new List<string>();
        void Write(string line)
        {
            log.Add(line);
            AppLogger.Info("离线测试 | " + line);
        }

        void WriteOutcomeCheck(string plugin, TestCheck check)
        {
            Write($"{DateTime.Now:HH:mm:ss} [{check.Severity}] [{plugin}] {check.Title}" + (string.IsNullOrWhiteSpace(check.Detail) ? "" : " — " + check.Detail));
        }

        Write("============================================================");
        Write($"终末地工业半自动集成系统 · 离线静态兼容性测试  {report.StartedAt}");
        Write("测试沙盒：" + runDir);
        Write("说明：只读取 .NET 元数据、依赖与配置文件，不连接、不修改在线服务器。");
        Write("============================================================");

        // 离线沙盒保留一份当前插件目录的 DLL 环境，目标是其中的选定插件。
        try
        {
            foreach (string path in Directory.EnumerateFiles(AppServices.PluginDir, "*.dll"))
            {
                string dest = Path.Combine(sandboxPlugins, Path.GetFileName(path));
                if (!File.Exists(dest)) File.Copy(path, dest, true);
            }
        }
        catch (Exception ex) { Write($"{DateTime.Now:HH:mm:ss} [WARN] 沙盒快照复制：{ex.Message}（继续使用原目录做只读检查）"); }

        string currentLabApiVersion = "未知";
        Version? currentLabApi = null;
        try
        {
            string labApiDll = AppServices.Settings.ManagedLabApiDll;
            if (File.Exists(labApiDll))
            {
                currentLabApi = AssemblyName.GetAssemblyName(labApiDll).Version;
                currentLabApiVersion = currentLabApi?.ToString() ?? "未知";
            }
            Write($"{DateTime.Now:HH:mm:ss} [INFO] 当前服务器 LabApi 版本：{currentLabApiVersion}");
        }
        catch { currentLabApiVersion = "读取失败"; }

        var dependencyDirs = new List<string>
        {
            AppServices.PluginDir,
            AppServices.Settings.ManagedDir,
            Path.Combine(AppServices.Settings.LabApiRoot, "dependencies", "global"),
            Path.Combine(AppServices.Settings.LabApiRoot, "dependencies", AppServices.Settings.Port.ToString())
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // 流水线预测试时目标 DLL 还在暂存区：优先把暂存目录加入依赖解析，
        // 这样更新同名插件时测试的是刚解压的新版本，而不是旧插件目录里的版本。
        try
        {
            foreach (var t in targets)
            {
                string? d = Path.GetDirectoryName(t.FullPath);
                if (!string.IsNullOrEmpty(d) && Directory.Exists(d) && !dependencyDirs.Contains(d, StringComparer.OrdinalIgnoreCase))
                    dependencyDirs.Insert(0, d);
            }
        }
        catch { }

        foreach (var target in targets)
        {
            var outcome = new TestOutcome { PluginName = target.DisplayName, DllFileName = target.FileName };
            report.Outcomes.Add(outcome);
            Write($"{DateTime.Now:HH:mm:ss} [INFO] ---- 正在测试 {target.DisplayName} ({target.FileName}) ----");

            void Add(string severity, string title, string detail = "")
            {
                var c = new TestCheck { Severity = severity, Title = title, Detail = detail };
                outcome.Checks.Add(c);
                if (severity == "PASS") outcome.PassCount++;
                else if (severity == "WARN") outcome.WarnCount++;
                else if (severity == "ERROR") outcome.FailCount++;
                WriteOutcomeCheck(target.DisplayName, c);
            }

            string sandboxFile = Path.Combine(sandboxPlugins, target.FileName);
            string liveFile = target.FullPath;
            if (!File.Exists(liveFile))
            {
                Add("ERROR", "插件源文件不存在", liveFile);
                Finish(outcome); continue;
            }
            try { File.Copy(liveFile, sandboxFile, true); Add("PASS", "已复制到离线沙盒", sandboxFile); }
            catch (Exception ex) { Add("WARN", "沙盒隔离副本创建失败，改用只读检查", ex.Message); sandboxFile = liveFile; }

            AssemblyFacts? facts = null;
            try
            {
                facts = AssemblyInspector.Inspect(sandboxFile);
                if (!facts.IsManaged)
                {
                    Add("ERROR", "不是 .NET 托管程序集", "这可能是原生 DLL 或已损坏的文件，LabAPI 无法把它作为插件加载。");
                    Finish(outcome); continue;
                }
                Add("PASS", ".NET 程序集结构有效", $"{facts.AssemblyName} v{facts.AssemblyVersion} · {facts.Machine}");
                if (facts.Machine.Contains("Arm", StringComparison.OrdinalIgnoreCase))
                    Add("ERROR", "架构不匹配", "服务器是 x64，程序集是 ARM。");
                else Add("PASS", "CPU 架构兼容（x64 / AnyCPU）", facts.Machine);
            }
            catch (Exception ex)
            {
                Add("ERROR", "无法读取程序集元数据", ex.Message);
                Finish(outcome); continue;
            }

            // 查找引用：系统库由运行时提供；其余必须能在服务器 Managed / 依赖 / 插件目录解析。
            var missing = new List<string>();
            var versionWarnings = new List<string>();
            var resolvedDeps = 0;
            var labApiRef = facts.References.FirstOrDefault(r => r.Name.Equals("LabApi", StringComparison.OrdinalIgnoreCase));
            foreach (var r in facts.References)
            {
                if (IsFramework(r.Name)) continue;
                string? resolved = ResolveDependency(r.Name, dependencyDirs);
                if (resolved == null)
                {
                    // selected DLL's own directory can also hold a private dependency
                    string own = Path.Combine(Path.GetDirectoryName(liveFile)!, r.Name + ".dll");
                    if (File.Exists(own)) resolved = own;
                }
                if (resolved == null) { missing.Add(r.Name); continue; }
                resolvedDeps++;
                try
                {
                    var rv = AssemblyName.GetAssemblyName(resolved).Version;
                    if (rv != null && (rv.Major != r.Version.Major || rv.Minor != r.Version.Minor))
                        versionWarnings.Add($"{r.Name}: 引用 {r.Version} / 本机 {rv}");
                }
                catch { }
            }
            if (missing.Count == 0)
                Add("PASS", "依赖程序集完整", $"{resolvedDeps} 个非框架引用均能在本地解析");
            else
                Add("ERROR", "缺少依赖程序集", string.Join(", ", missing) + " — 把对应 DLL 放入插件目录或 LabAPI 依赖目录");
            if (versionWarnings.Count > 0)
                Add("WARN", "依赖版本可能与引用不同", string.Join("；", versionWarnings.Take(6)));
            else if (resolvedDeps > 0)
                Add("PASS", "依赖主版本一致", $"{resolvedDeps} 个可解析引用无主/次版本差异");

            if (labApiRef != null)
            {
                if (currentLabApi != null && labApiRef.Version.Major == currentLabApi.Major)
                    Add("PASS", "LabAPI 主版本一致", $"插件引用 {labApiRef.Version} / 服务器 {currentLabApiVersion}");
                else
                    Add("ERROR", "LabAPI 主版本不匹配", $"插件引用 {labApiRef.Version} / 服务器 {currentLabApiVersion}");
            }
            else Add("WARN", "未在元数据中找到 LabApi 引用", "它可能是依赖库，而不是独立 LabAPI 插件。");

            if (facts.LabApiPluginTypes > 0)
                Add("PASS", "找到 LabAPI 插件入口类", $"{facts.LabApiPluginTypes} 个类型直接继承 Plugin");
            else
                Add("WARN", "没有发现直接继承 Plugin 的类型", "可能通过间接方式实现，或它只是依赖库/命令库。");

            if (target.HasProperties)
            {
                try
                {
                    string yaml = File.ReadAllText(target.PropertiesPath);
                    var cfgs = Path.GetDirectoryName(target.PropertiesPath)!;
                    foreach (string json in Directory.GetFiles(cfgs, "*.json", SearchOption.TopDirectoryOnly))
                    {
                        try { System.Text.Json.JsonDocument.Parse(File.ReadAllText(json)).Dispose(); }
                        catch (Exception jex) { Add("WARN", "JSON 配置可能有语法错误", Path.GetFileName(json) + " · " + jex.Message); }
                    }
                    Add("PASS", "LabAPI 属性配置可读取", target.PropertiesPath);
                }
                catch (Exception ex) { Add("WARN", "属性配置无法读取", ex.Message); }
            }
            else
                Add("WARN", "首次运行前还没有 properties.yml", "这通常正常：重启服务器后 LabAPI 会自动生成。");

            Finish(outcome);
        }

        Write("============================================================");
        Write($"测试完成：{report.PassCount} 个插件通过，{report.FailCount} 个失败 · 检查项 {report.TotalPassChecks} 通过 / {report.TotalWarnChecks} 警告 / {report.TotalFailChecks} 失败");
        Write("提示：这是离线静态兼容性测试，不替代真实进服验证；发现 ERROR 时请先修复再用到在线服务器。");
        File.WriteAllLines(logPath, log, new UTF8Encoding(false));
        File.WriteAllText(LastReportPathPath, logPath, new UTF8Encoding(false));
        try { File.WriteAllText(LastReportJsonPath, System.Text.Json.JsonSerializer.Serialize(report, AppServices.JsonOptions), new UTF8Encoding(false)); } catch { }
        AppLogger.Info($"离线静态兼容性测试完成：通过 {report.PassCount}，失败 {report.FailCount}，日志={logPath}");
        return report;
    }

    private static void Finish(TestOutcome outcome)
    {
        outcome.Passed = outcome.FailCount == 0;
        outcome.Summary = outcome.FailCount == 0
            ? (outcome.WarnCount == 0 ? "兼容性检查通过" : "通过，但有警告")
            : "有失败项，请不要直接用于在线服务器";
    }

    private static bool IsFramework(string name)
    {
        return name.Equals("mscorlib", StringComparison.OrdinalIgnoreCase)
               || name.Equals("netstandard", StringComparison.OrdinalIgnoreCase)
               || name.Equals("WindowsBase", StringComparison.OrdinalIgnoreCase)
               || name.Equals("PresentationCore", StringComparison.OrdinalIgnoreCase)
               || name.Equals("PresentationFramework", StringComparison.OrdinalIgnoreCase)
               || name.Equals("Microsoft.CSharp", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("System", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Microsoft.Win32", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ResolveDependency(string name, List<string> dirs)
    {
        foreach (string dir in dirs)
        {
            try
            {
                string candidate = Path.Combine(dir, name + ".dll");
                if (File.Exists(candidate)) return candidate;
                var match = Directory.EnumerateFiles(dir, "*.dll", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
            catch { }
        }
        return null;
    }
}
