using System.Runtime.CompilerServices;
using Cove.Data;

namespace Renamer.Tests.TestSupport;

// Registers the journal tables with CoveContext before the first context is built, as Cove does at startup.
// The registration is static, for the whole process.
internal static class CoveDataExtensionScope
{
    [ModuleInitializer]
    internal static void RegisterForTheRun() => CoveContext.SetDataExtensions([RenamerFixture.Create()]);
}
