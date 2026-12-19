using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Missing;

namespace WhisparrSync;

/// <summary>What an endpoint needs to hand work to the host's job list and run it off the request.</summary>
/// <remarks>
/// A run outlives the request that enqueued it, so it opens a scope of its own rather than holding
/// the request's services. The names a run is titled by are read in the request's own scope, before
/// the run is enqueued.
/// </remarks>
internal sealed record BackgroundWork(
    IJobService Jobs, IServiceScopeFactory Scopes, IEntityNamePort Names);
