using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Monitoring;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>How many files of what is being added are under one folder of the library.</summary>
internal delegate Task<int> CountFilesUnder(
    EntityFolderPort files, string folder, bool ignoreCase, CancellationToken ct);

/// <summary>What an add names, with its root folder chosen among the offered ones.</summary>
internal delegate Task<AddDefaultsResolution> ChooseRoot(
    AddDefaults runWide, IReadOnlyList<OfferedRootFolder> offered, CancellationToken ct);

/// <summary>The root folder that an add names, chosen from the files of what is being added.</summary>
/// <remarks>
/// The quality profile stays the run-wide value, but the root does not: registering an entity where
/// none of its files sit leaves the instance holding an entry that can never link anything. An entity
/// owning no file keeps the run-wide root, since it has nothing to derive one from. No folder is
/// composed: folders are built for scenes.
/// <para>
/// Cove stores no path on a studio, so the root is counted from the entity's files and only then
/// resolved to an instance root.
/// </para>
/// <para>
/// The instance refuses an add at a path that is not exactly one of its root folders, and a library
/// root need not be one: a root folder can be inside it, or hold it. So the add names the root folder
/// that holds the files. Where none does, it names the first available one inside the library root, and
/// the first one inside it where none is available. The library root's own path is never named.
/// </para>
/// </remarks>
internal sealed class EntityRoot(
    EntityFolderPort files,
    FolderAddressPort addressing,
    CoveLibraryPort library,
    IExtensionServiceScopeFactory scopes)
{
    internal static CountFilesUnder FilesOfEntity(WhisparrEntityKind kind, int coveId)
        => (files, folder, ignoreCase, ct) => files.FilesUnderAsync(kind, coveId, folder, ignoreCase, ct);

    internal static CountFilesUnder FilesOfVideo(int videoId)
        => (files, folder, ignoreCase, ct) => files.VideoFilesUnderAsync(videoId, folder, ignoreCase, ct);

    // For a request. Cove's per-principal query filters answer a reader with the rows that reader can
    // see, so a count taken as the caller would report an entity that holds files as holding none, and
    // the add would go to the wrong root with no error.
    // The refusals are recorded because the settings page asks for a folder's path, or for a scanned
    // video in it, only where a check or an add needed the folder.
    internal ChooseRoot InASystemScope(FolderAddressTarget target, CountFilesUnder countUnder)
        => async (runWide, offered, ct) =>
        {
            var readings = new List<AddressedFolder>();
            var composed = await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<EntityRoot>()
                    .ComposeAsync(target, countUnder, runWide, offered, readings, ct))
                .ConfigureAwait(false);

            await OutboundRefusalProjector.RecordAsync(
                scopes,
                [.. readings
                    .Where(reading => reading.Refusal is not null)
                    .Select(reading => new FolderAddressRefusal(
                        reading.CoveRoot, reading.Refusal!.Value, reading.Tried))])
                .ConfigureAwait(false);

            return composed;
        };

    // For a job, which reads as System already. Its root readings are not filed: an add-all-missing
    // run's roots were filed when the route enqueued it, and a bulk monitor files what its own linking
    // pass reads. A selection's run and a whole-catalogue run file none.
    internal ChooseRoot InThisScope(FolderAddressTarget target, CountFilesUnder countUnder)
        => (runWide, offered, ct) => ComposeAsync(target, countUnder, runWide, offered, readings: null, ct);

    // The root holding most of the entity's files, with no threshold. A tie takes the root the host's
    // configured order names first, so two runs over one configuration choose the same root. No file
    // is moved and nothing is imported into it.
    private async Task<AddDefaultsResolution> ComposeAsync(
        FolderAddressTarget target,
        CountFilesUnder countUnder,
        AddDefaults runWide,
        IReadOnlyList<OfferedRootFolder> offered,
        List<AddressedFolder>? readings,
        CancellationToken ct)
    {
        string? chosen = null;
        var atChosen = 0;
        foreach (var coveRoot in library.ReadLibraryRoots())
        {
            var count = await countUnder(files, coveRoot, false, ct).ConfigureAwait(false);

            // Strictly greater, so the first root of a tie keeps the choice.
            if (count > atChosen)
            {
                chosen = coveRoot;
                atChosen = count;
            }
        }

        if (chosen is null)
        {
            return AddDefaultsResolution.At(runWide);
        }

        var addressed = await addressing.AgreedRootAsync(target, chosen, ct).ConfigureAwait(false);
        readings?.Add(addressed);

        if (addressed.InstancePath is not { } agreed)
        {
            return AddDefaultsResolution.Refused(MonitorRefusalKind.NoAgreedRootForThisEntity);
        }

        return await AtTheRootFolderHoldingMostAsync(
                chosen, atChosen, agreed, runWide, offered, countUnder, ct)
            .ConfigureAwait(false);
    }

    // Files can be in the library root and in none of its root folders: a download for a scene with no
    // file is placed at the top of the library root.
    //
    // One count per root folder inside the library root, and none where there is no such folder.
    private async Task<AddDefaultsResolution> AtTheRootFolderHoldingMostAsync(
        string coveRoot,
        int atCoveRoot,
        string agreed,
        AddDefaults runWide,
        IReadOnlyList<OfferedRootFolder> offered,
        CountFilesUnder countUnder,
        CancellationToken ct)
    {
        string[] instanceRoots = [.. offered.Select(one => one.Path)];
        var holdingAll = PathText.MostSpecificRoot(agreed, instanceRoots);
        var under = new List<(string RootFolder, int Files)>();
        foreach (var rootFolder in instanceRoots)
        {
            if (rootFolder == holdingAll)
            {
                under.Add((rootFolder, atCoveRoot));
            }
            else if (PathText.TailBelow(rootFolder, agreed) is { } tail
                && PathText.CandidateUnder(coveRoot, tail) is { } inLibrary)
            {
                // Two root folders that differ only in case are two folders, each with its own files.
                var ignoreCase = !instanceRoots.Any(other => other != rootFolder
                    && string.Equals(
                        PathText.PrefixOf(other),
                        PathText.PrefixOf(rootFolder),
                        StringComparison.OrdinalIgnoreCase));
                under.Add((
                    rootFolder, await countUnder(files, inLibrary, ignoreCase, ct).ConfigureAwait(false)));
            }
        }

        string? most = null;
        var atMost = 0;
        foreach (var (rootFolder, held) in under)
        {
            // Root folders nest, and a file belongs to the deepest one that holds it.
            var deeper = under
                .Where(other => rootFolder == PathText.MostSpecificRoot(
                    other.RootFolder,
                    [.. under.Select(one => one.RootFolder)
                        .Where(one => PathText.TailBelow(other.RootFolder, one) is not null)]))
                .Sum(other => other.Files);

            // Strictly greater, so the first root folder of a tie keeps the choice.
            if (held - deeper > atMost)
            {
                most = rootFolder;
                atMost = held - deeper;
            }
        }

        if (most is not null)
        {
            return AddDefaultsResolution.At(runWide with { RootFolderPath = most });
        }

        var inside = offered.Where(folder => under.Exists(one => one.RootFolder == folder.Path));

        return AddDefaultsProjector.FirstAvailable(inside) is { } taken
            ? AddDefaultsResolution.At(runWide with { RootFolderPath = taken })
            : AddDefaultsResolution.Refused(
                new Refusal(MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: agreed));
    }
}
