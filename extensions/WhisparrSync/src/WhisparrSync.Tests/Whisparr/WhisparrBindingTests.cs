using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class WhisparrBindingTests
{
    private const string Key = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";

    // Matching what the address reader does: the authority is rebuilt, so credentials a user
    // embedded cannot travel on the binding. The scheme, the port and the path are kept.
    [Fact]
    public void AnAddressCarryingUserInfoDoesNotKeepIt()
    {
        var binding = new WhisparrBinding(new Uri("https://someone:secret@host.example:6969/whisparr"), Key);

        Assert.Equal(new Uri("https://host.example:6969/whisparr"), binding.BaseAddress);
        Assert.Equal("", binding.BaseAddress.UserInfo);
    }

    [Fact]
    public void TheRenderedBindingDoesNotCarryTheKey()
    {
        var rendered = new WhisparrBinding(new Uri("http://host.example:6969/"), Key).ToString();

        Assert.DoesNotContain(Key, rendered, StringComparison.Ordinal);
        Assert.Contains("host.example", rendered, StringComparison.Ordinal);
    }
}
