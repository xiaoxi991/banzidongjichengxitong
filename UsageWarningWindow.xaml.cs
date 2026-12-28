using System.Windows;
using EndfieldIndustry.Services;

namespace EndfieldIndustry;

public partial class UsageWarningWindow : Window
{
    public bool Accepted { get; private set; }

    public UsageWarningWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => ConfirmButton.Focus();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        Accepted = true;
        AppLogger.Info("使用警告：已确认 · 我已知晓风险");
        DialogResult = true;
    }

    private void Reject_Click(object sender, RoutedEventArgs e)
    {
        Accepted = false;
        AppLogger.Info("使用警告：已拒绝 · 退出软件");
        DialogResult = false;
    }
}
