using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SCSpineLite;
using Spine;

static class ClippingRegression
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }

    public static void Run(string label)
    {
        int cases = 0, failures = 0, models = 0;
        foreach (var path in TestModels.ReadList())
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            var data = new SkeletonJson(new Atlas(Path.ChangeExtension(path, ".atlas"), new Loader())).ReadSkeletonData(path);
            var skeleton = new Skeleton(data);
            var playback = new ScPlayback(data);
            var renderer = new SpineSoftRenderer();
            int checkedHere = 0, failedHere = 0;
            foreach (var name in new[] { "shy1", "smile1", "anger1", "sad1", "surp1", "wait1" })
            {
                if (data.FindAnimation(name) is null) continue;
                foreach (var time in new[] { .15f, 1.7f, 3.5f, 5.7f })
                {
                    playback.Apply(skeleton, new(new(name, true), default, default, "lip_smile"), [], time, true);
                    // Hiding an end-slot attachment must be equivalent to making it transparent:
                    // all other visible triangles must stay exactly the same, including draw order.
                    var ends = skeleton.DrawOrder.Where(s => s.Attachment is ClippingAttachment)
                        .Select(s => ((ClippingAttachment)s.Attachment).EndSlot).Where(s => s != null).Distinct().ToArray();
                    foreach (var end in ends)
                    {
                        var slot = skeleton.Slots.Items[end.Index];
                        var attachment = slot.Attachment;
                        if (attachment is null) continue;
                        var alpha = slot.A;
                        slot.A = 0;
                        var expected = renderer.Build(skeleton, out _).Where(t => t.Color.a > 0).ToArray();
                        slot.Attachment = null;
                        var actual = renderer.Build(skeleton, out _).Where(t => t.Color.a > 0).ToArray();
                        slot.Attachment = attachment;
                        slot.A = alpha;
                        cases++; checkedHere++;
                        if (!expected.SequenceEqual(actual)) { failures++; failedHere++; }
                    }
                }
            }
            if (checkedHere > 0) models++;
            Console.WriteLine($"{path}: {checkedHere} cases, {failedHere} failures");
            if (path.Contains("HioriKazano") && path.Replace('\\', '/').Contains("/A/"))
                Render(renderer, skeleton, playback, label);
            renderer.Dispose();
        }
        Console.WriteLine($"TOTAL {models} models, {cases} cases, {failures} failures");
        if (failures != 0) Environment.ExitCode = 1;
    }

    static void Render(SpineSoftRenderer renderer, Skeleton skeleton, ScPlayback playback, string label)
    {
        skeleton.SetToSetupPose(); skeleton.UpdateWorldTransform();
        var canvas = renderer.Measure(renderer.Build(skeleton, out _), null, .4f);
        foreach (var name in new[] { "shy1", "smile1" })
        foreach (var frame in name == "shy1" ? new[] { 104, 105 } : new[] { 170, 171 })
        {
            playback.Apply(skeleton, new(new(name, true), default, default, "lip_smile"), [], frame / 30f, true);
            var bytes = renderer.Rasterize(renderer.Build(skeleton, out _), canvas, out _);
            var bitmap = BitmapSource.Create(canvas.Width, canvas.Height, 96, 96, PixelFormats.Pbgra32, null, bytes, canvas.Width * 4);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create($"outputs/Hiori-{name}-{frame}-{label}.png"); encoder.Save(stream);
        }
    }
}

