using System.IO;
using System.Reflection;
using SCSpineLite;
using Spine;

static class V30Regression
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }

    internal static void Run()
    {
        History();
        SkipMainIntro();
        SkipMainIntroAcrossModels();
        SkinAndDarkReset();
        var nichika = TestModels.Resolve("SHHis/NichikaNanakusa/Spine/20210405/A/data.json");
        var data = Load(nichika);
        var selection = new ScAnimationSelection(new("wait2", true), new("face_wait", true),
            new("yes", false), "lip_surp", new("eye_left", true));
        var skeleton = new Skeleton(data); var playback = new ScPlayback(data);
        playback.Apply(skeleton, selection, [], .6f, true);
        var expected = new Skeleton(data); var native = new AnimationState(new AnimationStateData(data));
        for (int i = 0; i < 4; i++) native.SetAnimation(i, selection.GetTrack(i).Name, selection.GetTrack(i).Loop).TrackTime = .6f;
        native.SetAnimation(ScPlayback.LipTrack, selection.Lip, true).TrackTime = .6f;
        native.Apply(expected); expected.UpdateWorldTransform();
        Check(Pose(expected) == Pose(skeleton), "four official tracks plus independent highest lip track");
        var first = Pose(skeleton);
        playback.Apply(skeleton, selection, [], 6, false);
        playback.Apply(skeleton, selection, [], .6f, true);
        Check(Pose(skeleton) == first, "five-track reverse seek is deterministic");
        Check(SpineAnimationCatalog.Matches("face_left", SpineAnimationRole.Gaze)
            && !SpineAnimationCatalog.Matches("face_left", SpineAnimationRole.Expression)
            && SpineAnimationCatalog.Matches("yes", SpineAnimationRole.Additional)
            && !SpineAnimationCatalog.Matches("lip_sad", SpineAnimationRole.Main), "official exceptional names and channel classifications");
        var loopBasis = selection with { Second = new("yes", false), Third = default };
        playback.Apply(skeleton, loopBasis, [new(loopBasis, .1f)], 2.1f, false);
        var state = (AnimationState)typeof(ScPlayback).GetField("state", BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(playback)!;
        var continued = state.GetCurrent(1).TrackTime;
        playback.Apply(skeleton, loopBasis, [new(loopBasis with { RestartSame = true }, .1f)], 2.1f, false);
        Check(Math.Abs(state.GetCurrent(1).TrackTime-.1f)<.0001f && continued>.1f, "same-name replay is explicit and independent of inheritance");
        playback.Apply(skeleton, loopBasis with { RestartSame = true }, [new(loopBasis, .1f)], 2.1f, false);
        Check(Math.Abs(state.GetCurrent(1).TrackTime-.1f)<.0001f, "standing-item replay policy applies to its overlays");
        Rendering();
    }

    static void SkipMainIntro()
    {
        var amana = TestModels.Resolve("ALSTROEMERIA/AmanaOsaki/Spine/20211130/A/data.json");
        var data = Load(amana);
        var sad = data.FindAnimation("sad1")!;
        var loopStart = sad.Timelines.OfType<EventTimeline>().SelectMany(t => t.Events)
            .First(e => e.Data.Name == "loop_start").Time;
        const float frameTime = 1f / 60;
        var item = new SpineLiteItemParameter { AnimationName = "sad1", Animation2 = "face_sad",
            Animation3 = "blank", Animation4 = "eye_left", MouthAnimation = "lip_sad_s" };
        var face = new SpineLiteFaceParameter { AnimationName = "sad1" };
        var playback = new ScPlayback(data);
        var skeleton = new Skeleton(data);
        var state = (AnimationState)typeof(ScPlayback).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(playback)!;

        playback.Apply(skeleton, item.Selection, [new(face.Selection, 0)], 0, false);
        var opening = Pose(skeleton);
        Check(state.GetCurrent(0).TrackTime == 0, "existing clips default to the authored intro");
        // Compare the full pose to native Spine with only the main track offset.
        var expected = new Skeleton(data);
        ScPlayback.InitializeSkeleton(expected);
        var reference = new AnimationState(new AnimationStateData(data));
        reference.SetAnimation(0, "sad1", false).TrackTime = loopStart;
        reference.SetAnimation(1, "face_sad", false);
        reference.SetAnimation(2, "blank", false);
        reference.SetAnimation(3, "eye_left", false);
        reference.SetAnimation(ScPlayback.LipTrack, "lip_sad_s", false);
        reference.Apply(expected);

        item.SkipMainIntro = true;
        playback.Apply(skeleton, item.Selection, [new(face.Selection, 0)], 0, false);
        var settled = Pose(skeleton);
        Check(settled == Pose(expected) && settled != opening && state.GetCurrent(0).MixingFrom is null,
            "Amana shot cut opens at sad1 loop start with its independent face, gaze and mouth");
        playback.Apply(skeleton, item.Selection, [], sad.Duration - loopStart + frameTime, false);
        Check(Math.Abs(state.GetCurrent(0).TrackTime - loopStart - frameTime) < .0001f,
            "skipped intro stays skipped when the loop wraps");
        playback.Apply(skeleton, item.Selection, [new(face.Selection, 0)], 0, false);
        Check(Pose(skeleton) == settled, "seeking back to the new shot reproduces its settled pose");

        item.SkipMainIntro = false;
        face.SkipMainIntro = true;
        playback.Apply(skeleton, item.Selection, [new(face.Selection, 0)], 1, false);
        Check(Math.Abs(state.GetCurrent(0).TrackTime - loopStart) < .0001f && state.GetCurrent(0).MixingFrom is null,
            "a face clip can cut to the settled pose of a repeated main action");
        face.AnimationName = "wait1";
        var target = data.FindAnimation("wait1")!;
        playback.Apply(skeleton, item.Selection, [new(face.Selection, 0)], 1, false);
        Check(state.GetCurrent(0).Animation.Name == target.Name && state.GetCurrent(0).MixingFrom is null,
            "skipping into a different main action bypasses the outgoing relay");

        var noMarker = data.FindAnimation("yes")!;
        item.AnimationName = noMarker.Name;
        item.SkipMainIntro = true;
        playback.Apply(skeleton, item.Selection, [], 2 * noMarker.Duration + frameTime, false);
        Check(state.GetCurrent(0).TrackTime == noMarker.Duration,
            "an action without a loop marker holds its final frame");
    }

    static void SkipMainIntroAcrossModels()
    {
        int models = 0, startsAtLoop = 0, holdsFinalFrame = 0;
        foreach (var path in TestModels.ReadList())
        {
            var data = Load(path);
            var skeleton = new Skeleton(data);
            var expected = new Skeleton(data);
            ScPlayback.InitializeSkeleton(expected);
            var playback = new ScPlayback(data);
            foreach (var animation in data.Animations.Where(a => a.Duration > 0 && !ScPlayback.IsLip(a.Name)))
            {
                var loopStart = animation.Timelines.OfType<EventTimeline>().SelectMany(t => t.Events)
                    .LastOrDefault(e => e.Data.Name == "loop_start" && e.Time >= 0 && e.Time < animation.Duration);
                // Check each model's authored actions against Spine's own pose at the intended entry point.
                var selection = new ScAnimationSelection(new(animation.Name, true), default, default, null, SkipMainIntro: true);
                playback.Apply(skeleton, selection, [], 0, false);
                expected.SetToSetupPose();
                animation.Apply(expected, 0, loopStart?.Time ?? animation.Duration, false, null!, 1, MixPose.Setup, MixDirection.In);
                Check(Pose(skeleton) == Pose(expected), $"skip intro pose differs for {path} / {animation.Name}", quiet: true);
                if (loopStart is null) holdsFinalFrame++;
                else startsAtLoop++;
            }
            models++;
        }
        Console.WriteLine($"PASS main action entry poses: {models} models, {startsAtLoop} loop starts, {holdsFinalFrame} final frames");
    }

    static void SkinAndDarkReset()
    {
        var data = new SkeletonData(); data.Bones.Add(new BoneData(0,"root",null));
        data.Slots.Add(new SlotData(0,"face",data.Bones.Items[0]) { AttachmentName="lookup", HasSecondColor=true, R2=.1f, G2=.2f, B2=.3f });
        var fallback = new Skin("default"); fallback.AddAttachment(0,"lookup",new RegionAttachment("default-object"));
        var normal = new Skin("normal"); var resolved = new RegionAttachment("normal-object"); normal.AddAttachment(0,"lookup",resolved);
        data.DefaultSkin=fallback; data.Skins.Add(fallback); data.Skins.Add(normal);
        var old = new ExposedList<Timeline>(); var attachment = new AttachmentTimeline(1){SlotIndex=0}; attachment.SetFrame(0,0,"lookup");old.Add(attachment);
        var tint = new TwoColorTimeline(1){SlotIndex=0}; tint.SetFrame(0,0,1,1,1,1,.9f,.8f,.7f);old.Add(tint);
        data.Animations.Add(new("source",old,1));
        var lines = new ExposedList<Timeline>(); var target = new AttachmentTimeline(1){SlotIndex=0};target.SetFrame(0,.5f,null!);lines.Add(target);
        data.Animations.Add(new("target",lines,1)); data.Animations.Add(new("blank",new(),0));
        var skeleton=new Skeleton(data);var playback=new ScPlayback(data);
        var basis=new ScAnimationSelection(new("source",false),default,default,null);
        playback.Apply(skeleton,basis,[new(basis with{First=new("target",false)},.1f)],.8f,false);
        Check(ReferenceEquals(skeleton.FindSlot("face").Attachment,resolved),"normal skin and attachment lookup aliases survive delayed transitions");
        playback.Apply(skeleton,basis with{First=new("blank",false)},[],0,false);
        Check(Math.Abs(skeleton.FindSlot("face").R2-.1f)<.0001f,"tint-black values return to setup on reverse seeks");
    }

    static void History()
    {
        foreach (var relay in new[]{false,true})
        {
            var data = new SkeletonData(); data.Bones.Add(new BoneData(0,"root",null));
            var source = new ExposedList<Timeline>(); var r = new RotateTimeline(1) { BoneIndex=0 }; r.SetFrame(0,0,0); source.Add(r);
            if (relay)
            {
                var cue=new EventTimeline(1); cue.SetFrame(0,new Event(0,new EventData("relay")){String="bridge"});source.Add(cue);
                data.Animations.Add(new("bridge",new(),1));
            }
            data.Animations.Add(new("A",source,10));
            var lines=new ExposedList<Timeline>();var moving=new RotateTimeline(2){BoneIndex=0};moving.SetFrame(0,0,relay?0:90);moving.SetFrame(1,4,80);lines.Add(moving);data.Animations.Add(new("B",lines,4));
            lines=new();r=new(1){BoneIndex=0};r.SetFrame(0,0,-50);lines.Add(r);data.Animations.Add(new("C",lines,4));
            var skeleton=new Skeleton(data);var playback=new ScPlayback(data);
            var a=new ScAnimationSelection(new("A",false),default,default,null);
            var b=a with{First=new("B",false)};var c=a with{First=new("C",false)};
            var age=relay?2f:.1f;
            playback.Apply(skeleton,a,[new(b,age)],3+age,false);var before=skeleton.Bones.Items[0].Rotation;
            playback.Apply(skeleton,a,[new(c,0),new(b,age)],3+age,false);var after=skeleton.Bones.Items[0].Rotation;
            Check(Math.Abs(after-before)<.001f,relay?"relay delay survives the next cut":"interrupted mix begins at the currently displayed pose");
            playback.Apply(skeleton,a,[new(c,.08f),new(b,age+.08f)],3+age+.08f,false);var sample=Pose(skeleton);
            playback.Apply(skeleton,a,[new(c,2),new(b,age+2)],5+age,false);
            playback.Apply(skeleton,a,[new(c,.08f),new(b,age+.08f)],3+age+.08f,false);
            Check(sample==Pose(skeleton),"mixed-chain snapshots survive reverse seeks");
            var stableStart = 1234/60f;
            for (int frame=0;frame<30;frame++)
            {
                var time=1600+frame/60f;
                playback.Apply(skeleton,a,[new(b,time-stableStart,stableStart)],time,false);
                if(frame==0) before=playback.PlanBuildCount;
            }
            Check(playback.PlanBuildCount==(int)before,"integer-frame command origins keep long-timeline plans cached");
        }
    }

    static void Rendering()
    {
        var paths=new[]{
            TestModels.Resolve("illuminationSTARS/HioriKazano/Spine/20180424_1/A/data.json"),
            TestModels.Resolve("Straylight/FuyukoMayuzumi/Spine/20190401/A/data.json"),
            TestModels.Resolve("noctchill/KoitoFukumaru/Spine/20200406/A/data.json")};
        foreach(var path in paths)
        {
            var data=Load(path);var skeleton=new Skeleton(data);var playback=new ScPlayback(data);
            var optimized=new SpineSoftRenderer();var baseline=new SCSpineLite.Baseline.SpineSoftRenderer();
            foreach(var time in new[]{.1f,.25f,.5f,3.5f})
            {
                playback.Apply(skeleton,new(new("smile1",true),default,default,null),[],time,false);
                var triangles=optimized.Build(skeleton,out _);var old=baseline.Build(skeleton,out _);
                var canvas=optimized.Measure(triangles,null,.3f);
                var oldCanvas=new SCSpineLite.Baseline.Canvas(canvas.Width,canvas.Height,canvas.MinX,canvas.MaxX,canvas.MinY,canvas.Scale,(int)canvas.Margin);
                var pixels=optimized.Rasterize(triangles,canvas,out _);
                Check(pixels.SequenceEqual(baseline.Rasterize(old,oldCanvas,out _)),"optimized rasterizer preserves exact baseline pixels");
            }
            skeleton.SetToSetupPose();skeleton.UpdateWorldTransform();
            var geometry=optimized.Build(skeleton,out _);
            var bounded=optimized.CreateStableCanvas(geometry,4,out var display);
            Check(bounded.Width<=2048 && bounded.Height<=2048 && display>=1,"large scale keeps bounded sampling with an independent display scale");
            foreach(var t in geometry)
            foreach(var p in new[]{(t.X0,t.Y0),(t.X1,t.Y1),(t.X2,t.Y2)})
            {
                var x=(p.Item1-bounded.MinX)*bounded.Scale+bounded.Margin;
                var y=(bounded.MinY-p.Item2)*bounded.Scale+bounded.Margin;
                Check(x>=0 && x<bounded.Width && y>=0 && y<bounded.Height,"large scale preserves model bounds",quiet:true);
            }
            optimized.Dispose();baseline.Dispose();
        }
    }

    static SkeletonData Load(string path)=>new SkeletonJson(new Atlas(Path.ChangeExtension(path,".atlas"),new Loader())).ReadSkeletonData(path);
    static string Pose(Skeleton skeleton)=>string.Join(";",skeleton.Bones.Select(b=>$"{b.X:R},{b.Y:R},{b.Rotation:R},{b.ScaleX:R},{b.ScaleY:R}"))
        +"|"+string.Join(";",skeleton.Slots.Select(s=>s.Attachment?.Name));
    static void Check(bool pass,string message,bool quiet=false)
    {
        if(!pass)throw new Exception(message);
        if(!quiet)Console.WriteLine("PASS "+message);
    }
}
