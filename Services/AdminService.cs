using System.Text;
using System.Text.RegularExpressions;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public sealed class AdminSnapshot
{
    public List<AdminMember> Members { get; set; } = new();
    public List<string> Roles { get; set; } = new();
    public string FilePath { get; set; } = "";
    public bool FileExists { get; set; }
    public int MembersHeaderIndex { get; set; } = -1;
    public int InsertIndex { get; set; } = -1;
}

public sealed class AdminSaveResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string BackupPath { get; set; } = "";
}

/// <summary>
/// Edits only the Members block of SCP:SL's text staff file.
/// Every write makes a timestamped backup first.
/// </summary>
public static class AdminService
{
    private static readonly Regex MemberRegex = new(@"^\s*-\s*(?<id>[^:]+?)\s*:\s*(?<role>\S+)\s*$", RegexOptions.Compiled);
    private static readonly Regex RoleListRegex = new(@"^\s*-\s*(?<role>[A-Za-z0-9_.-]+)\s*$", RegexOptions.Compiled);
    private static readonly Regex PermissionRegex = new(@"^\s*-\s*(?<name>[A-Za-z0-9_]+)\s*:\s*\[(?<roles>[^\]]*)\]\s*$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> PermissionLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["KickingAndShortTermBanning"] = "踢人与短期封禁",
        ["BanningUpToDay"] = "封禁最长 1 天",
        ["LongTermBanning"] = "长期封禁",
        ["ForceclassSelf"] = "强制自己切换职业",
        ["ForceclassToSpectator"] = "强制玩家观战",
        ["ForceclassWithoutRestrictions"] = "无限制强制切换职业",
        ["GivingItems"] = "给予物品",
        ["WarheadEvents"] = "控制核弹事件",
        ["RespawnEvents"] = "控制重生波次",
        ["RoundEvents"] = "控制回合事件",
        ["SetGroup"] = "设置玩家称号 / 徽章",
        ["GameplayData"] = "查看游戏数据",
        ["Overwatch"] = "监管 / 旁观玩家",
        ["FacilityManagement"] = "设施管理（门、电梯等）",
        ["PlayersManagement"] = "玩家管理（传送、击杀等）",
        ["PermissionsManagement"] = "管理权限等级",
        ["ServerConsoleCommands"] = "服务器控制台命令",
        ["ViewHiddenBadges"] = "查看隐藏徽章",
        ["ServerConfigs"] = "修改服务器配置",
        ["Broadcasting"] = "全服广播",
        ["PlayerSensitiveDataAccess"] = "查看玩家敏感数据",
        ["Noclip"] = "穿墙移动",
        ["AFKImmunity"] = "不会因挂机被踢",
        ["AdminChat"] = "管理员聊天",
        ["ViewHiddenGlobalBadges"] = "查看隐藏全局徽章",
        ["Announcer"] = "公告员",
        ["Effects"] = "播放特效",
        ["FriendlyFireDetectorImmunity"] = "友伤检测豁免",
        ["FriendlyFireDetectorTempDisable"] = "临时关闭友伤检测",
        ["ServerLogLiveFeed"] = "实时服务器日志",
        ["ExecuteAs"] = "以其他玩家身份执行",
        ["Vanish"] = "隐身"
    };

    public static AdminSnapshot Read()
    {
        string path = AppServices.Settings.RemoteAdminFile;
        var snap = new AdminSnapshot { FilePath = path, FileExists = File.Exists(path) };
        if (!snap.FileExists) return snap;

        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch { return snap; }

        int members = -1, roles = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (members < 0 && Regex.IsMatch(t, @"^Members\s*:\s*$", RegexOptions.IgnoreCase)) members = i;
            if (roles < 0 && Regex.IsMatch(t, @"^Roles\s*:\s*$", RegexOptions.IgnoreCase)) roles = i;
        }
        snap.MembersHeaderIndex = members;
        if (members < 0) return snap;

