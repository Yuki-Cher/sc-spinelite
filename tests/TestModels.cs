using System.IO;

static class TestModels
{
    public static string Resolve(string path)
    {
        if (Path.IsPathFullyQualified(path))
            return path;

        return Path.GetFullPath(path, RequiredPath("SC_SPINELITE_MODEL_ROOT"));
    }

    public static IEnumerable<string> ReadList(bool allModels = false)
    {
        var variable = allModels ? "SC_SPINELITE_ALL_MODEL_LIST" : "SC_SPINELITE_MODEL_LIST";
        foreach (var line in File.ReadLines(RequiredPath(variable)))
        {
            var path = line.Trim();
            if (path.Length > 0 && !path.StartsWith('#'))
                yield return Resolve(path);
        }
    }

    static string RequiredPath(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Set {variable} before running this regression.");

        return Path.GetFullPath(value);
    }
}
