using System.IO.Compression;
using System.Text.Json;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public sealed class ZipPreview
{
    public bool Valid { get; set; }
    public string Error { get; set; } = "";
    public int FileCount { get; set; }
    public long TotalBytes { get; set; }
    public string RootHint { get; set; } = "";
    public List<string> DllNames { get; set; } = new();
    public int NewFiles { get; set; }
    public int ExistingFiles { get; set; }
}

public sealed class StagedImportInfo
{
    public bool Success { get; set; }
    public string Error { get; set; } = "";
    public string ArchivePath { get; set; } = "";
    public string ArchiveName { get; set; } = "";
    public string StageDir { get; set; } = "";
    public string PackageRoot { get; set; } = "";
    public int FileCount { get; set; }
    public ZipPreview Preview { get; set; } = new();
    public List<string> DllPaths { get; set; } = new();
    public List<string> DllNames { get; set; } = new();
}

public static class ImportService
{
    public const long MaxUncompressedBytes = 1024L * 1024 * 1024;
    public const int MaxEntries = 8000;

    private static string SafeZipName(string name)
    {
        var chars = name.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_').ToArray();
        return new string(chars);
    }

    private static bool IsIgnored(string rel)
        => rel.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
           || rel.EndsWith("/.DS_Store", StringComparison.OrdinalIgnoreCase);

