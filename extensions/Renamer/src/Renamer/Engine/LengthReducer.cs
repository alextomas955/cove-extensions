using Renamer.Options;

namespace Renamer.Engine;

// Measures the path below the library folder only. The planner checks the full path, which the engine
// does not know.
public static class LengthReducer
{
    public static bool FitsBoth(string folder, string name, string ext, RenamerOptions o)
    {
        int filenameLen = name.Length + ext.Length;
        int sep = folder.Length > 0 ? 1 : 0;
        int fullLen = folder.Length + sep + name.Length + ext.Length;
        return filenameLen <= o.FilenameMax && fullLen <= o.FullPathMax;
    }

    // Also returns the dropped fields, in drop order.
    public static (RenamerResult result, IReadOnlyList<string> dropped) Fit(
        string folder,
        string name,
        string ext,
        RenamerOptions o,
        Func<IReadOnlyCollection<string>, (string folder, string name)> reRenderWithout)
    {
        var dropped = new List<string>();
        foreach (var field in o.DropOrder)
        {
            if (FitsBoth(folder, name, ext, o))
            {
                break;
            }

            dropped.Add(field);
            (folder, name) = reRenderWithout(dropped);
        }

        if (!FitsBoth(folder, name, ext, o))
        {
            name = HardTruncate(folder, name, ext, o);
        }

        return (new RenamerResult(folder, name, ext), dropped);
    }

    private static string HardTruncate(string folder, string name, string ext, RenamerOptions o)
    {
        int byFilename = o.FilenameMax - ext.Length;
        int sep = folder.Length > 0 ? 1 : 0;
        int byFullPath = o.FullPathMax - folder.Length - sep - ext.Length;
        int budget = Math.Min(byFilename, byFullPath);
        if (budget < 0)
        {
            budget = 0;
        }

        if (name.Length <= budget)
        {
            return name;
        }

        // Never cut between the halves of a surrogate pair. Nothing after this would repair it.
        if (budget > 0 && char.IsHighSurrogate(name[budget - 1]))
        {
            budget--;
        }

        return name[..budget];
    }
}
