using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GraphQL.ContractTests;

[TestClass]
public sealed class SchemaExportSetup
{
    // AssemblyInitialize runs once before any test, also when the tests are
    // launched directly with "dotnet test" instead of through GitHub Actions.
    [AssemblyInitialize]
    public static async Task ExportCurrentSchema(TestContext _)
    {
        var project = FindSampleApiProject();
        var output = Path.Combine(SchemaContractTests.SchemaDirectory, "current-api.graphql");
        Directory.CreateDirectory(SchemaContractTests.SchemaDirectory);

        // Delete the previous result so a failed export can never test stale SDL.
        if (File.Exists(output))
        {
            File.Delete(output);
        }

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        foreach (var argument in new[]
        {
            "run", "--project", project, "--no-launch-profile", "--",
            "schema", "export", "--output", output
        })
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        if (!process.Start())
        {
            throw new InvalidOperationException("Failed to start the Hot Chocolate schema exporter.");
        }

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
            {
                process.Kill(entireProcessTree: true);
            }

            throw new TimeoutException("Timed out exporting the Hot Chocolate schema.");
        }

        var outputText = await stdout;
        var errorText = await stderr;

        if (process.ExitCode != 0 || !File.Exists(output))
        {
            throw new InvalidOperationException(
                $"Hot Chocolate schema export failed (exit code {process.ExitCode}).\n" +
                $"stdout: {outputText}\nstderr: {errorText}");
        }

        Console.WriteLine($"Exported Hot Chocolate schema to {output}");
    }

    private static string FindSampleApiProject()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "GraphQL.SampleApi", "GraphQL.SampleApi.csproj");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            "Cannot locate GraphQL.SampleApi.csproj. Run the tests from a checkout containing both projects.");
    }
}
