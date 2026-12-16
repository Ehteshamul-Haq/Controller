using System.Windows;

namespace Controller.Installer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool isUninstall = e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));
        bool isSilent = e.Args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));

        if (isSilent)
        {
            if (isUninstall)
            {
                InstallEngine.Uninstall(out _);
            }
            else
            {
                InstallEngine.Install(createDesktopShortcut: true, out _);
            }
            Shutdown(0);
            return;
        }

        var win = new MainWindow(isUninstall);
        MainWindow = win;
        win.Show();
    }
}
