using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

// Rows a case places by hand, each made from a recorded one.
internal sealed partial class WhisparrDouble
{
    /// <summary>Lists a command that names one studio or performer, at the status given.</summary>
    public JsonObject HoldsCommand(string name, string ids, int id, string status)
    {
        var row = Run(new JsonObject { ["name"] = name, [ids] = new JsonArray(id) });
        row["status"] = status;
        return row;
    }
}
