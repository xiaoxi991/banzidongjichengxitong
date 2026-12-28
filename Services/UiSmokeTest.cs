using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EndfieldIndustry.Services;

/// <summary>Development-only UI smoke test: opens real windows, navigates every page and renders PNG previews.</summary>
public static class UiSmokeTest
{
    public static void Run(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var log = new List<string>();
        void L(string s) { log.Add(DateTime.Now.ToString("HH:mm:ss") + " " + s); }
        try
        {
            L("begin UI smoke");
            var tutorial = new TutorialWindow { ShowInTaskbar = false };
            tutorial.Show();
            Pump();
            Wait(350);
            L("tutorial shown " + tutorial.ActualWidth + "x" + tutorial.ActualHeight);
            Render(tutorial, Path.Combine(outputDir, "00_tutorial.png"));
            tutorial.Close();

            var main = new MainWindow { ShowInTaskbar = false, BypassEnvironmentScanForSmoke = true };
            main.Show();
            Pump();
            Wait(450);
            L("main shown " + main.ActualWidth + "x" + main.ActualHeight);
            var shots = new (string key, string file)[]
            {
                ("dashboard", "01_dashboard.png"),
                ("monitor", "01b_monitor.png"),
                ("plugins", "02_plugins.png"),
                ("titles", "02b_titles.png"),
                ("archive", "03_archive.png"),
                ("tests", "04_tests.png"),
                ("logs", "05_logs.png"),
                ("settings", "07_settings.png")
            };
            foreach (var (key, file) in shots)
            {
                main.Navigate(key);
                Pump();
                Wait(350);
                Render(main, Path.Combine(outputDir, file));
                L("rendered " + key);
                if (key == "titles" && main.PageHost.Content is Pages.TitlesPage titlesPage)
                {
                    string p0 = titlesPage.PreviewText.Text;
                    Wait(500);
                    Pump();
                    string p1 = titlesPage.PreviewText.Text;
                    var styleButton = titlesPage.StylePanel.Children.OfType<System.Windows.Controls.Button>()
                        .FirstOrDefault(b => (b.Tag as string) == "fireworks");
                    styleButton?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Wait(60);
                    Pump();
                    string f1 = titlesPage.PreviewText.Text;
                    Wait(200);
                    Pump();
                    string f2 = titlesPage.PreviewText.Text;
                    Render(main, Path.Combine(outputDir, "02c_titles_live_fireworks.png"));
                    L($"titles live preview: decodeChanged={p0 != p1}; fireworksChanged={f1 != f2}; samples=[{f1}] -> [{f2}] styleButtons={titlesPage.StylePanel.Children.Count}");
                }
                if (key == "tests" && main.PageHost.Content is Pages.OfflineTestPage tp)
                {
                    var target = PluginService.Scan().Plugins.FirstOrDefault(p =>
                        p.FileName.Equals("ChaosRally.dll", StringComparison.OrdinalIgnoreCase));
                    if (target != null)
                    {
                        tp.QueueAndRun(new List<Models.PluginInfo> { target });
                        Wait(1600);
                        Pump();
                        Render(main, Path.Combine(outputDir, "04b_tests_result.png"));
                        L("rendered tests result; button enabled=" + tp.StartButton.IsEnabled);
                    }
                }
            }
            // Forced admin warning: verify scroll-to-bottom gating and confirmation notice.
            var adminWarning = new AdminWarningWindow { Owner = main, ShowInTaskbar = false };
            adminWarning.Show();
            Pump();
            Wait(300);
            bool confirmBefore = adminWarning.ConfirmCheck.IsEnabled;
            Render(adminWarning, Path.Combine(outputDir, "06a_admin_warning_top.png"));
            adminWarning.WarningScroll.ScrollToEnd();
            Pump();
            Wait(250);
            bool confirmAfter = adminWarning.ConfirmCheck.IsEnabled;
            adminWarning.ConfirmCheck.IsChecked = true;
            adminWarning.ConfirmCheck.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump();
            Wait(250);
            Render(adminWarning, Path.Combine(outputDir, "06b_admin_warning_confirmed.png"));
            L($"admin warning: checkbox enabled before scroll={confirmBefore}, after scroll={confirmAfter}, finalConfirmButton={adminWarning.ConfirmButton.IsEnabled}, accepted={adminWarning.Accepted}");
            adminWarning.Close();
            main.BypassAdminWarningForSmoke = true;
            main.Navigate("admins");
            Pump();
            Wait(350);
            Render(main, Path.Combine(outputDir, "06_admins.png"));
            L("rendered admins after warning accepted");

            main.Navigate("logs");
            Pump();
            Wait(300);
            if (main.PageHost.Content is Pages.LogsPage logsPage)
            {
                logsPage.OnlyProblemsCheck.IsChecked = true;
                typeof(Pages.LogsPage).GetMethod("ApplyFilter",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(logsPage, null);
                Pump();
                Wait(250);
                Render(main, Path.Combine(outputDir, "05b_logs_errors.png"));
                L("rendered error-only logs");
                var firstError = logsPage.LogList.Items.OfType<Models.LogLine>()
                    .FirstOrDefault(l => l.Severity == Models.LogSeverity.Error);
                if (firstError != null)
                {
                    logsPage.LogList.ScrollIntoView(firstError);
                    Pump();
                    Wait(250);
                    Render(main, Path.Combine(outputDir, "05c_logs_error_detail.png"));
                    L("rendered a red error row with annotation: " + firstError.Annotation);
                }
            }

            // Exercise the real modal gate: automated accept once, then reject once.
            main.Navigate("dashboard");
            main.BypassAdminWarningForSmoke = false;
            var acceptTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            acceptTimer.Tick += (_, _) =>
            {
                acceptTimer.Stop();
                var w = Application.Current.Windows.OfType<AdminWarningWindow>().FirstOrDefault();
                if (w == null) return;
                w.WarningScroll.ScrollToEnd();
                Pump();
                w.ConfirmCheck.IsChecked = true;
                w.ConfirmCheck.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                w.ConfirmButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            acceptTimer.Start();
            main.Navigate("admins");
            bool acceptEntered = main.CurrentKey == "admins" && main.PageHost.Content is Pages.AdminsPage;
            L("real admin gate accept flow -> current=" + main.CurrentKey + ", accepted=" + acceptEntered);

            main.Navigate("dashboard");
            var rejectTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            rejectTimer.Tick += (_, _) =>
            {
                rejectTimer.Stop();
                var w = Application.Current.Windows.OfType<AdminWarningWindow>().FirstOrDefault();
                w?.RejectButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            rejectTimer.Start();
            main.Navigate("admins");
            L("real admin gate reject flow -> current=" + main.CurrentKey + " (expected dashboard)");

            main.Close();
            L("done");
        }
        catch (Exception ex)
        {
            L("ERROR " + ex);
            throw;
        }
        finally
        {
            File.WriteAllLines(Path.Combine(outputDir, "uismoke.log"), log);
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void Wait(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Render(Window window, string path)
    {
        window.UpdateLayout();
        var root = (FrameworkElement)window.Content;
        int w = (int)Math.Ceiling(root.ActualWidth), h = (int)Math.Ceiling(root.ActualHeight);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("window has zero size");
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
