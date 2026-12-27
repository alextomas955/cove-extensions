namespace Renamer.Engine;

// FolderPath is relative with forward slashes, and empty when the file stays in its folder. Ext has its
// leading dot.
public readonly record struct RenamerResult(string FolderPath, string Filename, string Ext);
