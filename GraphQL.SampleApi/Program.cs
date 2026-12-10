using GraphQL.SampleApi;

var builder = WebApplication.CreateBuilder(args);

builder.AddGraphQL()
    .AddQueryType<Query>()
    .AddMutationType<Mutation>();

var app = builder.Build();
app.MapGraphQL();

// The v16 CLI exports exactly the executable ASP.NET Core schema used by the app.
// E.g. dotnet run --project GraphQL.SampleApi -- schema export --output candidate.graphql
return await app.RunWithGraphQLCommandsAsync(args);
