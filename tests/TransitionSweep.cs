using System.Globalization;
using System.Reflection;
using SCSpineLite;
using Spine;

static class TransitionSweep
{
    public static void Run()
    {
        int models = 0, frames = 0, assertions = 0, pairs = 0;
        var failures = new List<string>();
        foreach (var path in TestModels.ReadList())
        {
            var data = new SkeletonJson(new Atlas(System.IO.Path.ChangeExtension(path, ".atlas"), new Loader())).ReadSkeletonData(path);
            var playback = new ScPlayback(data);
            var actual = new Skeleton(data);
            var expected = new Skeleton(data);
            var bodies = data.Animations.Where(a => a.Name.StartsWith("shy") || a.Name.StartsWith("sad")
                || a.Name.StartsWith("anger") || a.Name.StartsWith("smile") || a.Name.StartsWith("surp")).ToArray();
            var faces = data.Animations.Where(a => a.Name.StartsWith("face_") && a.Duration > 0).ToArray();
            if (bodies.Length < 2 || faces.Length == 0) continue;
            models++;
            for (int pair = 0; pair < Math.Min(8, bodies.Length); pair++)
            {
                var from = bodies[pair];
                var to = bodies[(pair + bodies.Length / 2) % bodies.Length];
                foreach (var face in faces.Take(4))
                {
                    pairs++;
                    var basis = new ScAnimationSelection(new(from.Name, true), new(face.Name, true), default, null);
                    var target = new ScAnimationSelection(new(to.Name, true), new(face.Name, true), default, null);
                    // An unchanged expression follows its existing clock while the body transitions.
                    foreach (float t in new[] { 0f, 0.05f, 0.15f, 0.3f, 0.45f, 0.7f, 1.1f, 0.05f })
                    {
                        playback.Apply(actual, basis, [new ScOverlay(target, t)], 7 + t, false);
                        playback.Apply(expected, basis, [], 7 + t, false);
                        frames++;
                        foreach (var line in face.Timelines)
                        {
                            if (line is EventTimeline || line is DeformTimeline) continue;
                            var got = Value(line, actual);
                            var wanted = Value(line, expected);
                            if (got is null) continue;
                            assertions++;
                            if (got != wanted && failures.Count < 15)
                                failures.Add($"{path}: {from.Name}->{to.Name}+{face.Name} at {t}, {line.GetType().Name} #{line.PropertyId}: {got} != {wanted}");
                        }
                    }
                }
            }
        }
        Console.WriteLine($"Sweep: {models} models, {pairs} combinations, {frames} frames, {assertions} expression checks.");
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }

    static string? Value(Timeline line, Skeleton skeleton)
    {
        static string F(params float[] values) => string.Join(",", values.Select(v => v.ToString("F4", CultureInfo.InvariantCulture)));
        return line switch
        {
            RotateTimeline r => F(skeleton.Bones.Items[r.BoneIndex].Rotation),
            ScaleTimeline r => F(skeleton.Bones.Items[r.BoneIndex].ScaleX, skeleton.Bones.Items[r.BoneIndex].ScaleY),
            ShearTimeline r => F(skeleton.Bones.Items[r.BoneIndex].ShearX, skeleton.Bones.Items[r.BoneIndex].ShearY),
            TranslateTimeline r => F(skeleton.Bones.Items[r.BoneIndex].X, skeleton.Bones.Items[r.BoneIndex].Y),
            AttachmentTimeline r => skeleton.Slots.Items[r.SlotIndex].Attachment?.Name ?? "(none)",
            ColorTimeline r => F(skeleton.Slots.Items[r.SlotIndex].R, skeleton.Slots.Items[r.SlotIndex].G,
                skeleton.Slots.Items[r.SlotIndex].B, skeleton.Slots.Items[r.SlotIndex].A),
            TwoColorTimeline r => F(skeleton.Slots.Items[r.SlotIndex].R, skeleton.Slots.Items[r.SlotIndex].G,
                skeleton.Slots.Items[r.SlotIndex].B, skeleton.Slots.Items[r.SlotIndex].A,
                skeleton.Slots.Items[r.SlotIndex].R2, skeleton.Slots.Items[r.SlotIndex].G2, skeleton.Slots.Items[r.SlotIndex].B2),
            DrawOrderTimeline => string.Join(",", skeleton.DrawOrder.Select(slot => slot.Data.Name)),
            _ => null,
        };
    }

    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) {}
    }
}
