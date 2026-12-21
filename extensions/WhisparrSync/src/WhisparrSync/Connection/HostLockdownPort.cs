using Cove.Core.Interfaces;

namespace WhisparrSync.Connection;

/// <summary>Whether registering the callback would lock this Cove down.</summary>
/// <remarks>
/// Asked before this product registers its callback in a Whisparr instance. Whisparr verifies a
/// webhook by posting to it, and that post arrives from wherever Whisparr runs, which for a
/// containerised instance is never Cove's own loopback address.
/// <para>
/// While sign-in is off, Cove reads a call it does not trust as local as an instance reachable from
/// outside its own machine: it turns sign-in on, keeps it on, and refuses that call. It does this
/// whether or not the owner account has a password yet. Without one, the operator is sent to set
/// one before going on.
/// </para>
/// <para>
/// The sign-in setting is read on each call rather than captured. Cove writes it at run time, so a
/// value read once at start would answer for a Cove that no longer exists.
/// </para>
/// <para>
/// A host that publishes no configuration answers <see langword="false"/>, which registers as
/// before. The warning exists for a lockout this product can see coming; where it cannot see the
/// setting it has no grounds to report one.
/// </para>
/// </remarks>
internal sealed class HostLockdownPort(CoveConfiguration? configuration)
{
    /// <summary>Whether a call from outside this machine would lock Cove down.</summary>
    public bool WouldLockDown() => configuration is { Auth.Enabled: false };
}
