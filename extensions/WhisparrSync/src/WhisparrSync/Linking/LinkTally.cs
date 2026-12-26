using WhisparrSync.Addressing;

namespace WhisparrSync.Linking;

/// <summary>What a run of linking has done so far.</summary>
/// <remarks>Written as each part ends, so a run that is stopped still reports what it did.</remarks>
internal sealed class LinkTally
{
    internal LinkRun Total { get; private set; } = new();

    internal void Add(LinkRun part) => Total = Total.Plus(part);

    internal void AddNotAddressed(AddressedFolder folder)
    {
        if (folder.Refusal is { } refusal)
        {
            Add(new LinkRun
            {
                AddressRefusals = [new FolderAddressRefusal(folder.CoveRoot, refusal, folder.Tried)],
            });
        }
    }
}
