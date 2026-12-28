using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace EndfieldIndustry.Models;

public sealed class CustomTitleEntry : ObservableObject
{
    private string _target = "";
    private string _text = "";
    private bool _dynamic;
    private bool _colorful;
    private string _color = "pink";
    private string _style = "decode";
    private bool _enabled = true;

    public string Target { get => _target; set { if (Set(ref _target, value)) Raise(nameof(TargetDisplay)); } }
    public string Text { get => _text; set { if (Set(ref _text, value)) Raise(nameof(TextDisplay)); } }
    public bool Dynamic { get => _dynamic; set { if (Set(ref _dynamic, value)) Raise(nameof(TextMode)); } }
    public bool Colorful { get => _colorful; set { if (Set(ref _colorful, value)) Raise(nameof(ColorMode)); } }
    public string Color { get => _color; set { if (Set(ref _color, value)) Raise(nameof(ColorMode)); } }
    public string Style { get => _style; set { if (Set(ref _style, value)) Raise(nameof(TextMode)); } }
    public bool Enabled { get => _enabled; set { if (Set(ref _enabled, value)) Raise(nameof(StateText)); } }

    [JsonIgnore] public string TextMode => Dynamic ? TitleStyleCatalog.GetName(Style) : "静态";
    [JsonIgnore] public string ColorMode => Colorful ? "彩色" : "单色";
    [JsonIgnore] public string StateText => Enabled ? "启用" : "停用";
    [JsonIgnore] public string TargetDisplay => Target.Length == 0 ? "—" : Target;
    [JsonIgnore] public string TextDisplay => Text.Length == 0 ? "—" : Text;

    public CustomTitleEntry Clone() => new()
    {
        Target = Target, Text = Text, Dynamic = Dynamic, Colorful = Colorful, Color = Color, Style = Style, Enabled = Enabled
    };

    public void CopyFrom(CustomTitleEntry other)
    {
        Target = other.Target;
        Text = other.Text;
        Dynamic = other.Dynamic;
        Colorful = other.Colorful;
        Color = other.Color;
        Style = other.Style;
        Enabled = other.Enabled;
    }
}

public sealed class CustomTitlesConfig
{
    public List<CustomTitleEntry> Titles { get; set; } = new();
    public int ColorIntervalMs { get; set; } = 420;
}
