using System;

namespace EndfieldIndustry.Services
{

/// <summary>
/// Pure text/color animation for the 20 dynamic title styles. The same source file is also compiled
/// into the CustomTitles server plugin, so the app's live preview and the in-game title stay in sync.
/// </summary>
public static class TitleStyleAnimator
{
    private static readonly string[] DiceColors = { "cyan", "pink", "yellow", "orange", "light_green" };

    private static int Hash(int seed, int salt)
    {
        unchecked
        {
            uint h = (uint)seed * 2654435761u + (uint)salt * 2246822519u;
            h ^= h >> 16;
            h *= 2246822519u;
            h ^= h >> 13;
            return (int)(h & 0x7fffffffu);
        }
    }

    private static string Reverse(string text)
    {
        var chars = text.ToCharArray();
        Array.Reverse(chars);
        return new string(chars);
    }

    private static string Decode(string text, float t)
    {
        int n = Math.Max(1, text.Length);
        float per = 0.22f, hold = 1.15f, glitch = 0.55f, erase = 0.13f, tail = 0.45f;
        float typeDur = per * n, eraseDur = erase * n;
        float cycle = typeDur + hold + glitch + eraseDur + tail;
        float c = t % cycle;
        if (c < typeDur)
        {
            int chars = (int)(c / per);
            if (chars >= n) return text;
            return text.Substring(0, Math.Max(0, chars)) + GlitchChar(t);
        }
        c -= typeDur;
        if (c < hold) return text;
        c -= hold;
        if (c < glitch) return Scramble(n, t);
        c -= glitch;
        if (c < eraseDur)
        {
            int rem = n - (int)(c / erase);
            if (rem <= 0) return GlitchChar(t).ToString();
            return text.Substring(0, Math.Min(n, rem)) + GlitchChar(t);
        }
        return GlitchChar(t).ToString();
    }

    private static char GlitchChar(float t)
    {
        const string glitch = "#%&?@$+*=~";
        int idx = Hash((int)(t * 40f), 913) % glitch.Length;
        return glitch[idx];
    }

    private static string Scramble(int n, float t)
    {
        var chars = new char[n];
        int slice = (int)(t * 40f);
        for (int i = 0; i < n; i++)
        {
            const string glitch = "#%&?@$+*=~";
            chars[i] = glitch[Hash(slice, i + 17) % glitch.Length];
        }
        return new string(chars);
    }

