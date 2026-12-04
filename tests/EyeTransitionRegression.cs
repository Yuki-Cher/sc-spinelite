using System.IO;
using SCSpineLite;
using Spine;

static class EyeTransitionRegression
{
    sealed class Loader : TextureLoader
    {
        public void Load(AtlasPage page,string path)=>page.rendererObject=path;
        public void Unload(object texture) { }
    }
    internal static void Run(string output)
    {
        int models=0,targets=0,checks=0,failures=0;
        var affected=new HashSet<string>();
        using var report=new StreamWriter(output);
        foreach(var path in TestModels.ReadList(allModels: true))
        {
            var data=new SkeletonJson(new Atlas(Path.ChangeExtension(path,".atlas"),new Loader())).ReadSkeletonData(path);
            var playback=new ScPlayback(data);var skeleton=new Skeleton(data);var expected=new Skeleton(data);
            var sources = new[]{"wait1", "wait", "shy2", "smile1"}.Select(data.FindAnimation)
                .Where(a => a is not null && !a.Timelines.OfType<EventTimeline>().SelectMany(t=>t.Events).Any(e=>e.Data.Name=="relay" && !string.IsNullOrEmpty(e.String))).Distinct().ToArray();
            foreach(var source in sources)
            {
            foreach(var target in data.Animations)
            {
                if (target == source) continue;
                var eyes=target.Timelines.OfType<AttachmentTimeline>().Where(t=>data.Slots.Items[t.SlotIndex].Name.StartsWith("eye",StringComparison.OrdinalIgnoreCase) && !data.Slots.Items[t.SlotIndex].Name.StartsWith("eyebrow",StringComparison.OrdinalIgnoreCase)).ToArray();
                if(eyes.Length==0)continue;
                var start=eyes.Max(t=>t.Frames[0]);
                if(start<=0)continue;
                var testedEyes=eyes.Concat(source!.Timelines.OfType<AttachmentTimeline>().Where(t=>data.Slots.Items[t.SlotIndex].Name.StartsWith("eye",StringComparison.OrdinalIgnoreCase) && !data.Slots.Items[t.SlotIndex].Name.StartsWith("eyebrow",StringComparison.OrdinalIgnoreCase))).DistinctBy(t=>t.SlotIndex).ToArray();
                targets++;
                foreach(var sourceTime in new[]{.115f,.145f,2.79f})
                {
                    playback.Apply(expected,new(new(source.Name,false),default,default,null),[],sourceTime,false);
                    foreach(var time in new[]{0f,Math.Min(.1f,start*.5f),start-.001f})
                    {
                        playback.Apply(skeleton,new(new(source.Name,false),default,default,null),
                            [new(new(new(target.Name,false),default,default,null),time)],sourceTime+time,false);
                        foreach(var eye in testedEyes)
                        {
                            var actual=skeleton.Slots.Items[eye.SlotIndex].Attachment?.Name;
                            var wanted=expected.Slots.Items[eye.SlotIndex].Attachment?.Name;
                            checks++;
                            if(actual!=wanted)
                            {
                                failures++;affected.Add(path);
                                if(failures<80)report.WriteLine($"MISMATCH {path} {target.Name} {sourceTime} + {time} {data.Slots.Items[eye.SlotIndex].Name}: {actual} != {wanted}");
                            }
                        }
                    }
                }
            }
            }
            models++;
        }
        var summary=$"TOTAL {models} models, {targets} source/target cases, {checks} attachment checks, {failures} mismatches, {affected.Count} affected models";
        foreach(var path in affected.Order()) report.WriteLine("AFFECTED " + path);
        report.WriteLine(summary);Console.WriteLine(summary);
        if(failures>0)Environment.ExitCode=1;
    }
}