        int last = members;
        for (int i = members + 1; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0) break;
            if (!trimmed.StartsWith("-")) break;
            var m = MemberRegex.Match(lines[i]);
            if (m.Success)
            {
                snap.Members.Add(new AdminMember
                {
                    Id = m.Groups["id"].Value.Trim(),
                    Role = m.Groups["role"].Value.Trim(),
                    LineIndex = i
                });
                last = i;
            }
        }
        snap.InsertIndex = last + 1;

        if (roles >= 0)
        {
            for (int i = roles + 1; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0) break;
                if (!trimmed.StartsWith("-")) break;
                var m = RoleListRegex.Match(lines[i]);
                if (m.Success)
                {
                    string r = m.Groups["role"].Value;
                    if (!snap.Roles.Contains(r, StringComparer.OrdinalIgnoreCase)) snap.Roles.Add(r);
                }
            }
        }
        foreach (var member in snap.Members)
            if (!snap.Roles.Contains(member.Role, StringComparer.OrdinalIgnoreCase)) snap.Roles.Add(member.Role);
        if (snap.Roles.Count == 0) snap.Roles.AddRange(new[] { "owner", "admin", "moderator" });
        return snap;
    }

    private static bool ValidId(string id) => Regex.IsMatch(id, @"^[^\s:]+$");
    private static bool ValidRole(string role) => Regex.IsMatch(role, @"^[A-Za-z0-9_.-]+$");

    /// <summary>Reads the current Permissions block for the custom-permission-level editor.</summary>
    public static List<AdminPermissionOption> ReadPermissions()
    {
        var result = new List<AdminPermissionOption>();
        try
        {
            string path = AppServices.Settings.RemoteAdminFile;
            if (!File.Exists(path)) return result;
            var lines = File.ReadAllLines(path);
            int start = FindHeader(lines, "Permissions");
            if (start < 0) return result;
            for (int i = start + 1; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0 || !t.StartsWith("-")) break;
                var m = PermissionRegex.Match(lines[i]);
                if (!m.Success) continue;
                string key = m.Groups["name"].Value;
                var roles = m.Groups["roles"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(x => x.Length > 0).ToList();
                result.Add(new AdminPermissionOption
                {
                    Key = key,
                    Label = PermissionLabels.TryGetValue(key, out string? label) ? label : key,
                    Roles = roles
                });
            }
        }
        catch { }
        return result;
    }

    /// <summary>Adds a complete custom permission level: badge settings, Roles entry and selected Permissions entries.</summary>
    public static AdminSaveResult AddPermissionLevel(string role, string badge, string color, bool cover, bool hidden,
        int kickPower, int requiredKickPower, IEnumerable<string> selectedPermissions)
    {
        role = role.Trim();
        badge = badge.Trim();
        color = color.Trim().ToLowerInvariant();
        if (!ValidRole(role) || role.Length < 2 || role.Length > 32) return Fail("等级名称需为 2–32 位英文、数字、下划线、点或连字符。");
        if (badge.Length == 0) badge = role.ToUpperInvariant();
        if (badge.Length > 40 || badge.Contains('\n') || badge.Contains('\r')) return Fail("徽章文字最多 40 个字符，不能包含换行。");
        string[] colors = { "none", "red", "green", "blue", "cyan", "yellow", "magenta", "orange", "white", "silver", "gray", "brown", "pink", "black" };
        if (!colors.Contains(color)) return Fail("颜色无效。可用：none / red / green / blue / cyan / yellow / magenta / orange / white / silver / gray / brown / pink / black。");
        if (kickPower < 0 || kickPower > 255 || requiredKickPower < 0 || requiredKickPower > 255) return Fail("踢人权重必须在 0–255 之间。");
        var snap = Read();
        if (!snap.FileExists) return Fail("找不到人员文本：" + snap.FilePath);
        if (snap.Roles.Any(r => r.Equals(role, StringComparison.OrdinalIgnoreCase))) return Fail("角色名已经存在：" + role);
        var permissionOptions = ReadPermissions();
        var chosen = new HashSet<string>(selectedPermissions ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var validNames = new HashSet<string>(permissionOptions.Select(x => x.Key), StringComparer.OrdinalIgnoreCase);
        chosen.RemoveWhere(x => !validNames.Contains(x));
        try
        {
            var lines = File.ReadAllLines(snap.FilePath).ToList();
            int rolesIdx = FindHeader(lines, "Roles");
            int permissionsIdx = FindHeader(lines, "Permissions");
            if (rolesIdx < 0 || permissionsIdx < 0) return Fail("人员文本中没有找到 Roles 或 Permissions 段。");
            int rolesEnd = rolesIdx + 1;
            while (rolesEnd < lines.Count && string.IsNullOrWhiteSpace(lines[rolesEnd])) rolesEnd++;
            while (rolesEnd < lines.Count && lines[rolesEnd].TrimStart().StartsWith("-")) rolesEnd++;
            for (int i = permissionsIdx + 1; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || !trimmed.StartsWith("-")) break;
                var m = PermissionRegex.Match(lines[i]);
                if (!m.Success) continue;
                if (!chosen.Contains(m.Groups["name"].Value)) continue;
                int open = lines[i].IndexOf('[');
                int close = lines[i].LastIndexOf(']');
                if (open < 0 || close < open) continue;
                string inside = lines[i].Substring(open + 1, close - open - 1).Trim();
                lines[i] = lines[i].Substring(0, open + 1) + (inside.Length == 0 ? role : inside + ", " + role) + lines[i].Substring(close);
            }
            lines.Insert(rolesEnd, " - " + role);
            var settings = new[]
            {
                role + "_badge: " + badge,
                role + "_color: " + color,
                role + "_cover: " + (cover ? "true" : "false"),
                role + "_hidden: " + (hidden ? "true" : "false"),
                role + "_kick_power: " + kickPower,
                role + "_required_kick_power: " + requiredKickPower,
                ""
            };
            lines.InsertRange(rolesIdx, settings);
            return Save(lines, $"新增自定义权限等级 {role}（权限 {chosen.Count} 项，徽章={badge}，颜色={color}，踢人权重={kickPower}/{requiredKickPower}）");
        }
        catch (Exception ex)
        {
            AppLogger.Error("新增自定义权限等级失败: " + ex.Message);
            return Fail("新增失败：" + ex.Message);
        }
    }

    private static int FindHeader(IList<string> lines, string name)
    {
        for (int i = 0; i < lines.Count; i++)
            if (Regex.IsMatch(lines[i].Trim(), "^" + name + @"\s*:\s*$", RegexOptions.IgnoreCase)) return i;
        return -1;
    }

    private static string BackupFile()
    {
        string dir = Path.Combine(AppServices.BackupsDir, "RemoteAdmin");
        Directory.CreateDirectory(dir);
        string backup = Path.Combine(dir, "config_remoteadmin_" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
        File.Copy(AppServices.Settings.RemoteAdminFile, backup, true);
        return backup;
    }

    private static void WriteWithBom(string[] lines)
    {
        string text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
        byte[] raw = File.ReadAllBytes(AppServices.Settings.RemoteAdminFile);
        bool bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
        File.WriteAllText(AppServices.Settings.RemoteAdminFile, text, new UTF8Encoding(bom));
    }

    public static AdminSaveResult AddMember(string id, string role)
    {
        id = id.Trim();
        role = role.Trim();
        if (!ValidId(id)) return Fail("人员 ID 格式无效：不能包含空格或冒号。示例：7656119...@steam");
        if (!ValidRole(role)) return Fail("角色名格式无效：只能使用字母、数字、下划线、点或连字符。");
        var snap = Read();
        if (!snap.FileExists) return Fail("找不到人员文本：" + snap.FilePath);
        if (snap.MembersHeaderIndex < 0) return Fail("人员文本中没有找到 Members: 段。");
        if (snap.Members.Any(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            return Fail("该 ID 已经在管理员名单里。要调整权限请直接修改它的角色。");

        var lines = File.ReadAllLines(snap.FilePath).ToList();
        int insert = Math.Clamp(snap.InsertIndex, 0, lines.Count);
        lines.Insert(insert, $" - {id}: {role}");
        return Save(lines, $"新增管理员 {id} → {role}");
    }

    public static AdminSaveResult ChangeRole(AdminMember member, string newRole)
    {
        newRole = newRole.Trim();
        if (!ValidRole(newRole)) return Fail("角色名格式无效。");
        var snap = Read();
        var current = snap.Members.FirstOrDefault(m => m.LineIndex == member.LineIndex && m.Id == member.Id);
        if (current == null) return Fail("该成员已经被改过，请刷新名单后重试。");
        if (current.Role.Equals(newRole, StringComparison.OrdinalIgnoreCase))
            return Fail("角色没有变化。");
        var lines = File.ReadAllLines(snap.FilePath).ToList();
        var m = MemberRegex.Match(lines[current.LineIndex]);
        if (!m.Success) return Fail("无法解析该成员行。");
        string prefix = lines[current.LineIndex][..m.Groups["role"].Index];
        lines[current.LineIndex] = prefix + newRole;
        return Save(lines, $"修改成员权限 {current.Id}: {current.Role} → {newRole}");
    }

    public static AdminSaveResult RemoveMember(AdminMember member)
    {
        var snap = Read();
        var current = snap.Members.FirstOrDefault(m => m.LineIndex == member.LineIndex && m.Id == member.Id);
        if (current == null) return Fail("该成员已经被改过，请刷新名单后重试。");
        var lines = File.ReadAllLines(snap.FilePath).ToList();
        lines.RemoveAt(current.LineIndex);
        return Save(lines, $"移除管理员 {current.Id}");
    }

    private static AdminSaveResult Save(List<string> lines, string description)
    {
        try
        {
            string backup = BackupFile();
            WriteWithBom(lines.ToArray());
            AppLogger.Warn("管理员名单已修改：" + description + "。备份=" + backup);
            return new AdminSaveResult
            {
                Success = true,
                BackupPath = backup,
                Message = "已写入服务器人员文本。通常需要重启服务器或让该玩家重新认证 Remote Admin 后生效。"
            };
        }
        catch (Exception ex)
        {
            AppLogger.Error("写入人员文本失败: " + ex.Message);
            return Fail("写入失败：" + ex.Message);
        }
    }

    private static AdminSaveResult Fail(string message) => new() { Success = false, Message = message };

    public const string WarningText =
        "【管理员权限操作警告】\n\n" +
        "本页面的“添加 / 升级 / 下权 / 移除”会直接修改服务器人员文本：\n" +
        "SCP Secret Laboratory\\config\\<端口>\\config_remoteadmin.txt 的 Members 段。\n\n" +
        "1. owner / admin 等角色会获得服务器管理权力，可能包括：封禁、踢出、强制角色、回合控制、\n" +
        "   读取管理信息、ServerConsoleCommands（控制台指令）等。\n" +
        "2. 本软件会使用文件读写权限来修改该文本，并在每次写入前自动备份到软件数据目录：\n" +
        "   Data\\Backups\\RemoteAdmin\\（可用「环境设置 → 打开数据目录」找到）\n" +
        "3. 请只给信任的账号授权。给玩家“升级”或“下权”前请确认账号确实是对应的服务器账号。\n" +
        "4. 本软件不联网替主人判断对方身份，也不会替你自动授予任何人；所有改动都要主人亲手确认。\n" +
        "5. 权限修改通常需要重启服务器，或让该玩家重新认证 Remote Admin 后生效。\n\n" +
        "如果你不清楚某个角色的全部权限，请先查看 config_remoteadmin.txt 的 Permissions 段再操作。";
}
