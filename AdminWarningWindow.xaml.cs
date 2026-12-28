using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EndfieldIndustry.Services;

namespace EndfieldIndustry;

public partial class AdminWarningWindow : Window
{
    public bool Accepted { get; private set; }
    private bool _readToBottom;

    public AdminWarningWindow()
    {
        InitializeComponent();
        WarningText.Text = AdminService.WarningText + "\n\n" +
            "补充说明：\n" +
            "· 读取人员文本不会改变任何权限；只有主人点击添加、调整角色或移除并再次确认，才会写入。\n" +
            "· 软件将使用当前 Windows 用户的文件读写权限、进程管理权限和计划任务调用权限。\n" +
            "· 软件没有任何联网上传；不会把服务器人员文本、日志或配置发给外部。\n" +
            "· 如果主人不是这台服务器的所有者，请不要继续。若不确定某个角色的权限，请先取消并查看服务器的 config_remoteadmin.txt。\n" +
            "· 因误加、误改、误删管理员或授予不信任账号而产生的一切后果与风险，由操作者自行承担。";
        Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(CheckIfAlreadyAtBottom), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private void CheckIfAlreadyAtBottom()
    {
        if (WarningScroll.ScrollableHeight <= 1) MarkReadToBottom();
    }

    private void WarningScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeight <= 0) return;
        if (WarningScroll.VerticalOffset + WarningScroll.ViewportHeight >= WarningScroll.ExtentHeight - 2)
            MarkReadToBottom();
    }

    private void MarkReadToBottom()
    {
        if (_readToBottom) return;
        _readToBottom = true;
        ConfirmCheck.IsEnabled = true;
        ReadHintText.Text = "✔ 已阅读到警告最底部。请勾选下方确认框，然后才能进入。";
        ReadHintText.Foreground = (Brush)FindResource("Green");
        AppLogger.Info("管理员权限警告已滚动阅读到底部");
    }

    private void ConfirmCheck_Click(object sender, RoutedEventArgs e)
    {
        if (!_readToBottom) return;
        if (ConfirmCheck.IsChecked == true)
        {
            ConfirmNotice.Visibility = Visibility.Visible;
            ConfirmButton.IsEnabled = true;
            ConfirmButton.Content = "确认并进入（已确定自己承担后果与风险）";
        }
        else
        {
            ConfirmNotice.Visibility = Visibility.Collapsed;
            ConfirmButton.IsEnabled = false;
            ConfirmButton.Content = "确认并进入管理员系统";
        }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (!_readToBottom || ConfirmCheck.IsChecked != true) return;
        Accepted = true;
        AppLogger.Warn("管理员权限警告：已确定自己承担后果与风险");
        DialogResult = true;
    }

    private void Reject_Click(object sender, RoutedEventArgs e)
    {
        Accepted = false;
        AppLogger.Info("管理员权限警告被拒绝，返回主页面");
        DialogResult = false;
    }
}
