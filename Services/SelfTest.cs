using System.Text;
using System.IO.Compression;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

/// <summary>Non-UI smoke test used during development; run with --selftest=some-file.txt.</summary>
public static class SelfTest
{
    public static void Run(string outputPath)
    {
        var sb = new StringBuilder();
        void W(string s = "") { sb.AppendLine(s); }

        W("终末地工业半自动集成系统 SELF TEST");
        W("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        W("settings=" + AppServices.SettingsPath);
        W("LabApiRoot=" + AppServices.Settings.LabApiRoot);
        W("PluginDir=" + AppServices.PluginDir);
        W("Port=" + AppServices.Settings.Port);
        W("ServerRunning=" + AppServices.IsServerRunning());
        W();

        var scan = PluginService.Scan();
        W($"SCAN plugins={scan.Plugins.Count} dependencies={scan.DependencyCount} enabled={scan.Plugins.Count(x => x.IsEnabled)} disabled={scan.Plugins.Count(x => !x.IsEnabled)}");
        foreach (var p in scan.Plugins)
            W($"  {p.DisplayName} | {p.FileName} | enabled={p.IsEnabled} | config={p.ConfigName} | version={p.VersionText}");

        W();
        bool chaosMapped = scan.Plugins.Any(p => p.DisplayName == "Chaos Rally" && p.ConfigName == "Chaos Rally");
        bool thermalMapped = scan.Plugins.Any(p => p.ConfigName == "T7Thermal");
        bool keycardsMapped = scan.Plugins.Any(p => p.FileName.StartsWith("DynamicKeycards-For-") && p.ConfigName == "Dynamic Keycards for Dynamic 914");
        W($"ASSERT config mapping: chaos={chaosMapped} thermal={thermalMapped} keycardsFor914={keycardsMapped}");

        W();
        var admin = AdminService.Read();
        W($"ADMIN file={admin.FilePath} exists={admin.FileExists} members={admin.Members.Count} roles=[{string.Join(", ", admin.Roles)}]");
        foreach (var m in admin.Members) W($"  {m.Id} => {m.Role}");

        W();
        var e1 = LogAnalyzer.Classify("[ERROR] System.TypeLoadException: Could not load type ...", out var n1);
        var e2 = LogAnalyzer.Classify("[ERROR] System.IO.FileNotFoundException: Could not load file or assembly 'TankVehicle'", out var n2);
        var w1 = LogAnalyzer.Classify("[WARN] [LabApi] prefab instance was null.", out var nw);
        var i1 = LogAnalyzer.Classify("[INFO] [ChaosRally] Chaos Rally ready.", out var ni);
        var okSummary = LogAnalyzer.Classify("[INFO] 测试完成：1 个插件通过，0 个失败 · 检查项 8 通过 / 0 警告 / 0 失败", out _);
        W($"ANNOTATOR typeload={e1} | {n1}");
        W($"ANNOTATOR filemissing={e2} | {n2}");
        W($"ANNOTATOR warn={w1} | {nw}");
        W($"ANNOTATOR info={i1} | annotation='{ni}'");
        W($"ASSERT annotator: {e1 == LogSeverity.Error && e2 == LogSeverity.Error && w1 == LogSeverity.Warning && i1 == LogSeverity.Info && n1.Length > 0}");
        W($"ASSERT success-summary is INFO: {okSummary == LogSeverity.Info}");

        W();
        try
        {
            var target = scan.Plugins.FirstOrDefault(p => p.FileName.Equals("ChaosRally.dll", StringComparison.OrdinalIgnoreCase));
            if (target == null) W("OFFLINE TEST SKIPPED: ChaosRally not found");
            else
            {
                var rep = OfflineTestService.RunAsync(new[] { target }).GetAwaiter().GetResult();
                W($"OFFLINE TEST outcomes={rep.Outcomes.Count} passed={rep.PassCount} failed={rep.FailCount} checks={rep.TotalPassChecks}/{rep.TotalWarnChecks}/{rep.TotalFailChecks}");
                W("  log=" + rep.LogPath);
                foreach (var o in rep.Outcomes)
                {
                    W($"  OUTCOME {o.PluginName}: {o.ResultText} {o.CountsText} — {o.Summary}");
                    foreach (var c in o.Checks) W("    " + c.Line);
                }
            }
        }
        catch (Exception ex) { W("OFFLINE TEST EXCEPTION " + ex); }

        W();
        try
        {
            var logs = LogService.ReadAll();
            W($"LOGS all={logs.Lines.Count} errors={logs.Lines.Count(x => x.Severity == LogSeverity.Error)} warnings={logs.Lines.Count(x => x.Severity == LogSeverity.Warning)} server={logs.LatestServerLog} test={logs.LatestTestLog}");
            foreach (var l in logs.Lines.Where(x => x.Severity == LogSeverity.Error).TakeLast(5))
                W($"  ERR [{l.Source}] {l.Message.Trim()} => {l.Annotation}");
        }
        catch (Exception ex) { W("LOG READ EXCEPTION " + ex.Message); }

        W();
        try
        {
            string tmpDir = Path.Combine(AppServices.StagingDir, "selftest_toggle");
            Directory.CreateDirectory(tmpDir);
            string props = Path.Combine(tmpDir, "properties.yml");
            File.WriteAllText(props, "is_enabled: true\nunsupported_loading: Default\n", new UTF8Encoding(false));
            var fake = new PluginInfo { DisplayName="SelfTestTemp", FileName="SelfTestTemp.dll", PropertiesPath=props, ConfigName="SelfTestTemp", IsEnabled=true };
            // HasProperties is read-only; setting PropertiesPath is sufficient for the test path.
            var toggle1 = PluginService.SetEnabled(fake, false);
            string after1 = File.ReadAllText(props);
            var toggle2 = PluginService.SetEnabled(fake, true);
            string after2 = File.ReadAllText(props);
            W($"TOGGLE temp properties: off={toggle1.Success} ({after1.Split('\n')[0]}) on={toggle2.Success} ({after2.Split('\n')[0]})");
        }
        catch (Exception ex) { W("TOGGLE TEST EXCEPTION " + ex.Message); }

        // Archive install must run in a temp LabAPI root; never touch the live plugin directory.
        string originalRoot = AppServices.Settings.LabApiRoot;
        string originalPluginDir = AppServices.PluginDir;
        string? importsBackup = File.Exists(AppServices.ImportsPath) ? File.ReadAllText(AppServices.ImportsPath) : null;
        try
        {
            string fakeRoot = Path.Combine(AppServices.StagingDir, "selftest_import_root");
            if (Directory.Exists(fakeRoot)) Directory.Delete(fakeRoot, true);
            Directory.CreateDirectory(Path.Combine(fakeRoot, "plugins", "7777"));
            AppServices.Settings.LabApiRoot = fakeRoot;
            string zipPath = Path.Combine(AppServices.StagingDir, "selftest_plugin.zip");
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                z.CreateEntryFromFile(Path.Combine(originalPluginDir, "ChaosRally.dll"), "TestPack/TestPlugin.dll");
                var e = z.CreateEntry("TestPack/readme.txt");
                using var sw = new StreamWriter(e.Open());
                sw.Write("selftest");
            }
            var pv = ImportService.Preview(zipPath);
            var rec = ImportService.ImportArchive(zipPath);
            W($"IMPORT TEST preview valid={pv.Valid} files={pv.FileCount} dlls=[{string.Join(",", pv.DllNames)}] new={pv.NewFiles} => success={rec.Success} copied={rec.FileCount} installedDll={File.Exists(Path.Combine(fakeRoot, "plugins", "7777", "TestPlugin.dll"))}");

            string badZip = Path.Combine(AppServices.StagingDir, "selftest_bad.zip");
            if (File.Exists(badZip)) File.Delete(badZip);
            using (var z = ZipFile.Open(badZip, ZipArchiveMode.Create))
            {
                z.CreateEntry("../escape.txt");
            }
            var badPreview = ImportService.Preview(badZip);
            W($"IMPORT SAFETY traversal rejected={!badPreview.Valid} reason={badPreview.Error}");
        }
        catch (Exception ex) { W("IMPORT TEST EXCEPTION " + ex); }
        finally
        {
            AppServices.Settings.LabApiRoot = originalRoot;
            try
            {
                if (importsBackup == null) { if (File.Exists(AppServices.ImportsPath)) File.Delete(AppServices.ImportsPath); }
                else File.WriteAllText(AppServices.ImportsPath, importsBackup);
            }
            catch { }
        }

        // Admin edits must run on a temporary port copy; never modify the real staff file in self-test.
        int originalPort = AppServices.Settings.Port;
        string sourceAdminFile = AppServices.Settings.RemoteAdminFile;
        string tempConfigDir = Path.Combine(Directory.GetParent(AppServices.Settings.ScpConfigDir)!.FullName, "59999");
        try
        {
            AppServices.Settings.Port = 59999;
            Directory.CreateDirectory(AppServices.Settings.ScpConfigDir);
            File.Copy(sourceAdminFile, AppServices.Settings.RemoteAdminFile, true);
            var add = AdminService.AddMember("selftest@steam", "moderator");
            var snap1 = AdminService.Read();
            var added = snap1.Members.FirstOrDefault(m => m.Id == "selftest@steam");
            var chg = added != null ? AdminService.ChangeRole(added, "admin") : new AdminSaveResult { Message = "not added" };
            var snap2 = AdminService.Read();
            var changed = snap2.Members.FirstOrDefault(m => m.Id == "selftest@steam");
            var rem = changed != null ? AdminService.RemoveMember(changed) : new AdminSaveResult { Message = "not changed" };
            var snap3 = AdminService.Read();
            W($"ADMIN EDIT TEST add={add.Success} role1={added?.Role} change={chg.Success} role2={changed?.Role} remove={rem.Success} remaining={snap3.Members.Any(m => m.Id == "selftest@steam")} backedUp={add.BackupPath.Length > 0}");
            var customLevel = AdminService.AddPermissionLevel("selftest_custom", "TEST BADGE", "cyan", true, false, 0, 1,
                new[] { "WarheadEvents", "AdminChat" });
            var snap4 = AdminService.Read();
            var perms = AdminService.ReadPermissions();
            bool warhead = perms.FirstOrDefault(p => p.Key == "WarheadEvents")?.Roles.Contains("selftest_custom") == true;
            bool chat = perms.FirstOrDefault(p => p.Key == "AdminChat")?.Roles.Contains("selftest_custom") == true;
            bool notLong = perms.FirstOrDefault(p => p.Key == "LongTermBanning")?.Roles.Contains("selftest_custom") != true;
            string rawAdmin = File.ReadAllText(AppServices.Settings.RemoteAdminFile);
            bool settingsOk = rawAdmin.Contains("selftest_custom_badge: TEST BADGE") && rawAdmin.Contains("selftest_custom_kick_power: 0") && rawAdmin.Contains("selftest_custom_required_kick_power: 1");
            W($"ADMIN CUSTOM LEVEL TEST created={customLevel.Success} inRoles={snap4.Roles.Contains("selftest_custom")} selectedPermissions={warhead && chat && notLong} settings={settingsOk} backup={customLevel.BackupPath.Length > 0}");
        }
        catch (Exception ex) { W("ADMIN EDIT TEST EXCEPTION " + ex.Message); }
        finally
        {
            AppServices.Settings.Port = originalPort;
            try { if (Directory.Exists(tempConfigDir)) Directory.Delete(tempConfigDir, true); } catch { }
        }

        // Custom titles: read the seeded live config and exercise the app's own JSON save path.
        try
        {
            var titles = CustomTitleService.Load();
            W($"TITLES configured={titles.Titles.Count} pluginDll={CustomTitleService.IsPluginInstalled} legacyBadgeActive={CustomTitleService.IsLegacyBadgeActive()} intervalMs={titles.ColorIntervalMs}");
            foreach (var t in titles.Titles) W($"  target={t.Target} text={t.Text} dynamic={t.Dynamic} colorful={t.Colorful} color={t.Color} enabled={t.Enabled}");
            CustomTitleService.Save(titles);
            var reload = CustomTitleService.Load();
            W($"TITLES app save/reload ok={reload.Titles.Count == titles.Titles.Count && reload.Titles.All(t => t.Text.Length > 0)}");
            var styleProblems = new List<string>();
            foreach (var st in TitleStyleCatalog.Styles)
            {
                int distinct = Enumerable.Range(0, 70)
                    .Select(i => TitleStyleAnimator.Frame(st.Key, "我妻特蕾茜娅", i * 0.17f))
                    .Where(s => !string.IsNullOrEmpty(s)).Distinct().Count();
                if (distinct < 2) styleProblems.Add(st.Key + ":not-animated");
                if (TitleStyleAnimator.StyleColor(st.Key, 0.9f) == null) styleProblems.Add(st.Key + ":no-style-color");
            }
            foreach (var st in TitleStyleCatalog.All)
                W($"  STYLE {st.Key} [{st.Name}] distinctFrames={Enumerable.Range(0, 70).Select(i => TitleStyleAnimator.Frame(st.Key, "我妻特蕾茜娅", i * 0.17f)).Distinct().Count()} sample={(TitleStyleAnimator.Frame(st.Key, "我妻特蕾茜娅", 1.2f)).Replace("\u00a0", " ")}");
            W($"TITLES STYLE TEST count={TitleStyleCatalog.Styles.Length} allAnimated={styleProblems.Count == 0} problems=[{string.Join(",", styleProblems)}]");
        }
        catch (Exception ex) { W("TITLES TEST EXCEPTION " + ex); }

        W("ADMIN GUARD currentProcessHasAdminGroup=" + PrivilegeGuard.IsRunningAsAdministrator());

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));
    }
}
