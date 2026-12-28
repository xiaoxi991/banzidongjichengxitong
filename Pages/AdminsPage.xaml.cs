using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using EndfieldIndustry.Models;
using EndfieldIndustry.Services;

namespace EndfieldIndustry.Pages;

public partial class AdminsPage : UserControl, IRefreshablePage
{
    private AdminSnapshot _snapshot = new();

    public AdminsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshData();
    }

    public void RefreshData(object? argument = null)
    {
        var selectedId = (MembersGrid.SelectedItem as AdminMember)?.Id;
        _snapshot = AdminService.Read();
        MembersGrid.ItemsSource = null;
        MembersGrid.ItemsSource = _snapshot.Members;
        FileText.Text = _snapshot.FilePath;
        FileText.ToolTip = _snapshot.FilePath;
        string[] roles = _snapshot.Roles.ToArray();
        CountText.Text = _snapshot.FileExists
            ? $"人员文本共解析到 {_snapshot.Members.Count} 个账号 · {roles.Length} 个可用角色（从 Roles 段读取）"
            : "找不到人员文本：" + _snapshot.FilePath;
        RolesHintText.Text = "可用角色：" + string.Join(" / ", roles);
        RoleAddBox.Text = roles.Contains("moderator") ? "moderator" : (roles.Length > 0 ? roles[^1] : "");
        BackupText.Text = "每次修改前自动备份到：\n" + Path.Combine(AppServices.BackupsDir, "RemoteAdmin") + "\n保留最近备份；可从目录手动恢复。";
        if (selectedId != null)
            MembersGrid.SelectedItem = _snapshot.Members.FirstOrDefault(m => m.Id == selectedId);
        if (MembersGrid.SelectedItem == null)
        {
            SelectedText.Text = "在上表选一个成员，然后调整它的服务器角色。";
            RoleBox.Text = "";
            ChangeRoleButton.IsEnabled = false;
            RemoveButton.IsEnabled = false;
        }
    }

    private void MembersGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MembersGrid.SelectedItem is AdminMember member)
        {
            SelectedText.Text = $"已选：{member.Id}   ·   当前角色 {member.Role}";
            RoleBox.Text = member.Role;
            ChangeRoleButton.IsEnabled = true;
            RemoveButton.IsEnabled = true;
        }
        else
        {
            SelectedText.Text = "在上表选一个成员，然后调整它的服务器角色。";
            RoleBox.Text = "";
            ChangeRoleButton.IsEnabled = false;
            RemoveButton.IsEnabled = false;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshData();

    private void CustomPermissionLevel_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = AdminService.Read();
        if (!snapshot.FileExists)
        {
            MessageBox.Show("找不到人员文本，无法新增权限等级：" + snapshot.FilePath, "自定义权限等级", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var dialog = new CustomPermissionLevelWindow(snapshot) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true && dialog.SaveResult != null)
        {
            ShowResult(dialog.SaveResult);
            RefreshData();
            if (dialog.CreatedRole.Length > 0)
            {
                RoleAddBox.Text = dialog.CreatedRole;
                RoleBox.Text = dialog.CreatedRole;
            }
        }
    }

    private bool ConfirmDanger(string title, string text)
        => MessageBox.Show(text + "\n\n⚠ 该操作会直接写入服务器人员文本，并可能授予或撤销服务器权限。\n软件会先自动备份。确定继续吗？",
            title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        string id = MemberIdBox.Text.Trim();
        string role = RoleAddBox.Text.Trim();
        if (id.Length == 0) { MessageBox.Show("请输入人员 ID。", "终末地工业半自动集成系统", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (!ConfirmDanger("确认添加管理员", $"将把\n{id}\n加入管理员名单，角色：{role}。")) return;
        var res = AdminService.AddMember(id, role);
        ShowResult(res);
        RefreshData();
    }

    private void ChangeRole_Click(object sender, RoutedEventArgs e)
    {
        if (MembersGrid.SelectedItem is not AdminMember member) return;
        string role = RoleBox.Text.Trim();
        if (!ConfirmDanger("确认调整权限", $"将账号\n{member.Id}\n的角色从「{member.Role}」调整为「{role}」。\n\n如果这是“下权”，请确认新角色确实更少权限；如果是“升级”，请确认账号属于你信任的玩家。")) return;
        var res = AdminService.ChangeRole(member, role);
        ShowResult(res);
        RefreshData();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (MembersGrid.SelectedItem is not AdminMember member) return;
        if (!ConfirmDanger("确认移除管理员", $"将把账号\n{member.Id}（当前角色 {member.Role}）\n从管理员名单中移除，该账号将失去对应权限。")) return;
        var res = AdminService.RemoveMember(member);
        ShowResult(res);
        RefreshData();
    }

    private void ShowResult(AdminSaveResult res)
    {
        if (res.Success)
            MessageBox.Show(res.Message + "\n\n备份：" + res.BackupPath, "已保存权限变更", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(res.Message, "未修改", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ShowWarning_Click(object sender, RoutedEventArgs e)
        => MessageBox.Show(AdminService.WarningText, "管理员权限操作警告", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void OpenConfigDir_Click(object sender, RoutedEventArgs e) => OpenDir(AppServices.Settings.ScpConfigDir);
    private void OpenBackupDir_Click(object sender, RoutedEventArgs e)
    {
        string dir = Path.Combine(AppServices.BackupsDir, "RemoteAdmin");
        Directory.CreateDirectory(dir);
        OpenDir(dir);
    }
    private static void OpenDir(string dir)
    {
        try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { dir } }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "打开目录", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
