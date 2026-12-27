namespace Cove.Extensions.Shared.Tests;

// Note has a default and allows null, so a stored null in it is a real value.
public sealed record ToyOptions
{
    public string Name { get; init; } = "default-name";

    public List<string> Items { get; init; } = ["first", "second"];

    public ToyNested Nested { get; init; } = new();

    public string? Note { get; init; } = "default-note";

    public int Count { get; init; } = 3;
}

public sealed record ToyCollections
{
    public string Name { get; init; } = "default-name";

    public List<ToyNested> Rules { get; init; } = [];

    public List<ToyNested?> OptionalRules { get; init; } = [];

    public Dictionary<string, ToyNested> Map { get; init; } = [];
}

public sealed record ToyNested
{
    public string Label { get; init; } = "nested-label";

    public List<int> Ids { get; init; } = [7];
}
