namespace WhisparrSync.Tests.Invariants;

// The class of work each member of the outbound seam does, which the invariants classify it by.
// Only a read is ever re-issued; see WhisparrRetryPolicy.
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
