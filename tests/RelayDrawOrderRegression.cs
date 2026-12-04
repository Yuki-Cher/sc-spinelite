using System.IO;
using SCSpineLite;
using Spine;

static class RelayDrawOrderRegression
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }

    internal static void Run()
    {
        Chiyuki();
        RelayOrderKeyDuringMix();
    }

    static void Chiyuki()
    {
        var path = TestModels.Resolve("ALSTROEMERIA/ChiyukiKuwayama/Spine/20190121/A/data.json");
        var atlas = new Atlas(Path.ChangeExtension(path, ".atlas"), new Loader());
        var data = new SkeletonJson(atlas).ReadSkeletonData(path);
        var skeleton = new Skeleton(data);
        var playback = new ScPlayback(data);
        var basis = new ScAnimationSelection(new("sad1", true), new("face_smile", true),
            new("blank", false), "lip_wait", new("eye_front", true), SkipMainIntro: true);
        var before = basis with { Second = new("face_sad", true), Lip = null, SkipMainIntro = false };
        foreach (var name in new[] { "wait", "wait1", "wait2", "wait3", "wait4" })
        {
            var after = before with { First = new(name, true), Second = new("face_serious", true), Lip = "lip_wait" };
            var hand = skeleton.FindSlot("hand_L_up2");
            var forearm = skeleton.FindSlot("arm_L_bottom_up");
            var body = skeleton.FindSlot("body");
            // End, direct seek into the offending frames, then seek back to the start of the overlap.
            foreach (var frame in new[] { 177784, 177770, 177766, 177776, 177784 })
            {
                playback.Apply(skeleton, basis,
                    [new(after, (frame - 177743) / 60f, 687 / 60f), new(before, (frame - 177461) / 60f, 405 / 60f)],
                    (frame - 177056) / 60f, true);
                var bodyIndex = skeleton.DrawOrder.IndexOf(body);
                if (frame < 177784)
                {
                    Require(hand.A is > 0 and < 1 && forearm.A is > 0 and < 1,
                        $"{name} should retain the old arm's fade at frame {frame}");
                    Require(skeleton.DrawOrder.IndexOf(hand) < bodyIndex
                        && skeleton.DrawOrder.IndexOf(forearm) < bodyIndex,
                        $"{name} brought the outgoing arm in front of the body at frame {frame}");
                }
                else
                    Require(hand.A == 0 && forearm.A == 0 && skeleton.DrawOrder.IndexOf(hand) > bodyIndex,
                        $"{name} should take over draw order after the outgoing arm is hidden");
            }
        }
        Console.WriteLine("PASS Chiyuki: sad1 to each wait animation preserves arm occlusion through the relay and on seeks");
    }

    static void RelayOrderKeyDuringMix()
    {
        var data = new SkeletonData();
        var root = new BoneData(0, "root", null);
        data.Bones.Add(root);
        var skin = new Skin("default");
        data.Skins.Add(skin);
        data.DefaultSkin = skin;
        foreach (var name in new[] { "alternate", "body", "prop" })
        {
            int i = data.Slots.Count;
            data.Slots.Add(new SlotData(i, name, root) { A = i == 0 ? 0 : 1, AttachmentName = name });
            skin.AddAttachment(i, name, new RegionAttachment(name));
        }
        var color = new ColorTimeline(1) { SlotIndex = 0 };
        color.SetFrame(0, 0, 1, 1, 1, 1);
        var cue = new EventTimeline(1);
        cue.SetFrame(0, new Event(0, new EventData("relay")) { String = "bridge" });
        var source = new ExposedList<Timeline> { color, cue };
        data.Animations.Add(new("source", source, 1));
        var bridgeOrder = new DrawOrderTimeline(2);
        bridgeOrder.SetFrame(0, 0, [0, 2, 1]);
        bridgeOrder.SetFrame(1, .8f, [2, 0, 1]);
        data.Animations.Add(new("bridge", new ExposedList<Timeline> { bridgeOrder }, 1));
        var targetOrder = new DrawOrderTimeline(1);
        targetOrder.SetFrame(0, 0, [1, 0, 2]);
        data.Animations.Add(new("target", new ExposedList<Timeline> { targetOrder }, 1));
        // Also cover a target that relies on the setup order instead of authoring its own.
        data.Animations.Add(new("no-order", new ExposedList<Timeline>(), 1));
        var skeleton = new Skeleton(data);
        var playback = new ScPlayback(data);
        var basis = new ScAnimationSelection(new("source", false), default, default, null);
        foreach (var name in new[] { "target", "no-order" })
        {
            var target = basis with { First = new(name, false) };
            Sample(.9f, [2, 0, 1]);
            Sample(.75f, [0, 2, 1]);
            Sample(1.01f, name == "target" ? [1, 0, 2] : [0, 1, 2]);
            void Sample(float time, int[] order)
            {
                playback.Apply(skeleton, basis, [new(target, time, 2)], 2 + time, false);
                Require(skeleton.DrawOrder.Select(s => s.Data.Index).SequenceEqual(order), $"relay order at {name} {time}");
            }
        }
        Console.WriteLine("PASS relay draw-order keys stay active during overlap and release to authored or setup order");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
