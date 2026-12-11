using Microsoft.AspNetCore.Mvc;

namespace WhisparrSync.Missing;

// What a reader asked the catalogue to be narrowed to. Every member travels to the provider
// unchanged, so it narrows the catalogue rather than the page that happened to load. The count
// route and the run that marks every listed scene wanted bind the same shape, and read only the two
// members that decide which scenes are listed.
internal sealed record MissingCountNarrowing(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters);

// The paging and the sort a page read adds on top of the narrowing a count shares with it.
internal sealed record MissingNarrowing(
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "perPage")] int? PerPage,
    [FromQuery(Name = "sort")] string? Sort,
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters,
    [FromQuery(Name = "menusHeld")] bool? MenusHeld,
    [FromQuery(Name = "fresh")] bool? Fresh);
