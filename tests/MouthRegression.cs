using System.IO;
using System.Reflection;
using SCSpineLite;
using Spine;

static class MouthRegression
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }

    public static void Run()
    {
        int models = 0, choices = 0;
        foreach (var path in TestModels.ReadList())
        {
            var data = new SkeletonJson(new Atlas(Path.ChangeExtension(path, ".atlas"), new Loader())).ReadSkeletonData(path);
            var skeleton = new Skeleton(data);
            var playback = new ScPlayback(data);
            var state = (AnimationState)typeof(ScPlayback).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(playback)!;
            foreach (var lip in data.Animations.Where(a => a.Name.StartsWith("lip_")))
            {
                var basis = new ScAnimationSelection(default, new("face_cry", true), default, lip.Name);
                // Seek backwards and resume, rather than relying on previous playback state.
                foreach (var t in new[] { 7.2f, .17f, 2.4f })
                {
                    playback.Apply(skeleton, basis, [], t, true, lipSilent: true);
                    var closed = Pose(skeleton);
                    playback.Apply(skeleton, basis, [], t, true);
                    playback.Apply(skeleton, basis, [], t, false);
                    if (closed != Pose(skeleton) || state.GetCurrent(ScPlayback.LipTrack)?.TrackTime != 0)
                        throw new Exception($"No-voice mouth mismatch {path} {lip.Name}");
                    playback.Apply(skeleton, basis with { Lip = null }, [], t, false);
                    if (state.GetCurrent(ScPlayback.LipTrack) is not null) throw new Exception("Unselected lip must release control");
                    playback.Apply(skeleton, basis with { Lip = null }, [new(basis, .2f)], t, false);
                    if (state.GetCurrent(ScPlayback.LipTrack)?.Animation != lip || state.GetCurrent(ScPlayback.LipTrack)?.TrackTime != 0)
                        throw new Exception("Active expression lip must hold while no voice exists");
                }
                choices++;
            }
            models++;
        }
        Console.WriteLine($"PASS no-voice closed mouth: {models} models, {choices} lip choices, three seek positions each");
    }

    static string Pose(Skeleton skeleton) => string.Join(";", skeleton.Bones.Select(b =>
        $"{b.X:R},{b.Y:R},{b.Rotation:R},{b.ScaleX:R},{b.ScaleY:R}")) + "|" +
        string.Join(";", skeleton.Slots.Select(s => s.Attachment?.Name));
}
