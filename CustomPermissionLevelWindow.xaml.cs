using System.Windows;
using System.Windows.Controls;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry;

public partial class CustomPermissionLevelWindow : Window
{
    private readonly List<AdminPermissionOption> _options;
    public AdminSaveResult? SaveResult { get; private set; }
    public string CreatedRole { get; private set; } = "";

    public CustomPermissionLevelWindow(AdminSnapshot snapshot)
    {
        InitializeComponent();
        _options = AdminService.ReadPermissions();
        PermissionsList.ItemsSource = _options;
        Loaded += (_, _) => { try { Activate(); RoleNameBox.Focus(); } catch { } };
        RefreshCount();
    }

    private void RefreshCount()
    {
        SelectedCountText.Text = _options.Count(x => x.IsSelected) + " / " + _options.Count + " 项";
    }

    private void Permission_Toggled(object sender, RoutedEventArgs e) { if (IsLoaded) RefreshCount(); }

    private void SetFromTemplate(string role)
    {
        foreach (var o in _options) o.IsSelected = o.Roles.Any(r => r.Equals(role, StringComparison.OrdinalIgnoreCase));
        PermissionsList.Items.Refresh();
        RefreshCount();
        ErrorText.Text = "已按 " + role + " 的现有权限勾选；还可以继续增减。";
    }

    private void CopyAdmin_Click(object sender, RoutedEventArgs e) => SetFromTemplate("admin");
    private void CopyModerator_Click(object sender, RoutedEventArgs e) => SetFromTemplate("moderator");
    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        foreach (var o in _options) o.IsSelected = false;
        PermissionsList.Items.Refresh();
        RefreshCount();
    }
    private void All_Click(object sender, RoutedEventArgs e)
    {
        foreach (var o in _options) o.IsSelected = true;
        PermissionsList.Items.Refresh();
        RefreshCount();
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        string role = RoleNameBox.Text.Trim();
        if (role.Length < 2) { ErrorText.Text = "请输入 2–32 位英文字母、数字、下划线、点或连字符组成的等级名称。"; RoleNameBox.Focus(); return; }
        if (!int.TryParse(KickPowerBox.Text.Trim(), out int kick) || !int.TryParse(RequiredKickPowerBox.Text.Trim(), out int required))
        { ErrorText.Text = "踢人权重和被踢所需权重必须是 0–255 的整数。"; return; }
        var selected = _options.Where(x => x.IsSelected).Select(x => x.Key).ToList();
        if (selected.Count == 0 &&
            MessageBox.Show("没有勾选任何权限：这个等级只会是一个显示徽章的身份，不能执行管理操作。\n\n仍要创建吗？",
                "自定义权限等级", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        string warnings = $"将新增自定义权限等级「{role}」，徽章：「{(BadgeBox.Text.Trim().Length == 0 ? role.ToUpperInvariant() : BadgeBox.Text.Trim())}」，颜色：{ColorBox.Text.Trim()}。\n" +
                          $"权限共 {selected.Count} 项。\n\n这会写入服务器 config_remoteadmin.txt 的 Roles、Permissions 和角色徽章设置，并先自动备份。\n" +
                          "拥有这些权限的成员可以执行对应服务器管理操作，确定继续吗？";
        if (MessageBox.Show(warnings, "确认新增自定义权限等级", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var result = AdminService.AddPermissionLevel(role, BadgeBox.Text, ColorBox.Text, CoverCheck.IsChecked == true,
            HiddenCheck.IsChecked == true, kick, required, selected);
        if (!result.Success) { ErrorText.Text = result.Message; return; }
        SaveResult = result;
        CreatedRole = role;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        try { DialogResult = false; } catch { Close(); }
    }
}
