namespace EndfieldIndustry.Models;

public sealed class OfflineTestReport
{
    public string RunDir { get; set; } = "";
    public string LogPath { get; set; } = "";
    public string StartedAt { get; set; } = "";
    public List<TestOutcome> Outcomes { get; set; } = new();
    public int PassCount => Outcomes.Count(o => o.Passed);
    public int FailCount => Outcomes.Count(o => !o.Passed);
    public int TotalPassChecks => Outcomes.Sum(o => o.PassCount);
    public int TotalWarnChecks => Outcomes.Sum(o => o.WarnCount);
    public int TotalFailChecks => Outcomes.Sum(o => o.FailCount);
}
