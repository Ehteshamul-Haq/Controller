using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace NexusController.Desktop.Services;

public static class DesktopSystemService
{
    public const string BrandName = "CodeSpecter";
    public const string ProductName = "Controller";
    public const string DeveloperName = "Ehteshamul Haque";
    public const string CompanyWebsiteUrl = "https://codespecters.com";
    public const string PortfolioWebsiteUrl = "https://eh.codespecters.com";
    public const string AndroidWebGuideUrl = "https://controller.codespecters.com/android";
    public const string GitHubRepoUrl = "https://github.com/Ehteshamul-Haq/Controller";
    public const string GitHubReleasesUrl = "https://github.com/Ehteshamul-Haq/Controller/releases/latest";
    public const string DefaultVideoTutorialUrl = "https://github.com/Ehteshamul-Haq/Controller#video-tutorial";

    private const string StartupRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "CodeSpecterController";

    public static string GetAppVersion()
    {
        var infoAttr = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        if (infoAttr is not null && !string.IsNullOrWhiteSpace(infoAttr.InformationalVersion))
        {
            return infoAttr.InformationalVersion.Split('+')[0];
        }
        return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
    }

    public static bool TryOpenExternalUrl(string url, out string errorMessage)
    {
        errorMessage = string.Empty;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            errorMessage = $"Invalid URL: {url}";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = $"Unable to open browser for {uri.AbsoluteUri}: {ex.Message}";
            return false;
        }
    }

    public static bool IsStartWithWindowsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKeyPath, writable: false);
            return key?.GetValue(StartupValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetStartWithWindows(bool enabled, out string error)
    {
        error = string.Empty;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(StartupRunKeyPath);
            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    error = "Unable to resolve current executable path.";
                    return false;
                }
                key.SetValue(StartupValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static string CheckFirewallStatusSummary()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "advfirewall firewall show rule name=all",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return "Unable to query Windows Firewall.";
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);

            bool hasRule = output.Contains("Controller", StringComparison.OrdinalIgnoreCase) &&
                           (output.Contains("42812", StringComparison.OrdinalIgnoreCase) ||
                            output.Contains("Controller.exe", StringComparison.OrdinalIgnoreCase));
            return hasRule
                ? "Firewall rule referencing Controller / port 42812 detected."
                : "No dedicated Controller rule detected yet. If your phone times out on Wi-Fi, allow UDP 42810, 42812 and TCP 42811 in Windows Defender Firewall.";
        }
        catch (Exception ex)
        {
            return $"Firewall check skipped: {ex.Message}";
        }
    }
}
