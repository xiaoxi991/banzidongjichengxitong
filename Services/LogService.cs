using System.Text;
using System.Text.RegularExpressions;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public sealed class LogBundle
{
    public List<LogLine> Lines { get; set; } = new();
    public string LatestServerLog { get; set; } = "";
    public string LatestTestLog { get; set; } = "";
}

public static class LogService
{
    private static readonly Regex ServerLine = new(@"^\[(?<ts>[^\]]+)\]\s*(?<msg>.*)$", RegexOptions.Compiled);
    private static readonly Regex ShortTimeLine = new(@"^(?<ts>\d{1,2}:\d{2}:\d{2})\s+(?<msg>.*)$", RegexOptions.Compiled);

    public static string[] ReadLinesShared(string path, int maxTail = int.MaxValue)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>();
        string? line;
        while ((line = sr.ReadLine()) != null)
        {
            lines.Add(line);
            if (lines.Count > maxTail * 2) lines.RemoveRange(0, lines.Count - maxTail);
        }
        if (lines.Count > maxTail) lines.RemoveRange(0, lines.Count - maxTail);
        return lines.ToArray();
    }

    public static string FindLatestServerLog()
    {
        try
        {
            return Directory.GetFiles(AppServices.Settings.LocalAdminLogDir, "LocalAdmin Log *.txt")
                .OrderByDescending(File.GetLastWriteTime)
                .FirstOrDefault() ?? "";
        }
        catch { return ""; }
    }

    public static string FindLatestTestLog()
    {
        try
        {
            if (!Directory.Exists(AppServices.OfflineTestsDir)) return "";
            return Directory.GetFiles(AppServices.OfflineTestsDir, "test.log", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTime)
                .FirstOrDefault() ?? "";
        }
        catch { return ""; }
    }

    private static LogLine Parse(string source, string raw, bool serverFormat)
    {
        string ts = "", msg = raw;
        if (serverFormat)
        {
            var m = ServerLine.Match(raw);
            if (m.Success)
            {
                ts = FormatTime(m.Groups["ts"].Value);
                msg = m.Groups["msg"].Value;
            }
        }
        else
        {
            var m = ShortTimeLine.Match(raw);
            if (m.Success)
            {
                ts = m.Groups["ts"].Value;
                msg = m.Groups["msg"].Value;
            }
        }
        var sev = LogAnalyzer.Classify(msg, out string note);
        return new LogLine { Source = source, Timestamp = ts, Message = msg, Raw = raw, Severity = sev, Annotation = note };
    }

    private static string FormatTime(string raw)
    {
        if (DateTimeOffset.TryParse(raw, out var dto)) return dto.ToString("HH:mm:ss");
        return raw.Length > 19 ? raw[11..19] : raw;
    }

    public static LogBundle ReadAll()
    {
        var bundle = new LogBundle();
        bundle.LatestServerLog = FindLatestServerLog();
        bundle.LatestTestLog = FindLatestTestLog();

        // newest files at the bottom
        try
        {
            if (File.Exists(AppServices.AppLogPath))
                foreach (var raw in ReadLinesShared(AppServices.AppLogPath, 500))
                    bundle.Lines.Add(Parse("软件", raw, false));
        }
        catch { }

        if (!string.IsNullOrEmpty(bundle.LatestTestLog))
        {
            try
            {
                foreach (var raw in ReadLinesShared(bundle.LatestTestLog, 1500))
                    bundle.Lines.Add(Parse("离线测试", raw, false));
            }
            catch { }
        }

        if (!string.IsNullOrEmpty(bundle.LatestServerLog))
        {
            try
            {
                foreach (var raw in ReadLinesShared(bundle.LatestServerLog, 1300))
                    bundle.Lines.Add(Parse("服务器", raw, true));
            }
            catch { }
        }

        bundle.Lines = bundle.Lines.OrderBy(x => TimeSortKey(x)).ToList();
        return bundle;
    }

    public static (string fp, string serverPath, string testPath) ReadBundlePathsOnly()
    {
        string server = FindLatestServerLog();
        string test = FindLatestTestLog();
        string stamp = "";
        foreach (string p in new[] { server, test, AppServices.AppLogPath })
        {
            try
            {
                var fi = new FileInfo(p);
                if (fi.Exists) stamp += $"{p}:{fi.Length}:{fi.LastWriteTimeUtc.Ticks};";
            }
            catch { }
        }
        return (stamp, server, test);
    }

    private static string TimeSortKey(LogLine line)
    {
        // Entries from the server use only time-of-day; keep their original order
        // when timestamps are missing rather than throwing them away.
        return string.IsNullOrEmpty(line.Timestamp) ? "99:99:99" : line.Timestamp;
    }
}
