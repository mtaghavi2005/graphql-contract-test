using System.Diagnostics;

var directory = new DirectoryInfo(Environment.CurrentDirectory);
while (directory is not null &&
       !File.Exists(Path.Combine(directory.FullName, "GraphQL.SampleApi", "GraphQL.SampleApi.csproj")))
{
    directory = directory.Parent;
}

if (directory is null)
{
    Console.Error.WriteLine("Run from within the repository checkout.");
    return 2;
}

var root = directory.FullName;
var schemas = Path.Combine(root, "GraphQL.ContractTests", "Schemas");
var approved = Path.Combine(schemas, "approved-api.graphql");
var received = Path.Combine(schemas, "current-api.received.graphql");
var baseline = Path.Combine(schemas, "baseline-api.graphql");

if (args.Length != 1 || (args[0] != "approve" && args[0] != "status"))
{
    Console.WriteLine("Usage: dotnet run --project GraphQL.SchemaApproval -- [status|approve]");
    return 2;
}

if (!File.Exists(baseline))
{
    Console.Error.WriteLine("Missing immutable compatibility baseline; refusing approval.");
    return 2;
}

if (File.Exists(received))
{
    File.Delete(received);
}

var psi = new ProcessStartInfo("dotnet")
{
    WorkingDirectory = root,
    RedirectStandardError = true,
    RedirectStandardOutput = true,
    UseShellExecute = false
};

foreach (var value in new[] {
    "run", "--project", Path.Combine(root, "GraphQL.SampleApi", "GraphQL.SampleApi.csproj"),
    "--no-launch-profile", "--", "schema", "export", "--output", received
})
{
    psi.ArgumentList.Add(value);
}

using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start schema exporter");
var stdout = process.StandardOutput.ReadToEndAsync();
var stderr = process.StandardError.ReadToEndAsync();
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
try
{
    await process.WaitForExitAsync(timeout.Token);
}
catch (OperationCanceledException)
{
    if (!process.HasExited) process.Kill(entireProcessTree: true);
    throw new TimeoutException("Schema export exceeded three minutes.");
}

if (process.ExitCode != 0 || !File.Exists(received))
{
    Console.Error.WriteLine($"Schema export failed: {await stderr}\n{await stdout}");
    return 1;
}

var current = (await File.ReadAllTextAsync(received)).Replace("\r\n", "\n").Trim();
var previous = File.Exists(approved)
    ? (await File.ReadAllTextAsync(approved)).Replace("\r\n", "\n").Trim()
    : null;
if (current == previous)
{
    Console.WriteLine("No snapshot changes.");
    return 0;
}

Console.WriteLine($"Schema changed. Review received SDL: {received}");
Console.WriteLine($"Approved SDL: {approved}");
if (args[0] == "status")
{
    Console.WriteLine("Run 'dotnet run --project GraphQL.SchemaApproval -- approve' to accept the snapshot.");
    return 0;
}

// Explicit opt-in; this deliberately never updates baseline-api.graphql.
// CI still enforces compatibility with the independent published baseline.
await File.WriteAllTextAsync(approved, await File.ReadAllTextAsync(received));
Console.WriteLine("Snapshot approved. baseline-api.graphql was not modified.");
return 0;
