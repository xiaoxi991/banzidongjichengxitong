using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

/// <summary>Same-LAN bridge for the Android companion. Token-protected, started only with the desktop app.</summary>
public static class PhoneBridgeService
{
    public sealed class BridgeConfig { public int Port { get; set; } = 17666; public string PairCode { get; set; } = ""; }
    private static TcpListener? _listener;
    private static CancellationTokenSource? _cts;
    private static BridgeConfig _config = new();
    private static string ConfigPath => Path.Combine(AppServices.DataDir, "phone_bridge.json");
    public static bool IsRunning => _listener != null;
    public static int Port => _config.Port;
    public static string PairCode => _config.PairCode;
    private static readonly JsonSerializerOptions JsonOpts = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly object _authGate = new();
    private static int _badCodeCount;
    private static DateTime _authBlockedUntil = DateTime.MinValue;

    private static void RecordBadPairCode()
    {
        lock (_authGate)
        {
            if (DateTime.UtcNow < _authBlockedUntil) return;
            _badCodeCount++;
            if (_badCodeCount >= 15)
            {
                _authBlockedUntil = DateTime.UtcNow.AddMinutes(5);
                _badCodeCount = 0;
                try { AppLogger.Warn("手机端桥接：配对码连续错误达到 15 次，已暂停 API 访问 5 分钟"); } catch { }
            }
        }
    }

