using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class WhisparrBindingTests
{
    private const string Key = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";

    [Fact]
    public void AnAbsoluteHttpAddressAndAKeyAreCarriedTogether()
    {
        var binding = new WhisparrBinding(new Uri("http://whisparr:6969/"), Key);

        Assert.Equal(new Uri("http://whisparr:6969/"), binding.BaseAddress);
        Assert.Equal(Key, binding.ApiKey);
    }

    [Fact]
    public void AnHttpsAddressUnderAPathIsCarriedWithThatPath()
    {
        var binding = new WhisparrBinding(new Uri("https://host.example/whisparr"), Key);

        Assert.Equal(new Uri("https://host.example/whisparr"), binding.BaseAddress);
    }

    // Matching what the address reader does: the authority is rebuilt, so credentials a user
    // embedded cannot travel on the binding.
    [Fact]
    public void AnAddressCarryingUserInfoDoesNotKeepIt()
    {
        var binding = new WhisparrBinding(new Uri("http://someone:secret@host.example:6969/"), Key);

        Assert.Equal(new Uri("http://host.example:6969/"), binding.BaseAddress);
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
