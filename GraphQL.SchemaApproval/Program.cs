using GraphQL.ContractCore;

static int Usage()
{
    Console.WriteLine("""
        GraphQL contract commands:
          dotnet run --project GraphQL.SchemaApproval -- status
          dotnet run --project GraphQL.SchemaApproval -- approve <fingerprint> --reason "<why>"
          dotnet run --project GraphQL.SchemaApproval -- update-schema
        """);
    return 2;
}

if (args.Length == 0)
    return Usage();

try
{
    var root = ContractPaths.FindRepositoryRoot(Environment.CurrentDirectory);

    switch (args[0])
    {
        case "status" when args.Length == 1:
        {
            var check = await ContractWorkflow.CheckAsync(root);
            Console.WriteLine($"Breaking changes detected: {check.BreakingChanges.Count}");
            Console.WriteLine($"Not approved: {check.UnapprovedChanges.Count}");
            foreach (var change in check.UnapprovedChanges)
                Console.WriteLine($"{change.Fingerprint}  {change.Path} — {change.Message}");
            if (check.ReceivedReportPath is not null)
                Console.WriteLine("Review: " + check.ReceivedReportPath);

            if (!ContractWorkflow.IsSnapshotInSync(root, check.CurrentSchemaPath))
                Console.WriteLine("NOTE: checked-in SDL differs; run update-schema after approval.");

            return check.UnapprovedChanges.Count == 0 ? 0 : 1;
        }
        case "approve" when args.Length == 4 && args[2] == "--reason":
        {
            var fingerprint = args[1];
            var reason = args[3].Trim();
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("Approval requires a nonempty --reason.");

            // Regenerate and validate the changes before approving a fingerprint.
            var check = await ContractWorkflow.CheckAsync(root);
            var change = check.UnapprovedChanges.SingleOrDefault(x => x.Fingerprint == fingerprint);
            if (change is null)
                throw new InvalidOperationException("Fingerprint is not an unapproved breaking change in the current comparison.");

            var document = BreakingApprovalStore.Load(root);
            document.ApprovedBreakingChanges.Add(new ApprovedBreakingChange
            {
                Fingerprint = change.Fingerprint, Type = change.Type, Path = change.Path,
                Message = change.Message, ApprovedAt = DateTimeOffset.UtcNow, Reason = reason
            });
            await BreakingApprovalStore.SaveAsync(root, document);

            // Reevaluate the already-computed changes without rerunning Docker.
            var remaining = BreakingApprovalStore.NotApproved(check.BreakingChanges, document);
            if (remaining.Count == 0 && check.ReceivedReportPath is not null)
                File.Delete(check.ReceivedReportPath);

            Console.WriteLine("Approved: " + change.Fingerprint);
            Console.WriteLine("Review and commit: " + ContractPaths.Approvals(root));
            Console.WriteLine($"Unapproved changes remaining: {remaining.Count}");
            return remaining.Count == 0 ? 0 : 1;
        }
        case "update-schema" when args.Length == 1:
        {
            // Promotion happens only AFTER an explicit compatibility check against origin/main.
            var check = await ContractWorkflow.CheckAsync(root);
            if (check.UnapprovedChanges.Count > 0)
            {
                Console.Error.WriteLine("Refusing to update the baseline: unapproved breaking changes remain.");
                Console.Error.WriteLine("Review: " + check.ReceivedReportPath);
                return 1;
            }

            var target = ContractPaths.ReferenceSchema(root);
            File.Copy(check.CurrentSchemaPath, target, true);
            Console.WriteLine("Updated the working-tree reference schema: " + target);
            Console.WriteLine("Commit the SDL diff so the next main branch has the new baseline.");
            return 0;
        }
        default:
            return Usage();
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 2;
}
