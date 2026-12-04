using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Controls;
using SCSpineLite;
using Spine;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Plugin.Voice;
using FrameTime = YukkuriMovieMaker.Player.Video.FrameTime;

static class Program
{
    const string Rinze = "HoukagoClimaxGirls/RinzeMorino/Spine/other/【喫茶くらいまっくす制服】杜野凛世/A/data.json";

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--koito") { KoitoTransitionRegression.Run(args[1]); return; }
        if (args.Length > 0 && args[0] == "--eyes") { EyeTransitionRegression.Run(args[1]); return; }
        if (args.Length > 0 && args[0] == "--all-models") { AllModelAudit.Run(); return; }
        if (args.Length > 0 && args[0] == "--render-audit") { RenderAudit.Run(args[1], args[2]); return; }
        if (args.Length > 0 && args[0] == "--sweep")
        {
            TransitionSweep.Run();
            return;
        }
        if (args.Length > 0 && args[0] == "--clipping")
        {
            ClippingRegression.Run(args.Length > 1 ? args[1] : "fixed");
            return;
        }
        V30Regression.Run();
        RelayDrawOrderRegression.Run();
        MouthRegression.Run();
        SequentialRegression.Run();
        TestDeferredProperties();
        TestManoRelay();
        var path = args.Length > 0 ? args[0] : TestModels.Resolve(Rinze);
        var data = new SkeletonJson(new Atlas(Path.ChangeExtension(path, ".atlas"), new TextureLoaderForTest())).ReadSkeletonData(path);
        var skeleton = new Skeleton(data);
        var playback = new ScPlayback(data);
        var state = (AnimationState)typeof(ScPlayback).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(playback)!;
        var first = data.FindAnimation("shy3") ?? data.Animations.First(a => a.Name.StartsWith("smile"));
        var second = data.FindAnimation("face_anger") ?? data.Animations.First(a => a.Name.StartsWith("face"));
        var third = data.Animations.First(a => a.Name.StartsWith("eye_"));
        var lip = data.FindAnimation("lip_smile") ?? data.Animations.First(a => a.Name.StartsWith("lip_") && a.Duration > 0);
        var selection = new ScAnimationSelection(new(first.Name, false), new(second.Name, true), new(third.Name, false), lip.Name);
        const float time = 0.6f;

        playback.Apply(skeleton, selection, [], time, true);
        var combined = Pose(skeleton);
        playback.Apply(skeleton, selection, [], time, true, lipSilent: true);
        Check(state.GetCurrent(ScPlayback.LipTrack).AnimationTime == 0 && skeleton.FindSlot("mouth").Attachment.Name.Contains("close"),
            "silent interval uses the selected lip closed pose");
        playback.Apply(skeleton, selection, [], time, true);
        Check(state.GetCurrent(0).Animation == first && state.GetCurrent(1).Animation == second
            && state.GetCurrent(2).Animation == third && state.GetCurrent(ScPlayback.LipTrack).Animation == lip, "four independent tracks");
        var expected = new Skeleton(data);
        var reference = new AnimationState(new AnimationStateData(data));
        var chosen = new[] { first, second, third, lip };
        for (int i = 0; i < chosen.Length; i++)
            reference.SetAnimation(i == 3 ? ScPlayback.LipTrack : i, chosen[i], i == 1 || i == 3).TrackTime = time;
        reference.Apply(expected);
        expected.UpdateWorldTransform();
        Check(combined == Pose(expected), "overlay and lip retain full Spine timelines");

        playback.Apply(skeleton, selection, [], time, false);
        Check(state.GetCurrent(ScPlayback.LipTrack).Animation == lip && state.GetCurrent(ScPlayback.LipTrack).TrackTime == 0, "voice end retains selected closed mouth");
        playback.Apply(skeleton, selection with { Third = default }, [], 4f, false);
        playback.Apply(skeleton, selection, [], time, true);
        Check(combined == Pose(skeleton), "seeking reconstructs the same skeleton");
        var face = selection with { First = default, Second = default, Third = default };
        playback.Apply(skeleton, selection, [new ScOverlay(face, 0.2f)], time, true);
        Check(Near(state.GetCurrent(ScPlayback.LipTrack).TrackTime, 0.2f), "voice face uses its own start frame");

