using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class WhisparrBindingTests
{
    private const string Key = "7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c7c";

    // Credentials in the typed address must not travel on the binding.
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
