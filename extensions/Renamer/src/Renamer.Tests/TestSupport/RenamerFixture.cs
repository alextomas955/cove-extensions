namespace Renamer.Tests.TestSupport;

internal static class RenamerFixture
{
    internal static Renamer Create() => ShippedExtension.Create<Renamer>();

    internal static RenamerHost CreateWithStore() => ExtensionHarness.CreateUninitialized(new FakeStore());
}
