using GraphQL.SampleApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSampleGraphQL();

var app = builder.Build();
app.MapGraphQL();

// The v16 CLI also supports exporting the executable ASP.NET Core schema on demand:
// dotnet run --project samples/GraphQL.SampleApi -- schema export --output candidate.graphql
return await app.RunWithGraphQLCommandsAsync(args);
