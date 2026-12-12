using System.Diagnostics;
using System.Text;

namespace GraphQL.ContractTests.Contract;

internal static class ExternalProcess
{
    internal static async Task<string> ExecuteAsync(
        string executable, string workingDirectory, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ??
                            throw new InvalidOperationException($"Could not start '{executable}'.");

        // Drain both streams while the child executes to avoid pipe deadlocks.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));

        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw new TimeoutException($"'{executable}' exceeded the three-minute timeout.");
        }

        var output = await stdout;
        var error = await stderr;

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"'{executable} {string.Join(" ", arguments)}' failed ({process.ExitCode}).\n{error}\n{output}");

        return output;
    }
}
