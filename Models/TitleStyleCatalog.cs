namespace EndfieldIndustry.Models;

public sealed class TitleStyleOption
{
    public string Key { get; }
    public string Name { get; }
    public string Description { get; }
    public bool IsLegacy { get; }

    public TitleStyleOption(string key, string name, string description, bool isLegacy = false)
    {
        Key = key; Name = name; Description = description; IsLegacy = isLegacy;
    }
}

public static class TitleStyleCatalog
{
    /// <summary>原来演示过的 20 款动态称号风格（序号 01–20）。</summary>
    public static readonly TitleStyleOption[] Styles =
    {
        new("typewriter", "光标打字机", "逐字打出，旁边有闪烁光标 ▌"),
        new("highlight", "移动高亮框", "方括号逐字移动 [我]妻特蕾茜娅"),
        new("reverse", "倒放登场", "从右往左逐字出现"),
        new("morse", "摩斯电码", "电码与称号交替闪烁 · — ·"),
        new("heartbeat", "心跳脉冲", "红心交替，颜色亮暗跳动"),
        new("melody", "音符合唱", "音符环绕，符号轮流闪"),
        new("scanner", "旋转扫描", "◢◣◤◥ 绕圈，像在扫描"),
        new("affinity", "数字滚动", "好感度 0% → 100% 数字飞涨"),
        new("mirror", "镜像回文", "称号正着显示，再倒过来，来回切"),
        new("levelup", "等级升级", "称号 Lv.1 ↑ Lv.2 ↑ … Lv.MAX ★"),
        new("uptime", "在线计时", "已在线 00:00:05，每秒 +1（只显示计时）"),
        new("digitalrain", "数字雨", "称号两侧随机数字 01 … 101"),
        new("marquee", "公告走马灯", "★ 公告 ★ 称号 ★ 公告 ★ 循环滚动"),
        new("erosion", "字符退潮", "字被点逐步替换，再恢复"),
        new("fireworks", "烟花炸开", "※＊☆＊※ 环绕，爆闪"),
        new("dice", "骰子滚动", "随机候选称号闪动，最后停住"),
        new("lottery", "抽奖轮盘", "快速轮播 → 减速 → 停住"),
        new("signboard", "状态招牌", "营业中 ○…○ / 休息中 ●…●"),
        new("loadfail", "加载失败梗", "加载失败 → 重新加载 → 称号 + ✓"),
        new("wave", "波浪抖动", "称号左右游动，上下轻微抖动"),
    };

    /// <summary>之前已经在服务器生效的“解码 / 故障风”。</summary>
    public static readonly TitleStyleOption Legacy =
        new("decode", "解码 / 故障风", "打字 → 停顿 → 乱码 → 删除 → 重打（原版风格）", true);

    public static readonly TitleStyleOption[] All = BuildAll();

    private static TitleStyleOption[] BuildAll()
    {
        var all = new TitleStyleOption[Styles.Length + 1];
        Styles.CopyTo(all, 0);
        all[Styles.Length] = Legacy;
        return all;
    }

    public static TitleStyleOption Find(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return Legacy;
        foreach (var s in All)
            if (string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) return s;
        return Legacy;
    }

    public static string GetName(string? key) => Find(key).Name;
    public static string GetDescription(string? key) => Find(key).Description;
}
