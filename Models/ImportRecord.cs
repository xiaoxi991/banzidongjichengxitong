namespace EndfieldIndustry.Models;

public sealed class ImportRecord
{
    public string Time { get; set; } = "";
    public string ArchiveName { get; set; } = "";
    public string ArchivePath { get; set; } = "";
    public string ExtractedTo { get; set; } = "";
    public string BackupDir { get; set; } = "";
    public bool Success { get; set; }
    public int FileCount { get; set; }
    public int OverwrittenCount { get; set; }
    public List<string> Dlls { get; set; } = new();
    public string Message { get; set; } = "";
}
