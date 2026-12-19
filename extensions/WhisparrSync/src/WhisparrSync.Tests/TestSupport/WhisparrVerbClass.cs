namespace WhisparrSync.Tests.TestSupport;

// The class of work each member of the outbound seam does, as the invariant tests classify it.
public enum WhisparrVerbClass
{
    // Only reads. Re-issuing one creates nothing and grabs nothing.
    Read,

    // Changes the instance's own configuration.
    Configure,

    // Changes what an instance monitors.
    Act,

    // The one class that can make an instance download.
    Grab,
}
