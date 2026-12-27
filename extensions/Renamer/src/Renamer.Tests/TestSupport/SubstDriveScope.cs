namespace Renamer.Tests.TestSupport;

// Tests that map a drive letter do not run at the same time. One of them unmaps its own drive, and another
// test could take that letter before the assertion.
[CollectionDefinition(SubstDriveScope.CollectionName)]
public static class SubstDriveScope
{
    internal const string CollectionName = "subst drive letters";
}
