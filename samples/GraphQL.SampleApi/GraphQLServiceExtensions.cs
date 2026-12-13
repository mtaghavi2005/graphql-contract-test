using HotChocolate.Execution.Configuration;

namespace GraphQL.SampleApi;

public static class GraphQLServiceExtensions
{
    public static IRequestExecutorBuilder AddSampleGraphQL(this IServiceCollection services) =>
        services.AddGraphQLServer()
            .AddQueryType<Query>()
            .AddMutationType<Mutation>();
}
