using SCSpineLite;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Voice;
using System.Collections.Immutable;

static class SequentialRegression
{
    internal static void Run()
    {
        var timeline = new Timeline();
        var a = new TachieFaceItem { Frame = 0, Length = 60, Layer = 2, TachieFaceParameter = new SpineLiteFaceParameter { AnimationName = "shy1", MouthAnimation = "lip_sad" } };
        var b = new TachieFaceItem { Frame = 60, Length = 60, Layer = 2, TachieFaceParameter = new SpineLiteFaceParameter { AnimationName = "smile1" } };
        var c = new TachieFaceItem { Frame = 120, Length = 60, Layer = 2, TachieFaceParameter = new SpineLiteFaceParameter { AnimationName = "surp1" } };
        timeline.Items = ImmutableList.Create<IItem>(a,b,c);
        var scene = new Scene(timeline, null!, []);
        using var index = new SequentialFaceIndex();
        ScOverlay[] At(int frame, TachieFaceItem current)
        {
            var d = new TimelineSourceDescription(new(640,480), new(frame,30), new(300,30),30,TimelineSourceUsage.Exporting,scene.ID,[scene]);
            var clip = new TimelineItemSourceDescription(d,frame,300,0);
            var face = new TachieFaceDescription(new(frame-current.Frame,30),new(current.Length,30),current.Layer,current.TachieFaceParameter);
            return index.GetOverlays(new(clip,new(null!,new SpineLiteItemParameter(),[face]),-1,MouthShape.Silent));
        }
        void Check(bool ok) { if (!ok) throw new Exception("Sequential timeline regression failed"); }
        Check(At(121,c).Select(x=>x.Selection.First.Name).SequenceEqual(new[]{"surp1","smile1","shy1"}));
        Check(At(61,b).Length == 2);
        Check(At(61,b)[1].Selection.Lip is null);
        Check(At(121,c).Length == 3);
        b.Length = 59;
        Check(At(121,c).Length == 1);
        b.Length = 60; b.IsHidden = true;
        Check(At(121,c).Length == 1);
        b.IsHidden = false; b.Layer = 3;
        Check(At(121,c).Length == 1);
        Console.WriteLine("PASS sequential scene lookup, reverse seek, gaps, hidden clips and layers");
    }
}
