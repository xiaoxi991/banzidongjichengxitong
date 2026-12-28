using System.Text.Json.Serialization;

namespace EndfieldIndustry.Models;

/// <summary>Persistent settings. Blank distribution: owner-specific paths are empty until the new owner fills them in.</summary>
public sealed class AppSettings
{
    public string LabApiRoot { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SCP Secret Laboratory", "LabAPI");

    public int Port { get; set; } = 7777;

    public string ServerRoot { get; set; } = "";

    public string RestartTaskName { get; set; } = "";
    public bool AutoRefreshLogs { get; set; } = true;
    public bool AutoBackupEnabled { get; set; } = false;
    public double AutoBackupHours { get; set; } = 3;
    public bool HasSeenTutorial { get; set; } = false;
    public bool EnvironmentSetupConfirmed { get; set; } = false;

    [JsonIgnore] public string PluginDir => Path.Combine(LabApiRoot, "plugins", Port.ToString());
    [JsonIgnore] public string ConfigDir => Path.Combine(LabApiRoot, "configs", Port.ToString());
    [JsonIgnore] public string ManagedDir => Path.Combine(ServerRoot, "SCPSL_Data", "Managed");
    [JsonIgnore] public string ManagedLabApiDll => Path.Combine(ManagedDir, "LabAPI.dll");
    [JsonIgnore] public string ScpConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SCP Secret Laboratory", "config", Port.ToString());
    [JsonIgnore] public string RemoteAdminFile => Path.Combine(ScpConfigDir, "config_remoteadmin.txt");
    [JsonIgnore] public string LocalAdminLogDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SCP Secret Laboratory", "LocalAdminLogs", Port.ToString());

    [JsonIgnore]
    public bool LooksUsable => Directory.Exists(LabApiRoot) &&
                               File.Exists(Path.Combine(ManagedDir, "LabAPI.dll"));
}
