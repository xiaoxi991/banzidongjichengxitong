using System.Diagnostics;
using System.Security.Principal;

namespace EndfieldIndustry.Services;

/// <summary>
/// The app must not stay elevated. On this built-in Administrator account Explorer itself runs
/// with the administrator group enabled, so we use Windows' built-in restricted-token launcher
/// (runas /trustlevel:0x20000 = Basic User) to re-open the app without administrator rights.
/// </summary>
public static class PrivilegeGuard
{
    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return true; }
    }

    public static bool TryRelaunchWithRestrictedToken(out string error)
    {
        error = "";
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) { error = "无法定位软件主程序。"; return false; }
            string runas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "runas.exe");
            var psi = new ProcessStartInfo(runas)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = AppContext.BaseDirectory,
                Arguments = "/trustlevel:0x20000 \"" + exe + "\""
            };
            using var p = Process.Start(psi);
            if (p == null) { error = "系统没有启动权限切换进程。"; return false; }
            if (!p.WaitForExit(8000)) { error = "权限切换进程超时。"; return false; }
            if (p.ExitCode != 0) { error = "系统拒绝创建普通权限进程，错误码 " + p.ExitCode; return false; }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
