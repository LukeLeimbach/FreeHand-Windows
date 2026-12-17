using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace Freehand.Windows.Core;

/// <summary>Runs windows/update.ps1 from the checkout this app was built from.</summary>
public static class Updater
{
    static readonly string Script = Path.Combine(typeof(Updater).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SourceCheckout").Value!,
        "windows", "update.ps1");

    static ProcessStartInfo PowerShell(params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false };
        foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Script }.Concat(args))
            start.ArgumentList.Add(arg);
        return start;
    }

    public static async Task<int> MissingChanges()
    {
        var start = PowerShell("-Check");
        start.CreateNoWindow = start.RedirectStandardOutput = start.RedirectStandardError = true;
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await Task.WhenAll(output, errors, process.WaitForExitAsync(timeout.Token));
            if (process.ExitCode != 0) throw new IOException(errors.Result.Trim());
            return int.Parse(output.Result);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new IOException("The update check timed out.");
        }
    }

    /// <summary>Opens the update in its own console, which waits for this app to close and then starts it again.</summary>
    public static void Start() => Process.Start(PowerShell(
        "-WaitForPid", Environment.ProcessId.ToString(), "-Relaunch", Environment.ProcessPath!));
}