    private static string? SafeDestination(string root, string normalizedRelative)
    {
        if (string.IsNullOrWhiteSpace(normalizedRelative)) return null;
        if (Path.IsPathRooted(normalizedRelative) || normalizedRelative.Contains(':')) return null;
        var parts = normalizedRelative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(p => p is "." or "..")) return null;
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
        if (!full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) return null;
        return full;
    }

    public static ZipPreview Preview(string zipPath)
    {
        var preview = new ZipPreview();
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            long total = 0;
            var rels = new List<string>();
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue; // directory
                string rel = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (IsIgnored(rel)) continue;
                if (entry.Length > MaxUncompressedBytes || archive.Entries.Count > MaxEntries)
                    throw new InvalidDataException("压缩包过大（防御性限制）");
                if (SafeDestination(@"C:\__endfield_check", rel) == null)
                    throw new InvalidDataException("压缩包包含不安全的路径：" + entry.FullName);
                total += entry.Length;
                if (total > MaxUncompressedBytes) throw new InvalidDataException("解压后超过 1GB，已拒绝");
                rels.Add(rel);
            }
            preview.FileCount = rels.Count;
            preview.TotalBytes = total;
            var tops = rels.Select(r => r.Split('/')[0]).Distinct().ToList();
            preview.RootHint = tops.Count == 1 && rels.All(r => r.Contains('/'))
                ? tops[0] + " /" : "压缩包根目录";
            preview.DllNames = rels.Where(r => r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName).Where(x => x != null).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList()!;
            var roots = rels.Select(TopFolder).Distinct().ToList();
            string sourceRoot = roots.Count == 1 && rels.All(r => r.Contains('/'))
                ? roots[0] : "";
            foreach (string rel in rels)
            {
                string inside = sourceRoot.Length > 0 ? rel[(sourceRoot.Length + 1)..] : rel;
                string target = Path.Combine(AppServices.PluginDir, inside);
                if (File.Exists(target)) preview.ExistingFiles++; else preview.NewFiles++;
            }
            preview.Valid = true;
        }
        catch (Exception ex)
        {
            preview.Valid = false;
            preview.Error = ex.Message;
        }
        return preview;
    }

    private static string TopFolder(string rel)
    {
        int i = rel.IndexOf('/');
        return i < 0 ? "" : rel[..i];
    }

    /// <summary>
    /// 固定插件流水线第 2 步：只校验并解压到独立暂存区，不写入服务器插件目录。
    /// 后续必须先对这里的 DLL 做离线测试；测试通过后才允许安装。
    /// </summary>
    public static StagedImportInfo ExtractToStage(string zipPath, Action<string>? report = null)
    {
        report ??= _ => { };
        var info = new StagedImportInfo { ArchivePath = zipPath, ArchiveName = Path.GetFileName(zipPath) };
        try
        {
            report("正在校验并解压压缩包到暂存区…");
            info.Preview = Preview(zipPath);
            if (!info.Preview.Valid) throw new InvalidDataException(info.Preview.Error);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string stage = Path.Combine(AppServices.StagingDir, stamp + "_" + SafeZipName(Path.GetFileNameWithoutExtension(zipPath)));
            Directory.CreateDirectory(stage);
            var rels = new List<string>();
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string rel = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (IsIgnored(rel)) continue;
                    string? destination = SafeDestination(stage, rel);
                    if (destination == null) throw new InvalidDataException("不安全路径：" + entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                    rels.Add(rel);
                }
            }
            info.StageDir = stage;
            info.FileCount = rels.Count;
            report($"已解压 {rels.Count} 个文件到暂存区");
            string[] topParts = rels.Select(r => r.Split('/')[0]).Distinct().ToArray();
            bool singleRoot = topParts.Length == 1 && rels.All(r => r.Contains('/'));
            info.PackageRoot = singleRoot ? Path.Combine(stage, topParts[0]) : stage;
            info.DllPaths = Directory.GetFiles(info.PackageRoot, "*.dll", SearchOption.AllDirectories).OrderBy(x => x).ToList();
            info.DllNames = info.DllPaths.Select(Path.GetFileName).Where(x => x != null).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (info.DllPaths.Count == 0)
            {
                info.Error = "压缩包已解压，但没有找到 .dll。它可能是源码包或资源包，不能作为插件测试和安装。";
                report(info.Error);
                return info;
            }
            info.Success = true;
            return info;
        }
        catch (Exception ex)
        {
            info.Error = ex.Message;
            report("解压失败：" + ex.Message);
            try { AppLogger.Error("插件流水线解压失败: " + ex.Message); } catch { }
            return info;
        }
    }

    public static ImportRecord ImportArchive(string zipPath, Action<string>? report = null)
    {
        report ??= _ => { };
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        string archiveName = Path.GetFileName(zipPath);
        string stage = Path.Combine(AppServices.StagingDir, stamp + "_" + SafeZipName(Path.GetFileNameWithoutExtension(zipPath)));
        var record = new ImportRecord
        {
            Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ArchiveName = archiveName,
            ArchivePath = zipPath,
            ExtractedTo = stage,
            Success = false
        };
        try
        {
            report("正在校验压缩包…");
            var preview = Preview(zipPath);
            if (!preview.Valid) throw new InvalidDataException(preview.Error);
            Directory.CreateDirectory(stage);

            var rels = new List<string>();
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string rel = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (IsIgnored(rel)) continue;
                    string? destination = SafeDestination(stage, rel);
                    if (destination == null) throw new InvalidDataException("不安全路径：" + entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                    rels.Add(rel);
                }
            }
            report($"已解压 {rels.Count} 个文件到暂存区");

            string[] topParts = rels.Select(r => r.Split('/')[0]).Distinct().ToArray();
            bool singleRoot = topParts.Length == 1 && rels.All(r => r.Contains('/'));
            string packageRoot = singleRoot ? Path.Combine(stage, topParts[0]) : stage;
            var dlls = Directory.GetFiles(packageRoot, "*.dll", SearchOption.AllDirectories);
            record.Dlls = dlls.Select(Path.GetFileName).Where(x => x != null).Cast<string>().OrderBy(x => x).ToList();
            if (dlls.Length == 0)
            {
                record.Message = "压缩包已解压到暂存区，但没有找到 .dll。它可能是源码包，不能直接作为插件安装。";
                report(record.Message);
                return record;
            }

            Directory.CreateDirectory(AppServices.PluginDir);
            record.BackupDir = Path.Combine(AppServices.BackupsDir, "Imports", stamp);
            foreach (string source in Directory.GetFiles(packageRoot, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(packageRoot, source);
                string dest = Path.Combine(AppServices.PluginDir, rel);
                string? check = SafeDestination(AppServices.PluginDir, rel.Replace('\\', '/'));
                if (check == null) throw new InvalidDataException("非法目标路径：" + rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (File.Exists(dest))
                {
                    string backup = Path.Combine(record.BackupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Copy(dest, backup, true);
                    record.OverwrittenCount++;
                }
                File.Copy(source, dest, true);
                record.FileCount++;
            }
            record.Success = true;
            record.Message = $"已安装 {record.FileCount} 个文件（{record.Dlls.Count} 个 DLL）。重启服务器后生效。";
            report(record.Message);
            AppLogger.Info($"压缩包安装：{archiveName} → {record.FileCount} 个文件；DLL={string.Join(", ", record.Dlls)}；覆盖={record.OverwrittenCount}");

            var list = GetImports();
            list.Insert(0, record);
            if (list.Count > 30) list = list.Take(30).ToList();
            File.WriteAllText(AppServices.ImportsPath, JsonSerializer.Serialize(list, AppServices.JsonOptions));
            return record;
        }
        catch (Exception ex)
        {
            record.Message = "解压/安装失败：" + ex.Message;
            AppLogger.Error("压缩包安装失败: " + record.Message);
            report(record.Message);
            return record;
        }
    }

    public static List<ImportRecord> GetImports()
    {
        try
        {
            if (!File.Exists(AppServices.ImportsPath)) return new List<ImportRecord>();
            return JsonSerializer.Deserialize<List<ImportRecord>>(File.ReadAllText(AppServices.ImportsPath)) ?? new();
        }
        catch { return new List<ImportRecord>(); }
    }

    public static HashSet<string> GetImportedDllNames()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rec in GetImports())
            foreach (string dll in rec.Dlls) result.Add(dll);
        return result;
    }
}
