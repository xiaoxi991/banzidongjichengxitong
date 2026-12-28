using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;
using Microsoft.Win32;

namespace EndfieldIndustry.Pages;

public partial class ArchivePage : UserControl, IRefreshablePage
{
    public Action? Installed { get; set; }
    public Action<List<PluginInfo>>? TestRequested { get; set; }
    private bool _running;
    private OfflineTestReport? _lastReport;

    public ArchivePage()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshData();
    }

    public void RefreshData(object? argument = null)
    {
        try { ImportsGrid.ItemsSource = ImportService.GetImports(); }
        catch (Exception ex) { AppLogger.Error("加载导入记录失败: " + ex.Message); }
    }

    private async void SelectZip_Click(object sender, RoutedEventArgs e)
    {
        if (_running) { StatusLine.Text = "流水线正在运行，请等待当前压缩包完成。"; return; }
        var dlg = new OpenFileDialog
        {
            Title = "选择要导入的插件压缩包",
            Filter = "ZIP 压缩包 (*.zip)|*.zip|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dlg.ShowDialog() == true) await RunPipelineAsync(dlg.FileName);
    }

    private void Archive_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = !_running && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Archive_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            string file = files.FirstOrDefault(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ?? "";
            if (file.Length == 0) { StatusLine.Text = "请拖入 .zip 格式的插件压缩包。"; return; }
            await RunPipelineAsync(file);
        }
    }

    // 保留这个名字供现有 UI 冒烟测试反射调用：放入压缩包即开始固定流水线。
    private void ShowPreview(string zipPath) { _ = RunPipelineAsync(zipPath); }

    private void AppendLog(string message)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => AppendLog(message)); return; }
        PipelineLogText.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine);
        PipelineLogText.ScrollToEnd();
    }

    private void SetStep(int index, string status, string detail, string colorKey)
    {
        TextBlock statusText = index switch { 1 => Step1StatusText, 2 => Step2StatusText, 3 => Step3StatusText, _ => Step4StatusText };
        TextBlock detailText = index switch { 1 => Step1DetailText, 2 => Step2DetailText, 3 => Step3DetailText, _ => Step4DetailText };
        statusText.Text = status;
        statusText.Foreground = (System.Windows.Media.Brush)FindResource(colorKey);
        detailText.Text = detail;
    }

    private async Task RunPipelineAsync(string zipPath)
    {
        if (_running) { StatusLine.Text = "流水线正在运行，请等待当前压缩包完成。"; return; }
        _running = true;
        _lastReport = null;
        SelectZipButton.IsEnabled = false;
        ResetButton.IsEnabled = false;
        OpenTestLogButton.IsEnabled = false;
        PipelineLogText.Text = "";
        string fileName = Path.GetFileName(zipPath);
        FileTitleText.Text = fileName;
        FileMetaText.Text = "固定流水线运行中…";
        SetStep(1, "✔ 已接收", zipPath, "Teal");
        SetStep(2, "等待", "收到压缩包后自动解压到独立暂存区，不会先写入服务器", "Dim");
        SetStep(3, "等待", "解压完成后自动对暂存区 DLL 做静态兼容性测试；只读，不触碰在线服务器", "Dim");
        SetStep(4, "等待", "只有测试通过（0 个失败）才会自动复制到服务器插件目录；失败则不会安装", "Dim");
        StatusLine.Text = "⏳ 固定流水线运行中：自动解压 → 离线测试 → 测试通过后加入服务器";
        AppendLog("收到插件压缩包：" + zipPath);

        try
        {
            // ---------------- 第 2 步：自动解压到独立暂存区 ----------------
            SetStep(2, "进行中…", "正在校验压缩包并解压到独立暂存区…", "Accent");
            var staged = await Task.Run(() => ImportService.ExtractToStage(zipPath, m => AppendLog(m)));
            if (!staged.Success)
            {
                SetStep(2, "✘ 失败", staged.Error.Length > 0 ? staged.Error : "解压失败", "Red");
                SetStep(3, "已停止", "未通过解压校验，不会继续测试或安装。", "Dim");
                SetStep(4, "已停止", "未写入服务器。", "Dim");
                StatusLine.Text = "❌ 解压未通过：没有修改服务器插件目录。修正压缩包后可重新放入。";
                AppendLog("流水线停止：解压未通过，未执行测试和安装。");
                return;
            }
            SetStep(2, "✔ 完成", $"已解压 {staged.FileCount} 个文件 · 发现 {staged.DllNames.Count} 个 DLL（暂存区，尚未写入服务器）", "Teal");
            try { FileMetaText.Text = $"{new FileInfo(zipPath).Length / 1024.0 / 1024.0:0.00} MB · {staged.FileCount} 个文件 · {staged.DllNames.Count} 个 DLL"; } catch { }

            // ---------------- 第 3 步：测试暂存区 DLL，通过才安装 ----------------
            SetStep(3, "进行中…", "正在对刚解压的 DLL 运行离线兼容性测试…", "Accent");
            var targets = new List<PluginInfo>();
            foreach (string dll in staged.DllPaths)
            {
                string stem = Path.GetFileNameWithoutExtension(dll);
                string display = stem, version = "—";
                try { var an = AssemblyName.GetAssemblyName(dll); display = string.IsNullOrEmpty(an.Name) ? stem : an.Name!; version = an.Version?.ToString() ?? "—"; } catch { }
                targets.Add(new PluginInfo { DisplayName = display, FileName = Path.GetFileName(dll), FullPath = dll, VersionText = version, KindText = "流水线暂存" });
            }
            AppendLog($"开始离线测试：{targets.Count} 个 DLL（测试源：{staged.PackageRoot}）");
            OfflineTestReport report;
            try { report = await OfflineTestService.RunAsync(targets); }
            catch (Exception ex)
            {
                SetStep(3, "✘ 失败", "离线测试异常：" + ex.Message, "Red");
                SetStep(4, "已停止", "测试未完成，按固定流程不会安装。", "Dim");
                StatusLine.Text = "❌ 离线测试异常：没有安装任何文件。详见流水线日志 / 运行日志。";
                AppendLog("离线测试异常：" + ex.Message);
                return;
            }
            _lastReport = report;
            OpenTestLogButton.IsEnabled = true;
            AppendLog($"离线测试完成：通过 {report.PassCount} 个插件 · 失败 {report.FailCount} 个 · 日志：{report.LogPath}");
            foreach (var oc in report.Outcomes)
            {
                AppendLog($"  [{oc.ResultText}] {oc.PluginName} ({oc.DllFileName}) · {oc.CountsText} · {oc.Summary}");
                foreach (var bad in oc.Checks.Where(c => c.Severity == "ERROR").Take(6))
                    AppendLog("     ERROR " + bad.Title + (string.IsNullOrWhiteSpace(bad.Detail) ? "" : " — " + bad.Detail));
            }
            if (report.FailCount > 0 || report.PassCount == 0)
            {
                SetStep(3, "✘ 未通过", $"通过 {report.PassCount} · 失败 {report.FailCount} · 警告 {report.TotalWarnChecks}（存在 ERROR，详见测试日志）", "Red");
                SetStep(4, "已阻止", "离线测试未通过：按固定流程不会把文件写入服务器插件目录。", "Dim");
                StatusLine.Text = "❌ 离线测试未通过：已停止流水线，没有安装任何文件。修正插件压缩包后重新放入即可。";
                AppendLog("流水线停止：离线测试未通过，未安装到服务器。");
                return;
            }
            SetStep(3, "✔ 通过", $"{report.PassCount} 个插件通过 · {report.TotalWarnChecks} 条警告 · 0 个失败；进入第 4 步自动安装", "Teal");

            // ---------------- 第 4 步：测试通过后自动安装到服务器 ----------------
            SetStep(4, "进行中…", "测试通过，正在把插件自动安装到服务器插件目录（覆盖前先备份）…", "Accent");
            var rec = await Task.Run(() => ImportService.ImportArchive(zipPath, m => AppendLog(m)));
            if (!rec.Success)
            {
                SetStep(4, "✘ 失败", rec.Message, "Red");
                StatusLine.Text = "❌ 安装失败：" + rec.Message;
                AppendLog("安装失败：" + rec.Message);
                return;
            }
            SetStep(4, "✔ 完成", $"已加入服务器：{rec.FileCount} 个文件 · {rec.Dlls.Count} 个 DLL；重启服务器后加载新插件", "Teal");
            FileMetaText.Text = $"流水线完成 · {rec.Dlls.Count} 个 DLL 已安装到服务器";
            StatusLine.Text = "✅ 固定流水线完成：解压 → 离线测试通过 → 已自动加入服务器。重启服务器后生效。";
            AppendLog("固定流水线全部完成：已安装 " + rec.FileCount + " 个文件，DLL=" + string.Join(", ", rec.Dlls));
            RefreshData();
        }
        catch (Exception ex)
        {
            AppLogger.Error("插件导入流水线异常: " + ex.Message);
            AppendLog("流水线异常：" + ex.Message);
            StatusLine.Text = "❌ 流水线异常：" + ex.Message;
        }
        finally
        {
            _running = false;
            SelectZipButton.IsEnabled = true;
            ResetButton.IsEnabled = true;
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_running) { StatusLine.Text = "流水线正在运行，请等待当前压缩包完成。"; return; }
        _lastReport = null;
        OpenTestLogButton.IsEnabled = false;
        FileTitleText.Text = "等待放入插件压缩包…";
        FileMetaText.Text = "拖入或选择一个 .zip，自动开始固定流水线";
        PipelineLogText.Text = "流水线日志：等待放入插件压缩包…";
        SetStep(1, "等待", "等待放入 .zip 压缩包", "Dim");
        SetStep(2, "等待", "收到压缩包后自动解压到独立暂存区，不会先写入服务器", "Dim");
        SetStep(3, "等待", "解压完成后自动对暂存区 DLL 做静态兼容性测试；只读，不触碰在线服务器", "Dim");
        SetStep(4, "等待", "只有测试通过（0 个失败）才会自动复制到服务器插件目录；失败则不会安装", "Dim");
        StatusLine.Text = "等待放入插件压缩包。固定顺序：解压 → 测试 → 测试通过才安装。";
    }

    private void OpenTestLog_Click(object sender, RoutedEventArgs e)
    {
        if (_lastReport == null || !File.Exists(_lastReport.LogPath)) { StatusLine.Text = "本次还没有可打开的测试日志。"; return; }
        try { Process.Start(new ProcessStartInfo(_lastReport.LogPath) { UseShellExecute = true }); }
        catch (Exception ex) { StatusLine.Text = "打开测试日志失败：" + ex.Message; }
    }

    private void OpenPluginDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppServices.PluginDir);
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { AppServices.PluginDir } });
        }
        catch (Exception ex) { StatusLine.Text = "打开插件目录失败：" + ex.Message; }
    }
}
