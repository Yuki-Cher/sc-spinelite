using System.ComponentModel;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;

namespace SCSpineLite;

// The immutable item collection detects insertion/removal; notifications detect in-place edits.
internal sealed class SequentialFaceIndex : IDisposable
{
    object? collection;
    Timeline? timeline;
    int revision;
    int builtRevision = -1;
    TachieFaceItem[] items = [];
    readonly Dictionary<(int Layer, int Frame), List<TachieFaceItem>> starts = [];
    readonly Dictionary<(int Layer, int Frame), List<TachieFaceItem>> ends = [];

    public ScOverlay[] GetOverlays(TachieSourceDescription description)
    {
        var active = description.Tachie?.Faces?.Where(f => f.ItemPosition.Frame >= 0
            && f.ItemPosition.Frame < f.ItemDuration.Frame).OrderByDescending(f => f.Layer).ToArray();
        if (active is null) return [];
        var scene = description.Scenes?.OfType<Scene>().FirstOrDefault(s => s.ID == description.SceneId);
        if (scene is null) return SpineLiteSource.GetOverlays(active);
        if (!ReferenceEquals(timeline, scene.Timeline) || !ReferenceEquals(collection, scene.Timeline.Items) || builtRevision != Volatile.Read(ref revision))
        {
            var stamp = Volatile.Read(ref revision);
            Dispose(); timeline = scene.Timeline; collection = timeline.Items;
            items = timeline.Items.OfType<TachieFaceItem>().ToArray();
            foreach (var item in items)
            {
                item.PropertyChanged += Changed;
                if (item.IsHidden || item.Length <= 0) continue;
                Add(starts, (item.Layer, item.Frame), item);
                Add(ends, (item.Layer, item.Frame+item.Length), item);
            }
            builtRevision = stamp;
        }
        var result = new List<ScOverlay>();
        var baseStart = description.TimelinePosition.Frame-description.ItemPosition.Frame;
        foreach (var face in active)
        {
            if (face.FaceParameter is not SpineLiteFaceParameter parameter) continue;
            result.Add(new(parameter.Selection, (float)face.ItemPosition.Time.TotalSeconds,
                (description.ItemPosition.Frame-face.ItemPosition.Frame)/(float)description.FPS));
            var start = description.TimelinePosition.Frame-face.ItemPosition.Frame;
            var current = starts.GetValueOrDefault((face.Layer, start))?
                .FirstOrDefault(i => ReferenceEquals(i.TachieFaceParameter, parameter));
            while (current is not null && ends.TryGetValue((current.Layer, current.Frame), out var candidates))
            {
                TachieFaceItem? previous = null;
                foreach (var candidate in candidates)
                {
                    if (candidate.Frame < baseStart || candidate.Frame >= current.Frame
                        || !ReferenceEquals(candidate.Character, current.Character)) continue;
                    if (previous is not null) { previous = null; break; } // Ambiguous predecessor: use the lower track.
                    previous = candidate;
                }
                if (previous?.TachieFaceParameter is not SpineLiteFaceParameter prior) break;
                current = previous;
                result.Add(new(prior.Selection with { Lip = null },
                    (description.TimelinePosition.Frame-current.Frame)/(float)description.FPS,
                    (current.Frame-baseStart)/(float)description.FPS));
            }
        }
        return result.ToArray();
    }

    static void Add(Dictionary<(int, int), List<TachieFaceItem>> map, (int, int) key, TachieFaceItem item)
    {
        if (!map.TryGetValue(key, out var list)) map.Add(key, list = []);
        list.Add(item);
    }

    void Changed(object? sender, PropertyChangedEventArgs args) => Interlocked.Increment(ref revision);

    public void Dispose()
    {
        foreach (var item in items) item.PropertyChanged -= Changed;
        items = []; collection = null; timeline = null; starts.Clear(); ends.Clear(); builtRevision = -1;
    }
}
