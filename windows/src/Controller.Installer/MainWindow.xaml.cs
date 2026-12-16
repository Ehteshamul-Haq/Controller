using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Windows;
using Microsoft.Win32;

namespace Controller.Installer;

public static class InstallEngine
{
    public const string ProductName = "Controller";
    public const string Publisher = "CodeSpecter";
    public const string Version = "1.0.0";
    private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\CodeSpecterController";

    public static string DefaultInstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        "CodeSpecter",
        "Controller");

    public static string CheckViGEmBusStatus()
    {
        try
        {
            using var sc = new ServiceController("ViGEmBus");
            return sc.Status == ServiceControllerStatus.Running
                ? "ViGEmBus kernel driver detected and running (Xbox 360 emulation ready)."
                : $"ViGEmBus service detected (status: {sc.Status}). Start service or reboot after installation.";
        }
        catch
        {
            return "ViGEmBus driver not detected. Controller will install cleanly, and virtual Xbox 360 output activates once ViGEmBus v1.22.0 is installed.";
        }
    }

    public static bool Install(bool createDesktopShortcut, out string message, string? targetDirOverride = null)
    {
        string installDir = targetDirOverride ?? DefaultInstallDir;
        try
        {
            Directory.CreateDirectory(installDir);

            using Stream? payloadStream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("Controller.Installer.Payload.ControllerPayload.zip");
            if (payloadStream is null)
            {
                message = "Embedded application payload not found in installer.";
                return false;
            }

            using (var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read))
            {
                archive.ExtractToDirectory(installDir, overwriteFiles: true);
            }

            string selfExe = Environment.ProcessPath ?? string.Empty;
            string installedUninstaller = Path.Combine(installDir, "ControllerSetup.exe");
            if (!string.IsNullOrWhiteSpace(selfExe) && File.Exists(selfExe) &&
                !string.Equals(selfExe, installedUninstaller, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, installedUninstaller, overwrite: true);
            }

            string mainExe = Path.Combine(installDir, "Controller.exe");
            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "CodeSpecter");
            Directory.CreateDirectory(startMenuDir);
            CreateShortcut(Path.Combine(startMenuDir, "Controller.lnk"), mainExe, installDir, "Controller — CodeSpecter");

            if (createDesktopShortcut)
            {
                string desktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Controller.lnk");
                CreateShortcut(desktopLink, mainExe, installDir, "Controller — CodeSpecter");
            }

            using var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath);
            key.SetValue("DisplayName", ProductName);
            key.SetValue("Publisher", Publisher);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("DisplayIcon", mainExe);
            key.SetValue("InstallLocation", installDir);
            key.SetValue("UninstallString", $"\"{installedUninstaller}\" --uninstall");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);

            message = $"Installed Controller v{Version} to {installDir}.";
            return true;
        }
        catch (Exception ex)
        {
            message = $"Installation failed: {ex.Message}";
            return false;
        }
    }

    public static bool Uninstall(out string message, string? targetDirOverride = null)
    {
        string installDir = targetDirOverride ?? DefaultInstallDir;
        try
        {
            string startMenuLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "CodeSpecter",
                "Controller.lnk");
            if (File.Exists(startMenuLink)) File.Delete(startMenuLink);

            string desktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Controller.lnk");
            if (File.Exists(desktopLink)) File.Delete(desktopLink);

            Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);

            if (Directory.Exists(installDir))
            {
                foreach (string file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
                {
                    if (string.Equals(file, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(file); } catch { }
                }
            }

            message = "Controller uninstalled cleanly.";
            return true;
        }
        catch (Exception ex)
        {
            message = $"Uninstall error: {ex.Message}";
            return false;
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetExe, string workingDir, string description)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        object? shell = Activator.CreateInstance(shellType);
        if (shell is null) return;
        try
        {
            dynamic lnk = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [shortcutPath])!;
            lnk.TargetPath = targetExe;
            lnk.WorkingDirectory = workingDir;
            lnk.Description = description;
            lnk.Save();
            Marshal.FinalReleaseComObject(lnk);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }
}

public partial class MainWindow : Window
{
    private readonly bool _isUninstall;

    public MainWindow(bool isUninstall)
    {
        InitializeComponent();
        _isUninstall = isUninstall;
        DriverCheckText.Text = InstallEngine.CheckViGEmBusStatus();
        PathLabel.Text = $"Install folder: {InstallEngine.DefaultInstallDir}";

        if (_isUninstall)
        {
            ActionButton.Content = "Uninstall Controller";
            DesktopShortcutCheck.Visibility = Visibility.Collapsed;
            StatusText.Text = "Ready to remove Controller and its shortcuts.";
        }
        else
        {
            StatusText.Text = "Ready to install Controller v1.0.0.";
        }
    }

    private void OnActionClick(object sender, RoutedEventArgs e)
    {
        bool ok = _isUninstall
            ? InstallEngine.Uninstall(out string msg)
            : InstallEngine.Install(DesktopShortcutCheck.IsChecked == true, out msg);

        StatusText.Text = msg;
        if (ok && !_isUninstall)
        {
            ActionButton.Content = "Launch Controller";
            ActionButton.Click -= OnActionClick;
            ActionButton.Click += (_, _) =>
            {
                string exe = Path.Combine(InstallEngine.DefaultInstallDir, "Controller.exe");
                if (File.Exists(exe))
                {
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                }
                Close();
            };
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
