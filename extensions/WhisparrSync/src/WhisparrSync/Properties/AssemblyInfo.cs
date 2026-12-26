using System.Runtime.CompilerServices;

// A compile-time-only grant: it adds no runtime or host assembly reference to the deployed
// WhisparrSync.dll.
[assembly: InternalsVisibleTo("WhisparrSync.Tests")]
