using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Renamer.Tests.TestSupport;

internal static class LibraryPathsFixture
{
    internal static IServiceCollection AddLibraryPaths(
        this IServiceCollection services, params string[] paths)
        => services.AddSingleton(Config(paths));

    internal static CoveConfiguration Config(params string[] paths)
        => new() { CovePaths = [.. paths.Select(p => new CovePath { Path = p })] };
}
