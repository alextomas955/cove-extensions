using Microsoft.AspNetCore.Mvc;
using WhisparrSync.Contracts;

namespace WhisparrSync.Missing;

// The two members that decide which scenes are listed, which is all a run over every listed scene
// reads.
internal sealed record MissingListNarrowing(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters);

// What a whole-list run marks, and which way. The way comes from the route the reader pressed,
// never from a value the request carries.
internal sealed record MissingMarkAll(MissingListNarrowing Narrowing, MissingBulkVerb Verb);

// What a reader asked one page of the catalogue to be. Every member that narrows does so over the
// whole catalogue rather than the page that happened to load.
internal sealed record MissingNarrowing(
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "perPage")] int? PerPage,
    [FromQuery(Name = "sort")] string? Sort,
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters,
    [FromQuery(Name = "menusHeld")] bool? MenusHeld,
    [FromQuery(Name = "fresh")] bool? Fresh);
