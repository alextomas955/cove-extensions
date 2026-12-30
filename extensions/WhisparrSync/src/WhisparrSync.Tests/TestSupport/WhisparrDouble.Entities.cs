using System.Net;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    public List<JsonObject> Studios { get; } = [];

    public List<JsonObject> Performers { get; } = [];

    public JsonObject HoldsStudio(string foreignId, bool monitored = true)
        => HoldsEntity(Studios, "POST studio", foreignId, monitored);

    public JsonObject HoldsPerformer(string foreignId, bool monitored = true)
        => HoldsEntity(Performers, "POST performer", foreignId, monitored);

    public JsonObject Holds(string kind, string foreignId, bool monitored = true)
        => kind == "studio" ? HoldsStudio(foreignId, monitored) : HoldsPerformer(foreignId, monitored);

    private HttpResponseMessage? Entities(SentRequest sent)
        => EntityRoutes(sent, "studio", Studios, "studioIds", "RefreshStudios", "studioForeignId")
            ?? EntityRoutes(
                sent, "performer", Performers, "performerIds", "RefreshPerformers", "performerForeignIds");

    private HttpResponseMessage? EntityRoutes(
        SentRequest sent, string route, List<JsonObject> held, string ids, string refresh, string link)
    {
        if (sent.Is(HttpMethod.Post, route))
        {
            return AddEntity(sent.Json!.AsObject(), route, held, ids, refresh);
        }

        if (sent.Is(HttpMethod.Put, route + "/editor"))
        {
            return EditEntities(sent.Json!.AsObject(), held, ids);
        }

        if (sent.Method == HttpMethod.Put && IdUnder(sent, route) is { } id)
        {
            return ReplaceEntity(held, id, sent.Json!.AsObject());
        }

        if (sent.Is(HttpMethod.Post, route + "/list"))
        {
            return Ok(ListOf(held.Where(row => Names(sent, row))));
        }

        if (sent.Method != HttpMethod.Get || !sent.Route.StartsWith(route + "/", StringComparison.Ordinal))
        {
            return null;
        }

        var parts = sent.Route.Split('/');
        if (Find(held, parts[1]) is not { } named)
        {
            return NotFound();
        }

        return parts is [_, _, "works"]
            ? Ok(AsWorks(Scenes.Where(scene => Links(scene[link], parts[1]))))
            : Ok(named);
    }

    private HttpResponseMessage AddEntity(
        JsonObject body, string route, List<JsonObject> held, string ids, string refresh)
    {
        if (WrongIn(body) is { Count: > 0 } wrong)
        {
            return BadRequest(wrong);
        }

        var foreignId = Text(body, "foreignId")!;
        var already = Find(held, foreignId);
        if (already is not null && Text(already, "visibility") == "visible")
        {
            return route == "studio"
                ? Created(already)
                : Json(HttpStatusCode.Conflict, Captured("POST performer", 409).ToJsonString());
        }

        var row = already ?? HoldsEntity(held, "POST " + route, foreignId, monitored: true);
        Apply(row, body);
        row["visibility"] = "visible";
        if (already is null || Flag(row, "monitored"))
        {
            Synced(refresh, ids, Id(row));
        }

        return Created(row);
    }

    // What the body leaves out is gone, because the body is the whole entity.
    private HttpResponseMessage ReplaceEntity(List<JsonObject> held, int id, JsonObject body)
    {
        if (held.TrueForAll(row => Id(row) != id))
        {
            return NotFound();
        }

        return WrongIn(body) is { Count: > 0 } wrong ? BadRequest(wrong) : Accepted(Replaced(held, id, body));
    }

    private HttpResponseMessage EditEntities(JsonObject body, List<JsonObject> held, string ids)
    {
        var asked = body[ids]!.AsArray().Select(id => id!.GetValue<int>()).ToList();
        var missing = asked.Find(id => held.TrueForAll(row => Id(row) != id));
        if (missing != 0)
        {
            return Json(
                HttpStatusCode.NotFound,
                Captured("PUT studio/editor", 404).ToJsonString().Replace("9999", Spelled(missing), StringComparison.Ordinal));
        }

        if (body.ContainsKey("qualityProfileId") && WrongIn(body) is { Count: > 0 } wrong)
        {
            return BadRequest(wrong);
        }

        var changed = held.Where(row => asked.Contains(Id(row))).ToList();
        foreach (var row in changed)
        {
            Apply(row, body);
            if (Flag(row, "monitored"))
            {
                row["visibility"] = "visible";
            }
        }

        return Accepted(ListOf(changed));
    }

    private JsonObject HoldsEntity(
        List<JsonObject> held, string captured, string foreignId, bool monitored)
    {
        var row = Find(held, foreignId) ?? Added(held, Captured(captured).AsObject());
        row["foreignId"] = foreignId;
        row["monitored"] = monitored;
        row["visibility"] = "visible";
        row["whisparrMonitorNewItems"] = true;
        return row;
    }
}
