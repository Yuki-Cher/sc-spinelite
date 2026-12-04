using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SCSpineLite;
using Spine;

static class RenderAudit
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }
    internal static void Run(string path, string output)
    {
        var data = new SkeletonJson(new Atlas(Path.ChangeExtension(path,".atlas"),new Loader())).ReadSkeletonData(path);
        var skeleton = new Skeleton(data); var playback = new ScPlayback(data); var renderer = new SpineSoftRenderer();
        skeleton.UpdateWorldTransform();
        var canvas = renderer.Measure(renderer.Build(skeleton,out _),null,.22f);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.LightGray,null,new Rect(0,0,1600,1200));
            for(int row=0;row<4;row++) for(int col=0;col<8;col++)
            {
                var time = new[]{.05f,.1f,.2f,.25f,.35f,.4f,.4333f,.45f}[col];
                var selection = new ScAnimationSelection(new($"smile{row+1}",true),default,default,"lip_smile");
                if (output.Contains("transition")) playback.Apply(skeleton, default, [new(selection,time)], .1f+time, true);
                else playback.Apply(skeleton,selection,[],time,true);
                var pixels = renderer.Rasterize(renderer.Build(skeleton,out _),canvas,out _);
                var image=BitmapSource.Create(canvas.Width,canvas.Height,96,96,PixelFormats.Pbgra32,null,pixels,canvas.Width*4);
                dc.DrawImage(image,new Rect(col*200,row*300,200,280));
                dc.DrawText(new FormattedText($"smile{row+1} {time:F2}",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Arial"),14,Brushes.Black,1),new Point(col*200,row*300+282));
            }
        }
        var result=new RenderTargetBitmap(1600,1200,96,96,PixelFormats.Pbgra32);result.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(result));using var stream=File.Create(output);encoder.Save(stream);
    }
}
