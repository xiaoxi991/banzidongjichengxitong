using System.Text;

namespace EndfieldIndustry.Services;

public static class AppLogger
{
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    public static void Write(string level, string message)
    {
        try
        {
            Directory.CreateDirectory(AppServices.LogsDir);
            string line = $"{DateTime.Now:HH:mm:ss} [{level}] {message}";
            lock (Gate)
                File.AppendAllText(AppServices.AppLogPath, line + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }
}
