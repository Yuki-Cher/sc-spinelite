using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SCSpineLite;
using Spine;

static class KoitoTransitionRegression
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page,string path)=>page.rendererObject=path;
        public void Unload(object texture) { }
    }
    internal static void Run(string output)
    {
        var path=TestModels.Resolve("noctchill/KoitoFukumaru/Spine/20200406/A/data.json");
        var data=new SkeletonJson(new Atlas(Path.ChangeExtension(path,".atlas"),new Loader())).ReadSkeletonData(path);
        var skeleton=new Skeleton(data);var playback=new ScPlayback(data);var renderer=new SpineSoftRenderer();
        skeleton.UpdateWorldTransform();var canvas=renderer.Measure(renderer.Build(skeleton,out _),null,.35f);
        var visual=new DrawingVisual();int failures=0;
        var source=new ScAnimationSelection(new("shy2",true),default,default,null);
        var target=new ScAnimationSelection(new("surp2",true),default,default,null);
        using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.LightGray,null,new Rect(0,0,1600,400));
            var times=new[]{0f,.05f,.1f,.15f,.199f,.2f,.3f,.4f};
            for(int i=0;i<times.Length;i++)
            {
                var time=times[i];playback.Apply(skeleton,source,[new(target,time)],4+time,false);
                foreach(var side in new[]{"L","R"})
                {
                    if(time<.2f && skeleton.FindSlot("eyes_smile_"+side).Attachment is null)failures++;
                    if(time>=.2f && skeleton.FindSlot("eyes_smile_"+side).Attachment is not null)failures++;
                }
                var pixels=renderer.Rasterize(renderer.Build(skeleton,out _),canvas,out _);
                dc.DrawImage(BitmapSource.Create(canvas.Width,canvas.Height,96,96,PixelFormats.Pbgra32,null,pixels,canvas.Width*4),new Rect(i*200,0,200,370));
                dc.DrawText(new FormattedText($"shy2 > surp2 {time:F3}",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Arial"),13,Brushes.Black,1),new Point(i*200,375));
            }
        }
        var image=new RenderTargetBitmap(1600,400,96,96,PixelFormats.Pbgra32);image.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var stream=File.Create(output))encoder.Save(stream);
        Console.WriteLine($"Koito shy2 > surp2: {failures} missing/stale smile-eye attachments");
        if(failures>0)Environment.ExitCode=1;
    }
}
