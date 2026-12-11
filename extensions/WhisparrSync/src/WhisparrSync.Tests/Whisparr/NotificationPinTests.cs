using System.Text.Json;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Every fact here is transcribed by hand from what the pinned build declared; a pin computed from
// the module it checks agrees with itself forever.
public sealed class NotificationPinTests
{
    private const string SchemaFixture = "whisparr-v5-5.0.0.320-notification-schema-webhook.json";

    [Fact]
    public void TheHeadersFieldTheSecretTravelsInIsAKeyValueList()
    {
        var declared = DeclaredField(SchemaFixture, NotificationPort.HeadersField);

        Assert.NotNull(declared);
        Assert.Equal("keyValueList", declared.Value.GetProperty("type").GetString());
        Assert.Equal("normal", declared.Value.GetProperty("privacy").GetString());
        Assert.False(declared.Value.GetProperty("advanced").GetBoolean());
    }

    // Pinned here rather than in the port. The probe that measured the registration echoed this
    // value, so a literal in production code would be an unverified assumption.
    [Fact]
    public void TheWebhookImplementationIsTheOneTheBuildDeclared()
    {
        using var document = JsonDocument.Parse(ProbeFixtures.Read(SchemaFixture));

        Assert.Equal(
            NotificationPort.WebhookImplementation,
            document.RootElement.GetProperty("implementation").GetString());
    }

    private static JsonElement? DeclaredField(string fixtureFileName, string name)
    {
        using var document = JsonDocument.Parse(ProbeFixtures.Read(fixtureFileName));
        foreach (var field in document.RootElement.GetProperty("fields").EnumerateArray())
        {
            if (field.GetProperty("name").GetString() == name)
            {
                return field.Clone();
            }
        }

        return null;
    }
}
