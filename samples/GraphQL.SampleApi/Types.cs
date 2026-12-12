namespace GraphQL.SampleApi;

public sealed record Book(int Id, string Title, string Author);

public sealed class Query
{
    public string Hello() => "Hello, GraphQL!";
    public Book BookById(int id) => new(id, "Domain-Driven Design", "Eric Evans");
}

public sealed class Mutation
{
    public Book CreateBook(string title, string author) =>
        new(1, title, author);
}
