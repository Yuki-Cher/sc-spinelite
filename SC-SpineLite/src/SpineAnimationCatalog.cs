using System.IO;
using System.Text.Json;

namespace SCSpineLite;

internal enum SpineAnimationRole { Main, Expression, Additional, Gaze }

internal static class SpineAnimationCatalog
{
    internal static bool IsGaze(string name) => name.StartsWith("eye_", StringComparison.Ordinal)
        || name is "face_left" or "face_right" or "face_front";

    internal static bool Matches(string name, SpineAnimationRole role)
    {
        if (name == "blank") return true;
        if (ScPlayback.IsLip(name)) return false;
        return role switch
        {
            SpineAnimationRole.Gaze => IsGaze(name),
            SpineAnimationRole.Expression => name.StartsWith("face_", StringComparison.Ordinal) && !IsGaze(name),
            _ => !IsGaze(name) && !name.StartsWith("face_", StringComparison.Ordinal),
        };
    }

    static readonly Dictionary<string, (DateTime Stamp, string[] Names)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string[] GetNames(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return [];
        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            lock (Cache)
            {
                if (Cache.TryGetValue(path, out var cached) && cached.Stamp == stamp)
                    return cached.Names;

                using var stream = File.OpenRead(path);
                using var model = JsonDocument.Parse(stream);
                var names = model.RootElement.GetProperty("animations").EnumerateObject()
                    .Select(animation => animation.Name)
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray();
                if (Cache.Count >= 8) Cache.Clear();
                Cache[path] = (stamp, names);
                return names;
            }
        }
        catch (Exception exception)
        {
            Log.Error("读取动作列表失败", exception);
            return [];
        }
    }
}
