namespace WhisparrSync.Options;

/// <summary>The stored options and the gate their writes pass through, injected together.</summary>
internal sealed record OptionsWriting(OptionsStore Store, OptionsWriteGate Gate);
