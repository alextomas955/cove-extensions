namespace WhisparrSync;

internal sealed record ExtensionIdentity(string Id, string Name)
{
    public string RouteBase => RouteBaseOf(Id);

    /// <summary>The form Cove gives the type of a job it starts for an extension.</summary>
    public string JobTypePrefix => "ext:" + Id + ":";

    public static string RouteBaseOf(string id) => "/api/extensions/" + id;
}
