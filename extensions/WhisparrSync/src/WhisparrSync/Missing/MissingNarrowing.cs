using Microsoft.AspNetCore.Mvc;
using WhisparrSync.Contracts;

namespace WhisparrSync.Missing;

// What a reader asked the catalogue to be narrowed to. Every member travels to the provider
// unchanged, so it narrows the catalogue rather than the page that happened to load. The count
// route and the run that marks every listed scene bind the same shape, and read only the two
// members that decide which scenes are listed.
internal sealed record MissingCountNarrowing(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters);

// What a whole-list run marks, and which way. The way comes from the route the reader pressed,
// never from a value the request carries.
internal sealed record MissingMarkAll(MissingCountNarrowing Narrowing, MissingBulkVerb Verb);

// The paging and the sort a page read adds on top of the narrowing a count shares with it.
internal sealed record MissingNarrowing(
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "perPage")] int? PerPage,
    [FromQuery(Name = "sort")] string? Sort,
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters,
    [FromQuery(Name = "menusHeld")] bool? MenusHeld,
    [FromQuery(Name = "fresh")] bool? Fresh);