        var ordinary = data.Animations.First(a => a.Duration > 0.1f &&
            !Events(a).Any(e => e.Data.Name == "loop_start"));
        playback.Apply(skeleton, new(new(ordinary.Name, true), default, default, null), [], ordinary.Duration + 0.25f, false);
        Check(Near(state.GetCurrent(0).AnimationTime, 0.25f), "ordinary loop wraps at zero");
        var partial = data.Animations.First(a => a.Duration > 0.2f &&
            Events(a).Any(e => e.Data.Name == "loop_start" && e.Time > 0 && e.Time < a.Duration - 0.12f));
        var start = Events(partial).First(e => e.Data.Name == "loop_start").Time;
        var partialSelection = new ScAnimationSelection(new(partial.Name, true), default, default, null);
        playback.Apply(skeleton, partialSelection, [], start / 2, false);
        Check(Near(state.GetCurrent(0).AnimationTime, start / 2), "partial loop keeps its introduction");
        playback.Apply(skeleton, partialSelection, [], partial.Duration + 0.1f, false);
        Check(Near(state.GetCurrent(0).AnimationTime, start + 0.1f), "partial loop returns to loop_start");

        var outgoing = data.Animations.First(a => Events(a).Any(e => e.Data.Name == "relay" &&
            !string.IsNullOrEmpty(e.String) && (data.FindAnimation(e.String)?.Duration ?? 0) > 0.45f));
        var relay = Events(outgoing).First(e => e.Data.Name == "relay").String;
        var target = data.Animations.First(a => a.Name != relay && a != outgoing && a.Duration > 0.1f);
        var baseline = new ScAnimationSelection(new(outgoing.Name, true), default, default, null);
        var change = new ScAnimationSelection(new(target.Name, false), default, default, null);
        playback.Apply(skeleton, baseline, [new ScOverlay(change, 0.1f)], 0.5f, false);
        Check(state.GetCurrent(0).Animation.Name == relay && state.GetCurrent(0).MixingFrom.Animation == outgoing, "SC relay starts before the target");
        var next = data.FindAnimation(relay).Duration;
        playback.Apply(skeleton, baseline, [new ScOverlay(change, next + 0.05f)], 1 + next, false);
        Check(state.GetCurrent(0).Animation.Name == target.Name && state.GetCurrent(0).TrackTime > 0, "relay enters the target");
        TestEditor(path, first.Name, lip.Name);
        TestOutput(path, first.Name, second.Name, third.Name, lip.Name);
    }

    static void TestDeferredProperties()
    {
        foreach (bool bridge in new[] { false, true })
        {
            var data = new SkeletonData();
            data.Bones.Add(new BoneData(0, "root", null));
            data.Slots.Add(new SlotData(0, "face", data.Bones.Items[0]) { AttachmentName = "neutral" });
            data.Slots.Add(new SlotData(1, "mesh", data.Bones.Items[0]) { AttachmentName = "mesh", HasSecondColor = true });
            var skin = new Skin("default");
            skin.AddAttachment(0, "neutral", new RegionAttachment("neutral"));
            skin.AddAttachment(0, "expression", new RegionAttachment("expression"));
            var mesh = new MeshAttachment("mesh") { Vertices = new float[4], WorldVerticesLength = 4 };
            skin.AddAttachment(1, "mesh", mesh);
            data.DefaultSkin = skin;
            data.Skins.Add(skin);
            var source = new RotateTimeline(1) { BoneIndex = 0 };
            source.SetFrame(0, 0, 80);
            var destination = new RotateTimeline(1) { BoneIndex = 0 };
            destination.SetFrame(0, 0.5f, 10);
            var oldLines = new ExposedList<Timeline>(); oldLines.Add(source);
            var newLines = new ExposedList<Timeline>(); newLines.Add(destination);
            var move = new TranslateTimeline(1) { BoneIndex = 0 }; move.SetFrame(0, 0, 7, 9); oldLines.Add(move);
            var moveTo = new TranslateTimeline(1) { BoneIndex = 0 }; moveTo.SetFrame(0, 0.5f, 2, 3); newLines.Add(moveTo);
            var scale = new ScaleTimeline(1) { BoneIndex = 0 }; scale.SetFrame(0, 0, 0.6f, 1.4f); oldLines.Add(scale);
            var scaleTo = new ScaleTimeline(1) { BoneIndex = 0 }; scaleTo.SetFrame(0, 0.5f, 1, 1); newLines.Add(scaleTo);
            var shear = new ShearTimeline(1) { BoneIndex = 0 }; shear.SetFrame(0, 0, 11, 12); oldLines.Add(shear);
            var shearTo = new ShearTimeline(1) { BoneIndex = 0 }; shearTo.SetFrame(0, 0.5f, 0, 0); newLines.Add(shearTo);
            var color = new ColorTimeline(1) { SlotIndex = 0 }; color.SetFrame(0, 0, 0.2f, 0.4f, 0.6f, 0.8f); oldLines.Add(color);
            var colorTo = new ColorTimeline(1) { SlotIndex = 0 }; colorTo.SetFrame(0, 0.5f, 1, 1, 1, 1); newLines.Add(colorTo);
            var tint = new TwoColorTimeline(1) { SlotIndex = 1 }; tint.SetFrame(0, 0, 0.3f, 0.4f, 0.7f, 0.9f, 0.1f, 0.2f, 0.3f); oldLines.Add(tint);
            var tintTo = new TwoColorTimeline(1) { SlotIndex = 1 }; tintTo.SetFrame(0, 0.5f, 1, 1, 1, 1, 0, 0, 0); newLines.Add(tintTo);
            var attachment = new AttachmentTimeline(1) { SlotIndex = 0 }; attachment.SetFrame(0, 0, "expression"); oldLines.Add(attachment);
            var attachmentTo = new AttachmentTimeline(1) { SlotIndex = 0 }; attachmentTo.SetFrame(0, 0.5f, "neutral"); newLines.Add(attachmentTo);
            var deform = new DeformTimeline(1) { SlotIndex = 1, Attachment = mesh }; deform.SetFrame(0, 0, [1, 2, 3, 4]); oldLines.Add(deform);
            var deformTo = new DeformTimeline(1) { SlotIndex = 1, Attachment = mesh }; deformTo.SetFrame(0, 0.5f, [2, 3, 4, 5]); newLines.Add(deformTo);
            var order = new DrawOrderTimeline(1); order.SetFrame(0, 0, [1, 0]); oldLines.Add(order);
            var orderTo = new DrawOrderTimeline(1); orderTo.SetFrame(0, 0.5f, [0, 1]); newLines.Add(orderTo);
            if (bridge)
            {
                var cue = new EventTimeline(1);
                cue.SetFrame(0, new Event(0, new EventData("relay")) { String = "bridge" });
                oldLines.Add(cue);
                data.Animations.Add(new Spine.Animation("bridge", new ExposedList<Timeline>(), 1));
            }
            data.Animations.Add(new Spine.Animation("old", oldLines, 2));
            data.Animations.Add(new Spine.Animation("next", newLines, 2));
            var playback = new ScPlayback(data);
            var skeleton = new Skeleton(data);
            var basis = new ScAnimationSelection(new("old", false), default, default, null);
            var target = new ScAnimationSelection(new("next", false), default, default, null);
            playback.Apply(skeleton, basis, [], 1, false);
            var entryPose = Pose(skeleton);
            var overlayOnly = new ScAnimationSelection(default, new("next", false), default, null);
            playback.Apply(skeleton, basis, [new ScOverlay(overlayOnly, 0.1f)], 1.1f, false);
            Check(entryPose == Pose(skeleton), "a newly added overlay inherits lower properties before its first key");
            foreach (float t in new[] { 0f, 0.05f, 0.15f, 0.35f, 0.49f })
            {
                playback.Apply(skeleton, basis, [new ScOverlay(target, t)], 1 + t, false);
                Check(Near(skeleton.Bones.Items[0].Rotation, 80), $"deferred rotation held, bridge={bridge}, t={t}");
                Check(entryPose == Pose(skeleton), $"attachments, color, transform, draw order and deform held, bridge={bridge}, t={t}");
            }
            playback.Apply(skeleton, basis, [new ScOverlay(target, bridge ? 1.3f : 0.6f)], 2.3f, false);
            Check(Near(skeleton.Bones.Items[0].Rotation, 10), "authored rotation takes ownership");
        }
    }

    static void TestManoRelay()
    {
        var path = TestModels.Resolve("illuminationSTARS/ManoSakuragi/Spine/20180424_1/A/data.json");
        var data = new SkeletonJson(new Atlas(Path.ChangeExtension(path, ".atlas"), new TextureLoaderForTest())).ReadSkeletonData(path);
        var playback = new ScPlayback(data);
        var skeleton = new Skeleton(data);
        var basis = new ScAnimationSelection(new("shy1", true), new("face_surp", true), default, null);
        var target = new ScAnimationSelection(new("surp2", true), new("face_surp", true), default, null);
        var relay = data.FindAnimation("arm_down_R");
        for (int frame = 0; frame < (relay.Duration - 0.3f) * 60; frame++)
        {
            float t = frame / 60f;
            playback.Apply(skeleton, basis, [new ScOverlay(target, t)], 7 + t, false);
            Check(skeleton.FindSlot("mouse").Attachment.Name == "mouth_sad",
                $"Mano relay frame {frame} retains outgoing mouth");
        }
        for (int frame = 90; frame >= 0; frame--)
        {
            float t = frame / 60f;
            playback.Apply(skeleton, basis, [new ScOverlay(target, t)], 7 + t, false);
            if (skeleton.FindSlot("mouse").Attachment.Name == "mouse"
                || skeleton.FindSlot("eye_L_smile").Attachment != null)
                throw new Exception($"Unexpected setup smile at transition frame {frame}");
        }
        Console.WriteLine("PASS complete Mano transition and reverse seek never restore setup smile");
        playback.Apply(skeleton, basis, [new ScOverlay(target, relay.Duration + 1)], 8 + relay.Duration, false);
        Check(skeleton.FindSlot("mouse").Attachment.Name != "mouse", "target replaces held mouth after relay");
    }

    static IEnumerable<Event> Events(Spine.Animation animation) =>
        animation.Timelines.OfType<EventTimeline>().SelectMany(timeline => timeline.Events);

    static string Pose(Skeleton skeleton)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        foreach (var bone in skeleton.Bones)
        {
            writer.Write(bone.WorldX); writer.Write(bone.WorldY); writer.Write(bone.A);
            writer.Write(bone.B); writer.Write(bone.C); writer.Write(bone.D);
        }
        foreach (var slot in skeleton.DrawOrder)
        {
            writer.Write(slot.Data.Name); writer.Write(slot.Attachment?.Name ?? "");
            writer.Write(slot.R); writer.Write(slot.G); writer.Write(slot.B); writer.Write(slot.A);
            writer.Write(slot.R2); writer.Write(slot.G2); writer.Write(slot.B2);
            writer.Write(slot.AttachmentVertices.Count);
            foreach (var vertex in slot.AttachmentVertices) writer.Write(vertex);
        }
        return Convert.ToHexString(SHA256.HashData(bytes.ToArray()));
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
    static void Check(bool pass, string description)
    {
        if (!pass) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }

    static void TestEditor(string path, string first, string lip)
    {
        var item = new SpineLiteItemParameter { AnimationName = first, MouthAnimation = lip };
        var character = new SpineLiteCharacterParameter { SkeletonPath = path };
        var displayed = item.GetType().GetProperties().Where(p => p.GetCustomAttribute<DisplayAttribute>() != null)
            .Select(p => p.GetCustomAttribute<DisplayAttribute>()!.Name).ToArray();
        Check(displayed.Length == 11 && displayed.Contains("附加动作") && displayed.Contains("视线")
            && displayed.Contains("口型") && displayed.Contains("跳过主动作开头"), "Chinese panel with main intro toggle");
        foreach (var propertyName in new[] { "AnimationName", "MouthAnimation" })
        {
            var prop = item.GetType().GetProperty(propertyName)!;
            var attribute = prop.GetCustomAttribute<SpineAnimationSelectorAttribute>()!;
            attribute.CharacterParameter = character;
            var combo = (ComboBox)attribute.Create();
            attribute.SetBindings(combo, item, item, prop);
            Check((string)combo.SelectedValue == (string)prop.GetValue(item)! && combo.Items.Count > 1, propertyName + " binds a saved model animation");
            combo.SelectedIndex = 0;
            Check(string.IsNullOrEmpty(prop.GetValue(item) as string), propertyName + " clears via the first choice");
            attribute.ClearBindings(combo);
        }
    }

    static void TestOutput(string path, string first, string second, string third, string lip)
    {
        using var graphics = new GraphicsDevices();
        using var devices = graphics.CreateContext();
        using var plugin = (ITachieSource2)new SpineLitePlugin().CreateTachieSource(devices);
        var character = new SpineLiteCharacterParameter { SkeletonPath = path, Scale = 0.6f };
        var item = new SpineLiteItemParameter { AnimationName = first, Loop = false, Animation3 = third, MouthAnimation = lip };
        var face = new SpineLiteFaceParameter { Animation2 = second, Loop2 = true, MouthAnimation = lip };

        const int fps = 60;
        const int size = 1024;
        var context = devices.DeviceContext;
        var pixelFormat = new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
        using var target = context.CreateBitmap(new SizeI(size, size), new BitmapProperties1(pixelFormat, 96, 96, BitmapOptions.Target));
        using var readback = context.CreateBitmap(new SizeI(size, size), new BitmapProperties1(pixelFormat, 96, 96, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));

        string Frame(int absolute, int local, int faceTime, double volume, TimelineSourceUsage usage)
        {
            var timeline = new TimelineSourceDescription(new System.Drawing.Size(size, size), new FrameTime(absolute, fps),
                new FrameTime(1000, fps), fps, usage, Guid.Empty, []);
            var clip = new TimelineItemSourceDescription(timeline, local, 240, 0);
            var overlays = new[] { new TachieFaceDescription(new FrameTime(faceTime, fps), new FrameTime(90, fps), 1, face) };
            var tachie = new TachieDescription(character, item, overlays);
            var watch = Stopwatch.StartNew();
            plugin.Update(new TachieSourceDescription(clip, tachie, volume, MouthShape.Silent));
            var ms = watch.ElapsedMilliseconds;

            context.Target = target;
            context.Transform = Matrix3x2.CreateTranslation(size / 2f, size / 2f);
            context.BeginDraw();
            context.Clear(null);
            context.DrawImage(plugin.Output);
            context.EndDraw().CheckError();
            context.Target = null;
            readback.CopyFromBitmap(new Int2(0, 0), target, new RectI(0, 0, size, size)).CheckError();
            var map = readback.Map(MapOptions.Read);
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                Marshal.Copy(map.Bits + y * map.Pitch, pixels, y * size * 4, size * 4);
            readback.Unmap();
            var visible = pixels.Where((_, i) => (i & 3) == 3).Count(a => a > 0);
            Console.WriteLine($"  D2D frame {absolute} / {local}, face {faceTime}: {ms} ms, {visible} visible pixels");
            Check(visible > 10000, "YMM4 Direct2D output is visible");
            return Convert.ToHexString(SHA256.HashData(pixels));
        }

        var paused = Frame(330, 30, 18, 0.02, TimelineSourceUsage.Paused);
        var other = Frame(375, 75, 63, -1, TimelineSourceUsage.Exporting);
        var exported = Frame(930, 30, 18, 0.02, TimelineSourceUsage.Exporting);
        Check(paused == exported && paused != other, "same local frame yields identical Direct2D pixels after seek and export");
        var silent = Frame(330, 30, 18, 0, TimelineSourceUsage.Paused);
        var noise = Frame(330, 30, 18, 0.0001, TimelineSourceUsage.Exporting);
        Check(silent != paused && silent == noise, "silence and near-silence freeze mouth despite active voice clip");
        var resumed = Frame(330, 30, 18, 0.02, TimelineSourceUsage.Exporting);
        Check(resumed == paused, "speech resumes deterministically after silence");
        var quiet = Frame(330, 30, 18, -1, TimelineSourceUsage.Paused);
        Check(quiet == silent && quiet != paused, "no voice and silent voice use identical closed-mouth pixels");
    }

    sealed class TextureLoaderForTest : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }
}



