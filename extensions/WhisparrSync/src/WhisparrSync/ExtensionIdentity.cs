namespace WhisparrSync;

/// <summary>What Cove knows this extension by.</summary>
internal sealed record ExtensionIdentity(string Id, string Name)
{
    /// <summary>What every route of this extension starts with, relative to the host root.</summary>
    public string RouteBase => RouteBaseOf(Id);

    /// <summary>What the type of every job of this extension starts with.</summary>
    /// <remarks>The form Cove gives the type of a job it starts for an extension.</remarks>
    public string JobTypePrefix => "ext:" + Id + ":";

    public static string RouteBaseOf(string id) => "/api/extensions/" + id;
}
