namespace EndfieldIndustry.Models;

public sealed class AdminPermissionOption
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public bool IsSelected { get; set; }
    public List<string> Roles { get; set; } = new();
}
