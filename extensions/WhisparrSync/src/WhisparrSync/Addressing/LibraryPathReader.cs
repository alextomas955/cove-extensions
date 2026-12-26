using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;

namespace WhisparrSync.Addressing;

/// <summary>Reads what the settings page says about every Cove library folder.</summary>
/// <remarks>
/// Run inside a scope elevated to System, as a setup check is: a folder is compared through one of
/// the library's own files, and any other reader can be answered no file with no error. It writes
/// nothing, so opening the page neither records a refusal nor clears one.
/// </remarks>
internal sealed class LibraryPathReader(
    WhisparrAccess whisparr, ICoveLibraryPort library, FolderAddressPort addressing)
{
    public async Task<FolderAgreementView> ReadAsync(CancellationToken ct)
    {
        var stored = (await whisparr.Options.LoadAsync(ct).ConfigureAwait(false)).InstanceSettings;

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
        var binding = await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false);

        return binding is null || whisparr.Setup.UnreachableAt(binding.BaseAddress.ToString())
            ? [.. roots.Select(root => new AddressedFolder(
                null, FolderAgreementRefusal.ProbeCouldNotBeRead, root, []))]
            : await addressing.AgreedRootsAsync(
                new FolderAddressTarget(binding, whisparr.Instances(binding)), roots, ct)
                .ConfigureAwait(false);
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
            _ => asked ? LibraryPathState.NeedsPath : LibraryPathState.NotFoundInWhisparr,
        };
}
