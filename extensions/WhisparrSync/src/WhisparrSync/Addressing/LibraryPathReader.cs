using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>Reads what the settings page says about every Cove library folder.</summary>
/// <remarks>
/// Run inside a scope elevated to System, as a setup check is: a folder is compared through one of
/// the library's own files, and any other reader can be answered no file with no error. It writes
/// nothing, so opening the page neither records a refusal nor clears one.
/// </remarks>
internal sealed class LibraryPathReader(
    OptionsStore options,
    WhisparrTargets targets,
    SetupReadingHold setup,
    CoveLibraryPort library,
    FolderAddressPort addressing)
{
    public async Task<FolderAgreementView> ReadAsync(CancellationToken ct)
    {
        var stored = (await options.LoadAsync(ct).ConfigureAwait(false)).InstanceSettings;

        // Two library paths that differ only by a trailing separator are one folder.
        var roots = library.ReadLibraryRoots()
            .DistinctBy(ImportRootRefusals.NormaliseRoot, StringComparer.Ordinal)
            .ToList();
        var known = roots.Select(ImportRootRefusals.NormaliseRoot).ToHashSet(StringComparer.Ordinal);
        var needed = stored.OutboundRefusals
            .Select(refusal => refusal.Root)
            .ToHashSet(StringComparer.Ordinal);

        var readings = await ReadingsAsync(roots, ct).ConfigureAwait(false);

        return new FolderAgreementView(
            [
                .. readings.Select(reading =>
                {
                    var mapping = OutboundRefusalProjector.MappingFor(
                        stored.OutboundMappings, reading.CoveRoot);
                    var asked = mapping is not null
                        || needed.Contains(ImportRootRefusals.NormaliseRoot(reading.CoveRoot));

                    return new FolderAgreementRootLine(
                        reading.CoveRoot,
                        StateOf(reading.Refusal, asked),
                        reading.InstancePath,
                        mapping,
                        reading.Refusal,
                        reading.Refusal is null
                            ? []
                            : [.. reading.Tried.Take(OutboundRootRefusal.PathsTriedKept)]);
                }),
                .. stored.OutboundMappings
                    .Where(mapping => !known.Contains(mapping.CoveRoot))
                    .Select(mapping => new FolderAgreementRootLine(
                        mapping.CoveRoot,
                        LibraryPathState.NoLongerALibraryPath,
                        InstancePath: null,
                        mapping.InstanceRoot,
                        Refusal: null,
                        PathsTried: [])),
            ]);
    }

    // An instance the held setup reading calls unreachable is not asked: the page that reads this
    // takes that reading too, and each would wait out the same timeout.
    private async Task<IReadOnlyList<AddressedFolder>> ReadingsAsync(
        IReadOnlyList<string> roots, CancellationToken ct)
    {
        var instance = await targets.ClientAsync(ct).ConfigureAwait(false);

        return instance is null || setup.UnreachableAt(instance.Binding.BaseAddress.ToString())
            ? [.. roots.Select(root => new AddressedFolder(
                null, FolderAgreementRefusal.ProbeCouldNotBeRead, root, []))]
            : await addressing.AgreedRootsAsync(instance, roots, ct).ConfigureAwait(false);
    }

    // asked is whether a check or a run needed the folder's path, or a reader stated one. Several
    // paths that fit are a question for the reader whatever asked.
    private static LibraryPathState StateOf(FolderAgreementRefusal? refusal, bool asked)
        => refusal switch
        {
            null => LibraryPathState.Found,
            FolderAgreementRefusal.ProbeCouldNotBeRead => LibraryPathState.NotRead,
            FolderAgreementRefusal.MoreThanOneResolved => LibraryPathState.NeedsPath,
            FolderAgreementRefusal.NoFileToProbeWith => asked
                ? LibraryPathState.NeedsScannedVideo
                : LibraryPathState.NoScannedVideo,
            FolderAgreementRefusal.InstanceDeclaresNoRoot
                or FolderAgreementRefusal.NothingResolved
                or FolderAgreementRefusal.FolderUnderNoLibraryRoot
                => asked ? LibraryPathState.NeedsPath : LibraryPathState.NotFoundInWhisparr,
            _ => throw new UnreachableException(),
        };
}
