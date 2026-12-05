using System;
using System.Windows;

namespace GitHubDesktopZhCn
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            if (e.Args != null && e.Args.Length > 0)
            {
                int exitCode = CliRunner.Run(e.Args);
                Environment.Exit(exitCode);
                return;
            }

            base.OnStartup(e);
            ThemeManager.Apply(ThemeManager.DetectSystemDarkTheme());
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
    }
}
