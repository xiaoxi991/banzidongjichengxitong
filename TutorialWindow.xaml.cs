using System.Windows;

namespace EndfieldIndustry;

public partial class TutorialWindow : Window
{
    public TutorialWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => StartButton.Focus();
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OpenGitHubIssues_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(EndfieldIndustry.Services.AppServices.GitHubIssuesUrl) { UseShellExecute = true }); }
        catch { }
    }
}
