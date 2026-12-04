using System.IO;
using System.Text.Json;
using SCSpineLite;
using Spine;

static class AllModelAudit
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page, string path) => page.rendererObject = path;
        public void Unload(object texture) { }
    }
    internal static void Run()
    {
        int models=0, animations=0, frames=0, bad=0;
        foreach(var path in TestModels.ReadList(allModels: true))
        {
            try
            {
                var data=new SkeletonJson(new Atlas(Path.ChangeExtension(path,".atlas"),new Loader())).ReadSkeletonData(path);
                var skeleton=new Skeleton(data);var playback=new ScPlayback(data);
                using var document=JsonDocument.Parse(File.ReadAllText(path));
                foreach(var animation in data.Animations)
                {
                    var times=new SortedSet<float>{0,animation.Duration};
                    Collect(document.RootElement.GetProperty("animations").GetProperty(animation.Name),times);
                    var samples=times.SelectMany(t=>new[]{Math.Max(0,t-.001f),t,t+.001f}).Distinct();
                    foreach(var time in samples)
                    {
                        playback.Apply(skeleton,new(new(animation.Name,false),default,default,null),[],time,false);
                        ClippingAttachment? clip=null;
                        foreach(var slot in skeleton.DrawOrder)
                        {
                            if(slot.Attachment is ClippingAttachment c && clip is null)clip=c;
                            if(clip?.EndSlot==slot.Data)clip=null;
                            if(slot.Attachment is VertexAttachment vertex)
                            {
                                var vertices=new float[vertex.WorldVerticesLength];
                                vertex.ComputeWorldVertices(slot,0,vertices.Length,vertices,0,2);
                                if(vertices.Any(v=>!float.IsFinite(v)))throw new Exception($"nonfinite vertices {animation.Name} {time} {slot.Data.Name}");
                            }
                        }
                        if(clip is not null)
                        {
                            bad++;if(bad<50)Console.WriteLine($"UNENDED CLIP {path} {animation.Name} {time} {clip.Name}");
                        }
                        frames++;
                    }
                    animations++;
                }
                models++;
                Console.WriteLine($"MODEL {models} {path}");
            }
            catch(Exception ex){bad++;Console.WriteLine($"ERROR {path}: {ex.Message}");}
        }
        Console.WriteLine($"TOTAL {models} models, {animations} animations, {frames} keyframe samples, {bad} issues");
    }
    static void Collect(JsonElement element,SortedSet<float> times)
    {
        if(element.ValueKind==JsonValueKind.Object)
        {
            if(element.TryGetProperty("time",out var time)&&time.TryGetSingle(out var value))times.Add(value);
            foreach(var property in element.EnumerateObject())Collect(property.Value,times);
        }
        else if(element.ValueKind==JsonValueKind.Array)foreach(var child in element.EnumerateArray())Collect(child,times);
    }
}
