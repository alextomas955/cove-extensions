using Microsoft.AspNetCore.Mvc;

namespace WhisparrSync.Missing;

// The two members that decide which scenes are listed, which is all a run over every listed scene
// reads.
internal sealed record MissingListNarrowing(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters);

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
