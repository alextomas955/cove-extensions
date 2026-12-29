using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Engine;
using Renamer.Options;

namespace Renamer.Tests.Options;

public sealed class OptionsStoreTests
{
    // From the model, so a member added later is covered.
    public static TheoryData<string> MembersWithADefault()
    {
        var defaults = new RenamerOptions();
        var data = new TheoryData<string>();
        foreach (var property in typeof(RenamerOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.PropertyType.IsValueType && property.CanWrite && property.GetValue(defaults) is not null)
            {
                data.Add(property.Name);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MembersWithADefault))]
    public async Task LoadAsync_MemberStoredAsNull_TakesItsDefault(string member)
    {
        var fake = new FakeStore();
        await fake.SetAsync(OptionsStore.Key, $$"""{"{{member}}":null}""");

        var loaded = await new OptionsStore(fake, NullLogger.Instance).LoadAsync();

        var property = typeof(RenamerOptions).GetProperty(member)!;
        Assert.Equal(
            JsonSerializer.Serialize(property.GetValue(new RenamerOptions()), RenamerOptions.JsonOptions),
            JsonSerializer.Serialize(property.GetValue(loaded), RenamerOptions.JsonOptions));
    }

    [Fact]
    public async Task LoadAsync_NonPositiveLengthCaps_FallBackToTheDefaults()
    {
        var fake = new FakeStore();
        await fake.SetAsync(OptionsStore.Key, """{"FilenameMax":-5,"FullPathMax":0}""");

        var loaded = await new OptionsStore(fake, NullLogger.Instance).LoadAsync();

        Assert.Equal(new RenamerOptions().FilenameMax, loaded.FilenameMax);
        Assert.Equal(new RenamerOptions().FullPathMax, loaded.FullPathMax);
    }

    // A slash that one of these puts into a finished name would make a folder of the part before it.
    [Fact]
    public async Task LoadAsync_ASlashInAReplacementOrSuffix_IsLeftOut_AndTheRestLoads()
    {
        var fake = new FakeStore();
        await fake.SetAsync(OptionsStore.Key, """
            {"SpaceReplacement":"/","IllegalReplacement":"\\..\\","DuplicateSuffixFormat":"/../({n})","FilenameMax":40}
            """);

        var loaded = await new OptionsStore(fake, NullLogger.Instance).LoadAsync();

        Assert.Equal(
            ("", "..", "..({n})", 40),
            (loaded.SpaceReplacement, loaded.IllegalReplacement, loaded.DuplicateSuffixFormat, loaded.FilenameMax));
        Assert.Equal("My Film", Sanitizer.CleanSegment("My Film", loaded));
    }

    [Fact]
    public async Task LoadAsync_SmallButPositiveLengthCap_IsKeptAsStored()
    {
        // A small limit is a choice. Only one that cannot work is replaced.
        var fake = new FakeStore();
        await fake.SetAsync(OptionsStore.Key, """{"FilenameMax":14,"FullPathMax":40}""");

        var loaded = await new OptionsStore(fake, NullLogger.Instance).LoadAsync();

        Assert.Equal(14, loaded.FilenameMax);
        Assert.Equal(40, loaded.FullPathMax);
    }
}
