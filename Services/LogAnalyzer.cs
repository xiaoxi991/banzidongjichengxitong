using System.Text.RegularExpressions;
using EndfieldIndustry.Models;

namespace EndfieldIndustry.Services;

/// <summary>Classifies log text and adds a short, deterministic diagnosis for common failures.</summary>
public static class LogAnalyzer
{
    public static LogSeverity Classify(string line, out string annotation)
    {
        annotation = "";
        string lower = line.ToLowerInvariant();

        if (lower.Contains("[pass]") || lower.Contains("[ok]") || lower.Contains("测试通过"))
            return LogSeverity.Info;
        // “测试完成：… 失败 0 / 0 个错误”是成功汇总，不应因为出现“失败”两字就标红。
        if (Regex.IsMatch(lower, @"(?:0\s*(?:个|条)?\s*(?:失败|错误|警告|errors?|fail(?:ed|ures?)?|warnings?))|(?:(?:失败|错误|failed|errors?|failures?|warnings?)\s*[:：=]?\s*0\b)"))
            return LogSeverity.Info;

        if (lower.Contains("typeloadexception") || lower.Contains("could not load type"))
        {
            annotation = "类型加载失败：依赖 DLL 缺失，或插件程序集名/版本与服务器不匹配。";
            return LogSeverity.Error;
        }
        if (lower.Contains("could not load file or assembly") || lower.Contains("filenotfoundexception"))
        {
            annotation = "找不到依赖文件或程序集：把缺失的 DLL 放进同一插件目录，并检查文件名与版本。";
            return LogSeverity.Error;
        }
        if (lower.Contains("fileloadexception") || lower.Contains("badimageformatexception"))
        {
            annotation = "文件加载失败：DLL 可能损坏、架构不符或被系统拦截。";
            return LogSeverity.Error;
        }
        if (lower.Contains("missingmethodexception") || lower.Contains("missingfieldexception") || lower.Contains("missingmethodexception"))
        {
            annotation = "接口不兼容：插件调用了当前服务器程序集里不存在的方法，通常是对应游戏/LabAPI 版本不匹配。";
            return LogSeverity.Error;
        }
        if (lower.Contains("nullreferenceexception"))
        {
            annotation = "空引用异常：插件访问了尚未初始化的对象，可能依赖未加载、配置不完整或未适配当前版本。";
            return LogSeverity.Error;
        }
        if (lower.Contains("argumentnullexception") || lower.Contains("argumentnull"))
        {
            annotation = "空参数异常：某个对象为 null 时仍被当作参数使用，可能是插件未正确初始化、配置缺失或依赖未加载。";
            return LogSeverity.Error;
        }
        if (lower.Contains("unauthorizedaccessexception") || lower.Contains("access to the path") && lower.Contains("denied"))
        {
            annotation = "文件访问被拒绝：检查权限，或确认插件文件没有被服务器占用。";
            return LogSeverity.Error;
        }
        if (lower.Contains("invalidoperationexception") && (lower.Contains("collection") || lower.Contains("sequence")))
        {
            annotation = "集合/序列异常：可能有配置项重复或不完整。";
            return LogSeverity.Error;
        }
        if (lower.Contains("jsonexception") || lower.Contains("jsonexception") || lower.Contains("jsonparsingexception") || lower.Contains("yaml"))
            if (lower.Contains("exception") || lower.Contains("failed") || lower.Contains("error"))
            {
                annotation = "配置解析失败：检查日志提到的 JSON/YAML 配置格式与缩进。";
                return LogSeverity.Error;
            }
        if (lower.Contains("address already in use") || lower.Contains("仅能有一个实例"))
        {
            annotation = "端口被占用：可能已经有一个服务器实例在运行。";
            return LogSeverity.Error;
        }
        if (lower.Contains("permission") || lower.Contains("没有权限") || lower.Contains("权限不足"))
        {
            annotation = "权限不足：检查权限配置（例如 config_remoteadmin.txt 或 LabAPI permissions.yml）。";
            return LogSeverity.Error;
        }
        if (lower.Contains("exception") || lower.Contains("unhandled") || lower.Contains("失败")
            || lower.Contains("[error]") || lower.Contains("[fatal]") || lower.Contains("[fail]") || lower.Contains("[failed]"))
        {
            if (!lower.Contains("0 errors") && !lower.Contains("0 个错误"))
            {
                if (annotation.Length == 0) annotation = "检测到错误：请结合这条日志前后文定位具体插件或配置。";
                return LogSeverity.Error;
            }
        }
        if (lower.Contains("[warn]") || lower.Contains("[warning]") || lower.Contains("警告"))
        {
            annotation = "警告：不一定阻止运行，但建议检查。";
            return LogSeverity.Warning;
        }
        return LogSeverity.Info;
    }
}