    public static List<string> GetLanUrls()
    {
        var urls = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        urls.Add("http://" + ua.Address + ":" + Port);
            }
        }
        catch { }
        if (urls.Count == 0) urls.Add("http://127.0.0.1:" + Port);
        return urls;
    }

    public static void Start()
    {
        if (_listener != null) return;
        try
        {
            Directory.CreateDirectory(AppServices.DataDir);
            _config = File.Exists(ConfigPath) ? JsonSerializer.Deserialize<BridgeConfig>(File.ReadAllText(ConfigPath)) ?? new BridgeConfig() : new BridgeConfig();
            if (_config.Port < 1024 || _config.Port > 65535) _config.Port = 17666;
            if (string.IsNullOrEmpty(_config.PairCode)) _config.PairCode = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            _listener = new TcpListener(IPAddress.Any, _config.Port);
            _listener.Start();
            _cts = new CancellationTokenSource();
            _ = AcceptLoopAsync(_cts.Token);
            AppLogger.Info($"手机端桥接已启动：{string.Join(", ", GetLanUrls())} · 配对码 {_config.PairCode}");
        }
        catch (Exception ex) { AppLogger.Error("手机端桥接启动失败：" + ex.Message); _listener = null; }
    }

    public static void Stop()
    {
        try { _cts?.Cancel(); _listener?.Stop(); } catch { }
        _listener = null; _cts = null;
    }

    private static async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleAsync(client, ct), ct);
            }
            catch { if (ct.IsCancellationRequested) break; await Task.Delay(100, ct); }
        }
    }

    private static async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            using (client)
            {
                using var s = client.GetStream();
                var buf = new byte[8192];
                using var ms = new MemoryStream();
                while (ms.Length < 524288)
                {
                    int n = await s.ReadAsync(buf, ct);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                    if (Encoding.ASCII.GetString(ms.ToArray()).Contains("\r\n\r\n")) break;
                }
                byte[] rawRequest = ms.ToArray();
                string rawText = Encoding.Latin1.GetString(rawRequest);
                int headerEnd = rawText.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headerEnd < 0) return;
                string head = rawText.Substring(0, headerEnd);
                string[] headerLines = head.Split("\r\n");
                string first = headerLines[0].Trim();
                string httpMethod = first.Split(' ').Length > 0 ? first.Split(' ')[0] : "";
                string target = first.Split(' ').Length > 1 ? first.Split(' ')[1] : "/";
                int contentLength = 0;
                foreach (string hl in headerLines.Skip(1))
                    if (hl.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(hl[(hl.IndexOf(':') + 1)..].Trim(), out contentLength);
                const int maxBodyBytes = 200 * 1024 * 1024;
                if (contentLength < 0 || contentLength > maxBodyBytes)
                {
                    await Reply(s, 413, "{\"ok\":false,\"error\":\"上传文件过大，最大 200MB\"}");
                    return;
                }
                using var bodyStream = new MemoryStream();
                bodyStream.Write(rawRequest, headerEnd + 4, rawRequest.Length - headerEnd - 4);
                while (bodyStream.Length < contentLength)
                {
                    int nn = await s.ReadAsync(buf, ct);
                    if (nn <= 0) break;
                    bodyStream.Write(buf, 0, nn);
                }
                byte[] requestBodyBytes = bodyStream.ToArray();
                if (requestBodyBytes.Length > contentLength) Array.Resize(ref requestBodyBytes, contentLength);
                string requestBody = Encoding.UTF8.GetString(requestBodyBytes);
                string path = target.Split('?')[0];
                var q = new Dictionary<string, string>();
                if (target.Contains('?'))
                    foreach (var part in target[(target.IndexOf('?') + 1)..].Split('&'))
                    {
                        var kv = part.Split('=', 2);
                        q[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
                    }
                if (path == "/api/ping")
                    await Reply(s, 200, "{\"ok\":true,\"app\":\"终末地工业半自动集成系统\",\"bridge\":1}");
                else if (path.StartsWith("/api/"))
                {
                    bool authBlocked;
                    lock (_authGate) authBlocked = DateTime.UtcNow < _authBlockedUntil;
                    if (authBlocked)
                    {
                        await Reply(s, 429, "{\"ok\":false,\"error\":\"配对码错误次数过多，请稍后再试\"}");
                        return;
                    }
                    if (!q.TryGetValue("code", out string? code) || code != _config.PairCode)
                    {
                        RecordBadPairCode();
                        await Reply(s, 403, "{\"ok\":false,\"error\":\"配对码错误\"}");
                        return;
                    }
                    lock (_authGate) _badCodeCount = 0;
                    if (path == "/api/status")
                    {
                        bool running = AppServices.IsServerRunning();
                        int plugins = 0; try { plugins = PluginService.Scan().Plugins.Count; } catch { }
                        var payload = new { ok = true, serverRunning = running, serverPort = AppServices.Settings.Port, plugins, version = "1.0.0", time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
                        await Reply(s, 200, JsonSerializer.Serialize(payload, JsonOpts));
                    }
                    else if (path == "/api/overview")
                    {
                        var plugins = PluginService.Scan().Plugins;
                        var live = MonitorService.ReadStatus();
                        var titles = CustomTitleService.Load().Titles;
                        var payload = new
                        {
                            ok = true, serverRunning = AppServices.IsServerRunning(), serverPort = AppServices.Settings.Port,
                            players = live?.PlayerCount ?? 0, maxPlayers = live?.MaxPlayers ?? 0, tps = live?.Tps ?? 0,
                            plugins = plugins.Count, pluginsEnabled = plugins.Count(p => p.IsEnabled),
                            titles = titles.Count, titlesEnabled = titles.Count(t => t.Enabled),
                            version = "1.0.0", time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                        };
                        await Reply(s, 200, JsonSerializer.Serialize(payload, JsonOpts));
                    }
                    else if (path == "/api/plugins")
                    {
                        var plugins = PluginService.Scan().Plugins.Select(p => new
                        {
                            fileName = p.FileName, displayName = p.DisplayName, version = p.VersionText,
                            enabled = p.IsEnabled, status = p.StatusText, hasProperties = p.HasProperties,
                            propertiesPath = p.PropertiesPath, kind = p.KindText
                        }).ToList();
                        await Reply(s, 200, JsonSerializer.Serialize(new { ok = true, plugins }, JsonOpts));
                    }
                    else if (path == "/api/monitor")
                    {
                        var payload = new { ok = true, status = MonitorService.ReadStatus(), audit = MonitorService.ReadAudit(80), bans = MonitorService.ReadBans() };
                        await Reply(s, 200, JsonSerializer.Serialize(payload, JsonOpts));
                    }
                    else if (path == "/api/titles")
                    {
                        var cfg = CustomTitleService.Load();
                        var styles = TitleStyleCatalog.All.Select(x => new { x.Key, x.Name, x.Description, x.IsLegacy }).ToList();
                        var palette = CustomTitleService.Palette.Select(x => new { x.Name, x.Label, x.Hex }).ToList();
                        await Reply(s, 200, JsonSerializer.Serialize(new { ok = true, titles = cfg.Titles, colorIntervalMs = cfg.ColorIntervalMs, styles, palette }, JsonOpts));
                    }
                    else if (path == "/api/logs")
                    {
                        string type = q.TryGetValue("type", out var t) ? t : "server";
                        int max = 80;
                        if (q.TryGetValue("lines", out var ls) && int.TryParse(ls, out int want)) max = Math.Clamp(want, 10, 400);
                        string? file = null;
                        if (type == "app")
                        {
                            string dir = Path.Combine(AppServices.DataDir, "logs");
                            file = Directory.Exists(dir) ? Directory.GetFiles(dir, "app-*.log").OrderByDescending(File.GetLastWriteTime).FirstOrDefault() : null;
                        }
                        else file = LogService.FindLatestServerLog();
                        var lines = string.IsNullOrEmpty(file) ? Array.Empty<string>() : LogService.ReadLinesShared(file, max);
                        await Reply(s, 200, JsonSerializer.Serialize(new { ok = true, type, file = file == null ? "" : Path.GetFileName(file), lines }, JsonOpts));
                    }
                    else if (path == "/api/admins")
                    {
                        var snap = AdminService.Read();
                        var permissions = AdminService.ReadPermissions().Select(p => new { p.Key, p.Label, p.Roles }).ToList();
                        var payload = new { ok = true, fileExists = snap.FileExists, roles = snap.Roles, members = snap.Members.Select(m => new { m.Id, m.Role, m.IdDisplay }), permissions };
                        await Reply(s, 200, JsonSerializer.Serialize(payload, JsonOpts));
                    }
                    else if (path == "/api/settings")
                    {
                        var st = AppServices.Settings;
                        var payload = new
                        {
                            ok = true, labApiRoot = st.LabApiRoot, port = st.Port, serverRoot = st.ServerRoot,
                            restartTaskName = st.RestartTaskName, pluginDir = AppServices.PluginDir, configDir = AppServices.ConfigDir,
                            dataDir = AppServices.DataDir, backupsDir = AppServices.BackupsDir, phonePort = _config.Port
                        };
                        await Reply(s, 200, JsonSerializer.Serialize(payload, JsonOpts));
                    }
                    else if (path == "/api/tests/latest")
                    {
                        string reportPath = OfflineTestService.LastReportJsonPath;
                        if (File.Exists(reportPath))
                        {
                            string reportJson = File.ReadAllText(reportPath);
                            await Reply(s, 200, "{\"ok\":true,\"hasReport\":true,\"report\":" + reportJson + "}");
                        }
                        else await Reply(s, 200, "{\"ok\":true,\"hasReport\":false}");
                    }
                    else if (path == "/api/upload")
                    {
                        if (httpMethod != "POST") await Reply(s, 405, "{\"ok\":false,\"error\":\"只支持 POST\"}");
                        else await HandleUploadAsync(s, q, requestBodyBytes);
                    }
                    else if (path == "/api/action")
                    {
                        if (httpMethod != "POST") await Reply(s, 405, "{\"ok\":false,\"error\":\"只支持 POST\"}");
                        else await HandleActionAsync(s, requestBody);
                    }
                    else await Reply(s, 404, "{\"ok\":false,\"error\":\"not found\"}");
                }
                else await Reply(s, 404, "{\"ok\":false,\"error\":\"not found\"}");
            }
        }
        catch { }
    }

    private static async Task Reply(NetworkStream s, int status, string json)
    {
        string reason = status switch { 200 => "OK", 400 => "Bad Request", 403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed", 413 => "Payload Too Large", _ => "Error" };
        byte[] body = Encoding.UTF8.GetBytes(json);
        string h = $"HTTP/1.1 {status} {reason}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {body.Length}\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: *\r\nConnection: close\r\n\r\n";
        byte[] hb = Encoding.ASCII.GetBytes(h);
        await s.WriteAsync(hb); await s.WriteAsync(body); await s.FlushAsync();
    }

    private static async Task HandleActionAsync(NetworkStream s, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var e = doc.RootElement;
            string action = Str(e, "action");
            switch (action)
            {
                case "plugins.toggle":
                    {
                        string file = Str(e, "fileName");
                        bool enabled = e.TryGetProperty("enabled", out var en) && en.ValueKind == JsonValueKind.True;
                        var item = PluginService.Scan().Plugins.FirstOrDefault(p => p.FileName.Equals(file, StringComparison.OrdinalIgnoreCase));
                        if (item == null) { await Reply(s, 400, "{\"ok\":false,\"error\":\"找不到这个插件\"}"); return; }
                        var res = PluginService.SetEnabled(item, enabled);
                        await Reply(s, res.Success ? 200 : 400, JsonSerializer.Serialize(new { ok = res.Success, message = res.Message, needsRestart = res.NeedsRestart }, JsonOpts));
                        return;
                    }
                case "titles.save":
                    {
                        if (!e.TryGetProperty("config", out var cfgEl)) { await Reply(s, 400, "{\"ok\":false,\"error\":\"缺少 config\"}"); return; }
                        var cfg = JsonSerializer.Deserialize<CustomTitlesConfig>(cfgEl.GetRawText());
                        if (cfg == null) { await Reply(s, 400, "{\"ok\":false,\"error\":\"称号配置无效\"}"); return; }
                        CustomTitleService.Save(cfg);
                        AppLogger.Info("手机端桥接：已保存自定义称号配置，共 " + cfg.Titles.Count + " 条");
                        await Reply(s, 200, JsonSerializer.Serialize(new { ok = true, message = "已保存称号配置，共 " + cfg.Titles.Count + " 条" }, JsonOpts));
                        return;
                    }
                case "settings.save":
                    {
                        string lab = Str(e, "labApiRoot").Trim(), server = Str(e, "serverRoot").Trim(), task = Str(e, "restartTaskName").Trim();
                        int port = GetInt(e, "port", 0);
                        if (port < 1 || port > 65535 || lab.Length == 0 || server.Length == 0)
                        { await Reply(s, 400, "{\"ok\":false,\"error\":\"端口需为 1–65535，LabAPI 根目录和服务器根目录不能为空\"}"); return; }
                        AppServices.Settings.LabApiRoot = lab; AppServices.Settings.Port = port; AppServices.Settings.ServerRoot = server; AppServices.Settings.RestartTaskName = task;
                        AppServices.SaveSettings();
                        AppLogger.Info("手机端桥接：已保存环境设置");
                        await Reply(s, 200, "{\"ok\":true,\"message\":\"环境设置已保存，请刷新各页面查看新扫描结果\"}");
                        return;
                    }
                case "admins.add":
                case "admins.change":
                case "admins.remove":
                    {
                        var snap = AdminService.Read();
                        string id = Str(e, "id").Trim(), role = Str(e, "role").Trim();
                        AdminSaveResult result;
                        if (action == "admins.add") result = AdminService.AddMember(id, role);
                        else
                        {
                            var member = snap.Members.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                            if (member == null) { await Reply(s, 400, "{\"ok\":false,\"error\":\"找不到这个管理员账号\"}"); return; }
                            result = action == "admins.change" ? AdminService.ChangeRole(member, role) : AdminService.RemoveMember(member);
                        }
                        await Reply(s, result.Success ? 200 : 400, JsonSerializer.Serialize(new { ok = result.Success, message = result.Message, backupPath = result.BackupPath }, JsonOpts));
                        return;
                    }
                case "admins.addPermissionLevel":
                    {
                        var perms = new List<string>();
                        if (e.TryGetProperty("permissions", out var pa) && pa.ValueKind == JsonValueKind.Array)
                            foreach (var p in pa.EnumerateArray()) { string? ps = p.GetString(); if (!string.IsNullOrEmpty(ps)) perms.Add(ps); }
                        var res = AdminService.AddPermissionLevel(Str(e, "role"), Str(e, "badge"), Str(e, "color"), GetBool(e, "cover"), GetBool(e, "hidden"),
                            GetInt(e, "kickPower", 0), GetInt(e, "requiredKickPower", 1), perms);
                        await Reply(s, res.Success ? 200 : 400, JsonSerializer.Serialize(new { ok = res.Success, message = res.Message, backupPath = res.BackupPath }, JsonOpts));
                        return;
                    }
                case "archive.install":
                    {
                        string token = Str(e, "token");
                        if (!System.Text.RegularExpressions.Regex.IsMatch(token, "^[a-f0-9]{32}$")) { await Reply(s, 400, "{\"ok\":false,\"error\":\"无效的上传标识\"}"); return; }
                        string zipPath = Path.Combine(AppServices.DataDir, "PhoneUploads", token + ".zip");
                        if (!File.Exists(zipPath)) { await Reply(s, 400, "{\"ok\":false,\"error\":\"上传文件已过期或不存在，请重新上传\"}"); return; }
                        var rec = await Task.Run(() => ImportService.ImportArchive(zipPath));
                        if (rec.Success)
                        {
                            try { File.Delete(zipPath); File.Delete(Path.Combine(AppServices.DataDir, "PhoneUploads", token + ".json")); } catch { }
                        }
                        await Reply(s, rec.Success ? 200 : 400, JsonSerializer.Serialize(new { ok = rec.Success, message = rec.Message, record = rec }, JsonOpts));
                        return;
                    }
                case "tests.run":
                    {
                        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        if (e.TryGetProperty("fileNames", out var fa) && fa.ValueKind == JsonValueKind.Array)
                            foreach (var n in fa.EnumerateArray()) { string? name = n.GetString(); if (!string.IsNullOrWhiteSpace(name)) names.Add(name); }
                        var targets = PluginService.Scan().Plugins.Where(p => names.Contains(p.FileName)).ToList();
                        if (targets.Count == 0) { await Reply(s, 400, "{\"ok\":false,\"error\":\"请至少选择一个插件\"}"); return; }
                        AppLogger.Info("手机端桥接：开始离线测试 " + targets.Count + " 个插件");
                        var report = await OfflineTestService.RunAsync(targets);
                        await Reply(s, 200, JsonSerializer.Serialize(new { ok = true, report }, JsonOpts));
                        return;
                    }
                case "bans.unban":
                    {
                        string id = Str(e, "id"), kind = Str(e, "banKind");
                        var ban = MonitorService.ReadBans().FirstOrDefault(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase) &&
                            (kind.Length == 0 || b.BanKind.Equals(kind, StringComparison.OrdinalIgnoreCase)));
                        if (ban == null) { await Reply(s, 400, "{\"ok\":false,\"error\":\"找不到这条封禁记录，可能已过期或已解除\"}"); return; }
                        string message = await Task.Run(() => MonitorService.Unban(ban));
                        bool ok = message.StartsWith("已解除封禁") || message.StartsWith("已从封禁文件移除") || message.StartsWith("已发出解除请求");
                        await Reply(s, ok ? 200 : 400, JsonSerializer.Serialize(new { ok, message }, JsonOpts));
                        return;
                    }
                default: await Reply(s, 400, "{\"ok\":false,\"error\":\"未知操作\"}"); return;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("手机端桥接操作失败：" + ex.Message);
            await Reply(s, 400, JsonSerializer.Serialize(new { ok = false, error = ex.Message }, JsonOpts));
        }
    }

    private static string Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static bool GetBool(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static int GetInt(JsonElement e, string name, int fallback)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : fallback;

    private static async Task HandleUploadAsync(NetworkStream s, Dictionary<string, string> q, byte[] body)
    {
        try
        {
            if (body.Length == 0) { await Reply(s, 400, "{\"ok\":false,\"error\":\"没有收到文件内容\"}"); return; }
            string name = q.TryGetValue("name", out var n) ? Path.GetFileName(n ?? "") : "";
            if (name.Length == 0 || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            { await Reply(s, 400, "{\"ok\":false,\"error\":\"请选择 .zip 压缩包\"}"); return; }
            string dir = Path.Combine(AppServices.DataDir, "PhoneUploads");
            Directory.CreateDirectory(dir);
            try
            {
                foreach (string old in Directory.GetFiles(dir, "*.zip"))
                    if (File.GetLastWriteTime(old) < DateTime.Now.AddHours(-12)) File.Delete(old);
            }
            catch { }
            string token = Guid.NewGuid().ToString("N");
            string zipPath = Path.Combine(dir, token + ".zip");
            await File.WriteAllBytesAsync(zipPath, body);
            var preview = ImportService.Preview(zipPath);
            if (!preview.Valid)
            {
                try { File.Delete(zipPath); } catch { }
                await Reply(s, 400, JsonSerializer.Serialize(new { ok = false, error = "压缩包校验失败：" + preview.Error }, JsonOpts));
                return;
            }
            await File.WriteAllTextAsync(Path.Combine(dir, token + ".json"), JsonSerializer.Serialize(new { originalName = name, token, uploadedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }), new UTF8Encoding(false));
            await Reply(s, 200, JsonSerializer.Serialize(new { ok = true, token, fileName = name, sizeBytes = body.Length, preview }, JsonOpts));
        }
        catch (Exception ex)
        {
            AppLogger.Error("手机端上传压缩包失败：" + ex.Message);
            await Reply(s, 400, JsonSerializer.Serialize(new { ok = false, error = ex.Message }, JsonOpts));
        }
    }
}
