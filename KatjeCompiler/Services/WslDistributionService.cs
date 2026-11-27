namespace KatjeCompiler.Services;

public sealed class WslDistributionService
{
    public async Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows()) return [];
        var startInfo = new ProcessStartInfo
        {
            FileName = "wsl.exe",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.Unicode
        };
        startInfo.ArgumentList.Add("--list");
        startInfo.ArgumentList.Add("--quiet");
        using Process process = Start(startInfo, "Windows Subsystem for Linux is not installed or wsl.exe is not available on PATH.");
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        string output = await outputTask.ConfigureAwait(false);
        string error = await errorTask.ConfigureAwait(false);
        if (process.ExitCode != 0) throw new InvalidOperationException($"Could not list WSL distributions: {error.Trim()}");
        return output.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Trim('\0', '*', ' ', '\t'))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static ProcessStartInfo CreateStartInfo(string distribution, string executable, IEnumerable<string> arguments, string? workingDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distribution);
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        var startInfo = new ProcessStartInfo
        {
            FileName = "wsl.exe",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.ArgumentList.Add("--cd");
            startInfo.ArgumentList.Add(ToWslPathIfWindows(workingDirectory));
        }
        startInfo.ArgumentList.Add("--distribution");
        startInfo.ArgumentList.Add(distribution);
        startInfo.ArgumentList.Add("--exec");
        startInfo.ArgumentList.Add(ToWslPathIfWindows(executable));
        foreach (string argument in arguments) startInfo.ArgumentList.Add(ToWslPathIfWindows(argument));
        return startInfo;
    }

    public static string ToWslPathIfWindows(string value)
    {
        if (value.Length < 3 || !char.IsAsciiLetter(value[0]) || value[1] != ':' || value[2] is not ('\\' or '/')) return value;
        return $"/mnt/{char.ToLowerInvariant(value[0])}/{value[3..].Replace('\\', '/')}";
    }

    internal static Process Start(ProcessStartInfo startInfo, string failureMessage)
    {
        try
        {
            return Process.Start(startInfo) ?? throw new InvalidOperationException(failureMessage);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException(failureMessage, exception);
        }
    }
}
