using Microsoft.AspNetCore.Mvc;

namespace WhisparrSync.Missing;

// The two members that decide which scenes are listed.
internal sealed record MissingListNarrowing(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters);

// Each member that narrows does so over the whole catalogue, not over one page.
internal sealed record MissingNarrowing(
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "perPage")] int? PerPage,
    [FromQuery(Name = "sort")] string? Sort,
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters,
    [FromQuery(Name = "fresh")] bool? Fresh);
