using System.Windows;
using System.Windows.Media;
using EndfieldIndustry.Services;

namespace EndfieldIndustry;

public partial class EnvironmentSetupWindow : Window
{
    private EnvironmentScanResult _result;

    public EnvironmentSetupWindow(EnvironmentScanResult result)
    {
        InitializeComponent();
        _result = result;
        ShowResult();
    }

    private void ShowResult()
    {
        LabPathText.Text = string.IsNullOrWhiteSpace(_result.LabApiRoot) ? "（未识别）" : _result.LabApiRoot;
        LabStatusText.Text = _result.LabApiFound ? "✔ 已找到 LabAPI 目录" : "✘ 未找到 LabAPI 目录 · 仍可确认后到「环境设置」手动补充";
        LabStatusText.Foreground = (Brush)FindResource(_result.LabApiFound ? "Teal" : "Orange");

        ServerPathText.Text = string.IsNullOrWhiteSpace(_result.ServerRoot) ? "（未识别）" : _result.ServerRoot;
        ServerStatusText.Text = _result.ServerRootFound
            ? "✔ 已找到 SCP:SL 专用服务器（来源：" + _result.ServerRootSource + "）"
            : "✘ 未找到服务器根目录 · 仍可确认后到「环境设置」手动补充";
        ServerStatusText.Foreground = (Brush)FindResource(_result.ServerRootFound ? "Teal" : "Orange");

        PortText.Text = _result.Port.ToString();
        PortStatusText.Text = (_result.PortFound ? "✔ 已识别端口" : "⚠ 未确认端口，使用默认值") + " · 发现 " + _result.PluginDllCount + " 个插件 DLL";
        PortStatusText.Foreground = (Brush)FindResource(_result.PortFound ? "Teal" : "Orange");

        TaskText.Text = string.IsNullOrWhiteSpace(_result.RestartTaskName) ? "（未识别）" : _result.RestartTaskName;
        TaskStatusText.Text = _result.RestartTaskFound
            ? "✔ 已找到计划任务（" + _result.RestartTaskSource + "）"
            : "✘ 未找到匹配的计划任务 · 仍可确认后到「环境设置」手动填写";
        TaskStatusText.Foreground = (Brush)FindResource(_result.RestartTaskFound ? "Teal" : "Orange");

        ScanNotesText.Text = string.Join("\n", _result.Notes);
        SummaryText.Text = _result.Summary;
    }

    private void Rescan_Click(object sender, RoutedEventArgs e)
    {
        _result = EnvironmentScanner.Scan();
        ShowResult();
        AppLogger.Info("首次启动环境确认：已重新自动扫描，AllFound=" + _result.AllFound);
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppServices.Settings.LabApiRoot = _result.LabApiRoot;
            AppServices.Settings.Port = _result.Port;
            AppServices.Settings.ServerRoot = _result.ServerRoot;
            AppServices.Settings.RestartTaskName = _result.RestartTaskName;
            AppServices.Settings.EnvironmentSetupConfirmed = true;
            AppServices.SaveSettings();
            AppLogger.Info("首次启动环境确认：已确认扫描环境 · ServerRoot=" + _result.ServerRoot + " · Port=" + _result.Port +
                           " · Task=" + _result.RestartTaskName + " · AllFound=" + _result.AllFound);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("保存自动扫描环境失败: " + ex.Message);
            MessageBox.Show("保存环境设置失败：" + ex.Message, "环境设置", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        AppLogger.Info("环境设置自动扫描：已取消");
        DialogResult = false;
    }
}
