using System.Globalization;
using System.Text;
using System.Text.Json;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

public sealed class LiveServerStatus
{
    public string UpdatedAt { get; set; } = "";
    public int PlayerCount { get; set; }
    public int MaxPlayers { get; set; }
    public int AlivePlayers { get; set; }
    public double Tps { get; set; }
    public double RttMs { get; set; }
    public bool RoundStarted { get; set; }
    public bool RoundInProgress { get; set; }
    public double RoundSeconds { get; set; }
    public DateTime Stamp { get; set; }
    public bool IsFresh => (DateTime.Now - Stamp).TotalSeconds < 15;
    public string RoundText
    {
        get
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, RoundSeconds));
            return ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }
    }
    public string TpsText => Tps.ToString("F0", CultureInfo.InvariantCulture);
    public string RttText => RttMs.ToString("F0", CultureInfo.InvariantCulture) + " ms";
}

public sealed class AuditRecord
{
    public string Time { get; set; } = "";
    public string Sender { get; set; } = "";
    public string Command { get; set; } = "";
    public string Args { get; set; } = "";
    public string Type { get; set; } = "";
    public string Kind { get; set; } = "command";
    public bool Success { get; set; }
    public string Response { get; set; } = "";
    public string KindText => Kind == "spawn" ? "生成 / 给予" : "指令";
    /// <summary>操作者列只显示中文。接口数据里的 RemoteAdmin.PlayerCommandSender 等类名不直接给用户看。</summary>
    public string SenderType
    {
        get
        {
            string raw = (Sender ?? "").Trim();
            string type = (Type ?? "").Trim();
            if (raw.Length > 0)
            {
                if (raw.IndexOf("ServerConsole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    raw.IndexOf("Console", StringComparison.OrdinalIgnoreCase) >= 0) return "服务器控制台";
                if (raw.IndexOf("PlayerCommandSender", StringComparison.OrdinalIgnoreCase) >= 0) return "远程管理员";
                if (raw.IndexOf("Rcon", StringComparison.OrdinalIgnoreCase) >= 0) return "RCON 控制台";
                if (raw.IndexOf("Client", StringComparison.OrdinalIgnoreCase) >= 0) return "客户端";
                if (raw.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0) return "玩家";
                if (raw.IndexOf("Dummy", StringComparison.OrdinalIgnoreCase) >= 0) return "本地系统";
            }
            switch (type.ToLowerInvariant())
            {
                case "remoteadmin": return "远程管理员";
                case "serverconsole":
                case "console": return "服务器控制台";
                case "rc":
                case "rcon": return "RCON 控制台";
                case "client": return "客户端";
            }
            return "未知操作者";
        }
    }
    public string ResultText => Success ? "成功" : "失败";
}

public sealed class BanEntry
{
    public string BanKind { get; set; } = "用户ID"; // 用户ID / IP
    public string OriginalName { get; set; } = "";
    public string Id { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string IssuedText { get; set; } = "";
    public string ExpiresText { get; set; } = "";
    public string StatusText { get; set; } = "";
    public long ExpiresTicks { get; set; }
    public long IssuedTicks { get; set; }
    public bool Expired { get; set; }
}

public static class MonitorService
{
    public static string MonitorDir => Path.Combine(AppServices.ConfigDir, "EndfieldMonitor");
    public static string StatusPath => Path.Combine(MonitorDir, "status.json");
    public static string AuditPath => Path.Combine(MonitorDir, "audit.jsonl");
    public static string UnbanRequestPath => Path.Combine(MonitorDir, "unban_request.txt");
    public static string UnbanResultPath => Path.Combine(MonitorDir, "unban_result.txt");
    public static string UserIdBansPath => Path.Combine(AppServices.Settings.ScpConfigDir, "UserIdBans.txt");
    public static string IpBansPath => Path.Combine(AppServices.Settings.ScpConfigDir, "IpBans.txt");

    public static string ReadSharedText(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    public static LiveServerStatus? ReadStatus()
    {
        try
        {
            if (!File.Exists(StatusPath)) return null;
            using var doc = JsonDocument.Parse(ReadSharedText(StatusPath));
            var r = doc.RootElement;
            var s = new LiveServerStatus();
            if (r.TryGetProperty("updatedAt", out var u)) s.UpdatedAt = u.GetString() ?? "";
            if (r.TryGetProperty("playerCount", out var pc)) s.PlayerCount = pc.GetInt32();
            if (r.TryGetProperty("maxPlayers", out var mp)) s.MaxPlayers = mp.GetInt32();
            if (r.TryGetProperty("alivePlayers", out var ap)) s.AlivePlayers = ap.GetInt32();
            if (r.TryGetProperty("tps", out var tp)) s.Tps = tp.GetDouble();
            if (r.TryGetProperty("rttMs", out var rt)) s.RttMs = rt.GetDouble();
            if (r.TryGetProperty("roundStarted", out var rs)) s.RoundStarted = rs.GetBoolean();
            if (r.TryGetProperty("roundInProgress", out var ri)) s.RoundInProgress = ri.GetBoolean();
            if (r.TryGetProperty("roundSeconds", out var rsu)) s.RoundSeconds = rsu.GetDouble();
            if (DateTime.TryParseExact(s.UpdatedAt, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var st)) s.Stamp = st;
            return s;
        }
        catch { return null; }
    }

    public static List<AuditRecord> ReadAudit(int max = 250)
    {
        var list = new List<AuditRecord>();
        try
        {
            if (!File.Exists(AuditPath)) return list;
            var lines = LogService.ReadLinesShared(AuditPath, max);
            foreach (var raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(raw);
                    var r = doc.RootElement;
                    var a = new AuditRecord();
                    if (r.TryGetProperty("time", out var v)) a.Time = v.GetString() ?? "";
                    if (r.TryGetProperty("sender", out v)) a.Sender = v.GetString() ?? "";
                    if (r.TryGetProperty("command", out v)) a.Command = v.GetString() ?? "";
                    if (r.TryGetProperty("args", out v)) a.Args = v.GetString() ?? "";
                    if (r.TryGetProperty("type", out v)) a.Type = v.GetString() ?? "";
                    if (r.TryGetProperty("kind", out v)) a.Kind = v.GetString() ?? "command";
                    if (r.TryGetProperty("success", out v)) a.Success = v.ValueKind == JsonValueKind.True;
                    if (r.TryGetProperty("response", out v)) a.Response = v.GetString() ?? "";
                    list.Add(a);
                }
                catch { }
            }
            list.Reverse();
        }
        catch { }
        return list;
    }

    static string TicksText(long ticks, bool expiry)
    {
        if (expiry && (ticks <= 0 || ticks >= DateTime.MaxValue.Ticks - 1)) return "永久";
        try
        {
            if (ticks <= 0) return "—";
            return new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        }
        catch { return ticks.ToString(); }
    }

    private static void ParseBanFile(string path, string kind, List<BanEntry> target)
    {
        try
        {
            if (!File.Exists(path)) return;
            foreach (var raw in LogService.ReadLinesShared(path, 2000))
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var p = raw.Split(';');
                if (p.Length < 6) continue;
                long exp = 0, iss = 0;
                long.TryParse(p[2].Trim(), out exp);
                long.TryParse(p[5].Trim(), out iss);
                var b = new BanEntry
                {
                    BanKind = kind, OriginalName = p[0].Trim(), Id = p[1].Trim(), ExpiresTicks = exp,
                    Reason = p[3].Trim(), Issuer = p[4].Trim(), IssuedTicks = iss
                };
                b.IssuedText = TicksText(iss, false);
                b.ExpiresText = TicksText(exp, true);
                b.Expired = exp > 0 && exp < DateTime.UtcNow.Ticks;
                b.StatusText = b.Expired ? "已过期" : "生效中";
                target.Add(b);
            }
        }
        catch { }
    }

    public static List<BanEntry> ReadBans()
    {
        var list = new List<BanEntry>();
        ParseBanFile(UserIdBansPath, "用户ID", list);
        ParseBanFile(IpBansPath, "IP", list);
        return list.OrderByDescending(b => b.IssuedTicks).ToList();
    }

    public static string Unban(BanEntry b)
    {
        try
        {
            if (AppServices.IsServerRunning())
            {
                try { if (File.Exists(UnbanResultPath)) File.Delete(UnbanResultPath); } catch { }
                Directory.CreateDirectory(MonitorDir);
                string typ = b.BanKind == "IP" ? "ip" : "uid";
                File.WriteAllText(UnbanRequestPath, typ + "|" + b.Id, new UTF8Encoding(false));
                for (int i = 0; i < 25; i++)
                {
                    Thread.Sleep(200);
                    if (!File.Exists(UnbanResultPath)) continue;
                    try
                    {
                        string res = ReadSharedText(UnbanResultPath).Trim();
                        if (res.StartsWith("OK|"))
                        {
                            AppLogger.Info("已通过服务器插件解除封禁: " + b.BanKind + " " + b.Id + " (" + b.Reason + ")");
                            return "已解除封禁：" + b.OriginalName + "（" + b.Id + "）";
                        }
                        if (res.StartsWith("FAIL|"))
                        {
                            return "服务器未找到该封禁记录（可能已过期/已被解除）：" + res;
                        }
                    }
                    catch { }
                }
                return "已发出解除请求，但服务器未返回结果（插件可能未加载）。可重启服务器后重试。";
            }
            else
            {
                string path = b.BanKind == "IP" ? IpBansPath : UserIdBansPath;
                if (!File.Exists(path)) return "找不到封禁文件：" + path;
                var lines = File.ReadAllLines(path);
                var kept = new List<string>();
                int removed = 0;
                foreach (var line in lines)
                {
                    var p = line.Split(';');
                    if (p.Length >= 2 && p[1].Trim() == b.Id) { removed++; continue; }
                    kept.Add(line);
                }
                if (removed == 0) return "封禁文件中已找不到该记录。";
                string bdir = Path.Combine(AppServices.BackupsDir, "Bans");
                Directory.CreateDirectory(bdir);
                File.Copy(path, Path.Combine(bdir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + Path.GetFileName(path)), true);
                File.WriteAllLines(path, kept, new UTF8Encoding(false));
                AppLogger.Info("已从封禁文件移除: " + b.BanKind + " " + b.Id);
                return "已从封禁文件移除（服务器当前未运行，重启后生效）。";
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("解除封禁失败: " + ex.Message);
            return "解除封禁失败：" + ex.Message;
        }
    }
}