    /// <summary>Returns the animated badge text for one frame. Unknown styles fall back to 解码 / 故障风.</summary>
    public static string Frame(string? style, string? text, float t)
    {
        text ??= "";
        if (text.Length == 0) return "";
        string key = (style ?? "").ToLowerInvariant();
        int n = text.Length;
        switch (key)
        {
            case "typewriter":
            {
                int k = (int)(t / 0.22f) % (n + 3);
                if (k > n) k = n;
                string cursor = ((int)(t / 0.15f) % 2 == 0) ? "▌" : " ";
                return text.Substring(0, k) + cursor;
            }
            case "highlight":
            {
                int j = (int)(t / 0.4f) % n;
                return text.Substring(0, j) + "[" + text.Substring(j, 1) + "]" + text.Substring(j + 1);
            }
            case "reverse":
            {
                int k = (int)(t / 0.22f) % (n + 3);
                if (k > n) k = n;
                return text.Substring(n - k);
            }
            case "morse":
                return Morse(text, (int)(t / 0.35f) % 4);
            case "heartbeat":
            {
                bool a = (int)(t / 0.22f) % 2 == 0;
                string h = a ? "♥♡♥" : "♡♥♡";
                return h + " " + text + " " + h;
            }
            case "melody":
            {
                bool a = (int)(t / 0.2f) % 2 == 0;
                string x = a ? "♪" : "♫";
                string y = a ? "♫" : "♪";
                return x + " " + y + " " + x + "  " + text + "  " + x + " " + y + " " + x;
            }
            case "scanner":
            {
                const string cs = "◢◣◤◥";
                int j = (int)(t / 0.14f) % 4;
                return cs[j] + " " + text + " " + cs[(j + 2) % 4];
            }
            case "affinity":
            {
                int p = (int)((t % 3.0f) / 3.0f * 100f);
                return text + " · 好感度 " + p + "%";
            }
            case "mirror":
                return (int)(t / 0.9f) % 2 == 0 ? text : Reverse(text);
            case "levelup":
            {
                int lv = (int)(t / 0.42f) % 6 + 1;
                return lv < 6 ? text + "  Lv." + lv + " ↑" : text + "  Lv.MAX ★";
            }
            case "uptime":
            {
                int sec = (int)t;
                return "已在线  " + (sec / 3600).ToString("D2") + ":" + ((sec / 60) % 60).ToString("D2") + ":" + (sec % 60).ToString("D2");
            }
            case "digitalrain":
            {
                int slice = (int)(t / 0.08f);
                return (Hash(slice, 3) % 100).ToString("D2") + "  " + text + "  " + (Hash(slice, 11) % 1000).ToString("D3");
            }
            case "marquee":
            {
                string phrase = "★ 公告 ★　" + text + "　★ 公告 ★　";
                int off = (int)(t * 7f) % phrase.Length;
                if (off < 0) off += phrase.Length;
                return phrase.Substring(off) + phrase.Substring(0, off);
            }
            case "erosion":
            {
                int k = (int)Math.Round(3.0 + 3.0 * Math.Cos(t * 2.0));
                if (k < 0) k = 0;
                if (k > n) k = n;
                return text.Substring(0, k) + new string('·', n - k);
            }
            case "fireworks":
            {
                string[] decs = { "※＊☆＊※", "＊☆※☆＊", "☆※＊※☆" };
                return decs[(int)(t / 0.16f) % 3] + " " + text + " " + decs[(int)(t / 0.16f) % 3];
            }
            case "dice":
            {
                float ph = t % 2.4f;
                if (ph < 1.35f)
                {
                    string[] cand = { text.Substring(0, Math.Min(2, n)), n > 2 ? text.Substring(2) : text, text, "GOC", "SERVER OWNER", "GOC 干员" };
                    int slice = (int)(t / 0.07f);
                    return cand[Hash(slice, 41) % cand.Length];
                }
                return text;
            }
            case "lottery":
            {
                string[] items = { text, "小茜", "GOC 干员", "SERVER OWNER", "★ 稀有 ★", "特蕾茜娅" };
                float ph = t % 4.0f;
                if (ph < 2.0f) return "抽奖中 → " + items[(int)(ph * 16f) % items.Length];
                if (ph < 3.1f) return "抽奖中 → " + items[(int)((ph - 2.0f) * 5f) % items.Length];
                return "★ 恭喜获得 ★ " + text;
            }
            case "signboard":
                return (int)(t / 1.2f) % 2 == 0
                    ? "营业中 ○ " + text + " ○ 营业中"
                    : "休息中 ● " + text + " ● 休息中";
            case "loadfail":
            {
                float ph = t % 4.0f;
                if (ph < 1.6f) return "称号加载失败… 点击重试";
                if (ph < 2.1f) return "…… 重新加载中 ……";
                return text + "  ✓";
            }
            case "wave":
            {
                int ox = (int)(5.0 * Math.Sin(t * 8.0));
                return new string('\u00a0', Math.Max(0, ox)) + text + new string('\u00a0', Math.Max(0, -ox));
            }
            default:
                return Decode(text, t);
        }
    }

    private static string Morse(string text, int phase)
    {
        switch (phase)
        {
            case 0: return "· — ···  " + text + "  ··· — ·";
            case 1: return "— · — ·  " + text + "  · — · —";
            case 2: return "··· — ·  " + text + "  · — ···";
            default: return "· — · —  " + text + "  — · — ·";
        }
    }

    /// <summary>Each original style's showcase colors. Returns null for 解码风 (uses normal palette cycling).</summary>
    public static string? StyleColor(string? style, float t)
    {
        string key = (style ?? "").ToLowerInvariant();
        switch (key)
        {
            case "typewriter": case "uptime": return "light_green";
            case "highlight": case "marquee": return "yellow";
            case "reverse": return "aqua";
            case "morse": return "cyan";
            case "heartbeat": return (int)(t / 0.22f) % 2 == 0 ? "red" : "crimson";
            case "melody": return (int)(t / 0.2f) % 2 == 0 ? "yellow" : "aqua";
            case "scanner": return (int)(t / 0.14f) % 2 == 0 ? "blue_green" : "aqua";
            case "affinity": return (int)((t % 3.0f) / 3.0f * 100f) < 100 ? "pink" : "yellow";
            case "mirror": return (int)(t / 0.9f) % 2 == 0 ? "magenta" : "aqua";
            case "levelup": return (int)(t / 0.42f) % 6 + 1 < 6 ? "yellow" : "light_green";
            case "digitalrain": return (int)(t / 0.08f) % 2 == 0 ? "green" : "lime";
            case "erosion": return "blue_green";
            case "fireworks":
            {
                string[] cols = { "yellow", "tomato", "pink" };
                return cols[(int)(t / 0.16f) % 3];
            }
            case "dice":
            {
                float ph = t % 2.4f;
                if (ph < 1.35f) return DiceColors[Hash((int)(t / 0.07f), 73) % DiceColors.Length];
                return "yellow";
            }
            case "lottery": return t % 4.0f < 3.1f ? "cyan" : "yellow";
            case "signboard": return (int)(t / 1.2f) % 2 == 0 ? "light_green" : "red";
            case "loadfail":
            {
                float ph = t % 4.0f;
                return ph < 1.6f ? "crimson" : (ph < 2.1f ? "orange" : "yellow");
            }
            case "wave": return "light_green";
            default: return null;
        }
    }
}
}
