using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EndfieldIndustry.Models;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class PluginInfo : ObservableObject
{
    private bool _isEnabled;
    private bool _isSelected;
    private string _isEnabledSource = "";

    public string DisplayName { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string VersionText { get; set; } = "—";
    public string SizeText { get; set; } = "";
    public string UpdatedText { get; set; } = "";
    public string ConfigName { get; set; } = "";
    public string PropertiesPath { get; set; } = "";
    public string KindText { get; set; } = "插件";
    public string ToggleSourceText { get; set; } = "";
    public string Subtitle { get; set; } = "";

    /// <summary>True while LabAPI's properties.yml switch is available for this plugin.</summary>
    public bool HasProperties => !string.IsNullOrEmpty(PropertiesPath);
    public bool IsPlugin { get; set; } = true;
    public bool IsImportedByApp { get; set; }
    public string ImportBadge => IsImportedByApp ? "已导入" : "";

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (Set(ref _isEnabled, value))
            {
                Raise(nameof(StatusText));
                Raise(nameof(ToggleLabel));
                Raise(nameof(StatusDetail));
            }
        }
    }

    public string StateSource
    {
        get => _isEnabledSource;
        set { Set(ref _isEnabledSource, value); Raise(nameof(StatusDetail)); }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public string StatusText => IsEnabled ? (HasProperties ? "已启用" : "已启用（文件模式）") : "已停用";
    public string ToggleLabel => IsEnabled ? "停用" : "启用";
    public string StatusDetail => HasProperties
        ? StateSource + " · properties.yml"
        : StateSource + " · 文件名开关";
}

public sealed class PluginScanResult
{
    public List<PluginInfo> Plugins { get; set; } = new();
    public int DependencyCount { get; set; }
    public int TotalDllCount => Plugins.Count + DependencyCount;
}

public sealed class AdminMember
{
    public string Id { get; set; } = "";
    public string Role { get; set; } = "";
    public int LineIndex { get; set; }
    public bool IsPlaceholder => Id.Contains("SomeOther", StringComparison.OrdinalIgnoreCase)
                                 || Id.Contains("AnotherSteam", StringComparison.OrdinalIgnoreCase)
                                 || Id.Contains("SomeDiscord", StringComparison.OrdinalIgnoreCase);
    public string IdDisplay => IsPlaceholder ? Id + "（示例占位）" : Id;
}

public enum LogSeverity { Info, Warning, Error }

public sealed class LogLine
{
    public string Source { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public string Message { get; set; } = "";
    public LogSeverity Severity { get; set; } = LogSeverity.Info;
    public string Annotation { get; set; } = "";
    public string Raw { get; set; } = "";
    public bool HasAnnotation => !string.IsNullOrWhiteSpace(Annotation);
    public string AnnotationDisplay => HasAnnotation ? "↳ 诊断：" + Annotation : "";

    public string Prefix => string.IsNullOrWhiteSpace(Timestamp)
        ? $"[{Source}]"
        : $"[{Timestamp}] [{Source}]";
}

public sealed class TestCheck
{
    public string Severity { get; set; } = "PASS";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Line => $"[{Severity}] {Title}" + (string.IsNullOrWhiteSpace(Detail) ? "" : " — " + Detail);
}

public sealed class TestOutcome
{
    public string PluginName { get; set; } = "";
    public string DllFileName { get; set; } = "";
    public bool Passed { get; set; }
    public int PassCount { get; set; }
    public int WarnCount { get; set; }
    public int FailCount { get; set; }
    public string Summary { get; set; } = "";
    public List<TestCheck> Checks { get; set; } = new();
    public string ResultText => FailCount == 0 ? "通过" : "失败";
    public string CountsText => $"{PassCount} 通过 · {WarnCount} 警告 · {FailCount} 失败";
}
