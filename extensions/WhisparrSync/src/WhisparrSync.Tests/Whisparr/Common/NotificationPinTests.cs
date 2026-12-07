using System.Text.Json;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// Every fact here is transcribed by hand from what the pinned build declared; a pin computed from
// the module it checks agrees with itself forever.
public sealed class NotificationPinTests
{
    private const string SchemaFixture = "whisparr-v5-5.0.0.320-notification-schema-webhook.json";

    // Transcribed by hand, in the order the build declared its fields.
    [Fact]
    public void TheBuildDeclaresTheWebhookFieldsTranscribedForIt()
        => Assert.Equal(
            ["url", "method", "username", "password", "headers"],
            DeclaredFieldNames(SchemaFixture));

    [Fact]
    public void TheHeadersFieldTheSecretTravelsInIsAKeyValueList()
    {
        var declared = DeclaredField(SchemaFixture, WebhookSecretHeader.HeadersField);

        Assert.NotNull(declared);
        Assert.Equal("keyValueList", declared.Value.GetProperty("type").GetString());
        Assert.Equal("normal", declared.Value.GetProperty("privacy").GetString());
        Assert.False(declared.Value.GetProperty("advanced").GetBoolean());
    }

    // A field the schema does not declare is dropped on save, which would leave the secret carried
    // nowhere while the registration reads as stored.
    [Fact]
    public void EveryFieldTheSecretIsWrittenToIsOneTheBuildDeclares()
    {
        var carried = WebhookSecretHeader.Carry("a-secret").Fields;

        Assert.NotEmpty(carried);
        Assert.All(
            carried,
            field => Assert.Contains(field.Name, DeclaredFieldNames(SchemaFixture)));
    }

    // Pinned here rather than in the port. The probe that measured the registration echoed these
    // values, so a literal in production code would be an unverified assumption.
    [Fact]
    public void TheBuildDeclaresTheWebhookImplementationIdentifiers()
    {
        using var document = JsonDocument.Parse(ProbeFixtures.Read(SchemaFixture));

        Assert.Equal("Webhook", document.RootElement.GetProperty("implementation").GetString());
        Assert.Equal("Webhook", document.RootElement.GetProperty("implementationName").GetString());
        Assert.Equal("WebhookSettings", document.RootElement.GetProperty("configContract").GetString());
        Assert.Equal(
            NotificationPort.WebhookImplementation,
            document.RootElement.GetProperty("implementation").GetString());
    }

    // The port reads the flags off the schema entry rather than from a list of its own, so a trigger
    // the build adds is subscribed to without a change here.
    [Fact]
    public void TheTriggerFlagsAreTheOnesTheBuildDeclared()
        => Assert.Equal(
            [
                "includeHealthWarnings",
                "onApplicationUpdate",
                "onDownload",
                "onGrab",
                "onHealthIssue",
                "onHealthRestored",
                "onManualInteractionRequired",
                "onMovieAdded",
                "onMovieDelete",
                "onMovieFileDelete",
                "onMovieFileDeleteForUpgrade",
                "onRename",
                "onUpgrade",
            ],
            TriggerFlagNames(SchemaFixture).Order(StringComparer.Ordinal));

    // A refusal's entries carry different key sets and orderings from one build to another, so the
    // branch reads these two members and nothing else. The expected values are transcribed from
    // the refusals themselves, which is the only form in which a pin can disagree with the code.
    [Fact]
    public void ADuplicateNameRefusalNamesThePropertyAndErrorCodeBothBuildsReported()
    {
        Assert.Equal("Name", NotificationPort.DuplicateNameProperty);
        Assert.Equal("PredicateValidator", NotificationPort.DuplicateNameErrorCode);
    }

    // What the number names is not established. What is established is that deliveries arrived with
    // the method field set to this.
    [Fact]
    public void TheMethodFieldValueDeliveriesArrivedUnderIsPinned()
        => Assert.Equal(1, NotificationPort.PostMethod);

    private static IReadOnlyList<string> DeclaredFieldNames(string fixtureFileName)
    {
        using var document = JsonDocument.Parse(ProbeFixtures.Read(fixtureFileName));
        return
        [
            .. document.RootElement.GetProperty("fields").EnumerateArray()
                .Select(field => field.GetProperty("name").GetString()!)
        ];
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

    private static IReadOnlyList<string> TriggerFlagNames(string fixtureFileName)
    {
        using var document = JsonDocument.Parse(ProbeFixtures.Read(fixtureFileName));
        return
        [
            .. document.RootElement.EnumerateObject()
                .Where(member =>
                    member.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
                    && !member.Name.StartsWith("supports", StringComparison.OrdinalIgnoreCase))
                .Select(member => member.Name)
        ];
    }
}
