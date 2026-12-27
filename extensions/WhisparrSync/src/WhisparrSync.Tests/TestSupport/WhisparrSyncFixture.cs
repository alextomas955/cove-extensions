namespace WhisparrSync.Tests.TestSupport;

internal static class WhisparrSyncFixture
{
    internal static global::WhisparrSync.WhisparrSync Create()
        => ShippedExtension.Create<global::WhisparrSync.WhisparrSync>();
}
