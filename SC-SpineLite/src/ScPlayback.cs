using Spine;
using Animation = Spine.Animation;

namespace SCSpineLite;

internal readonly record struct ScTrack(string? Name, bool Loop);
internal readonly record struct ScAnimationSelection(ScTrack First, ScTrack Second, ScTrack Third, string? Lip,
    ScTrack Fourth = default, bool RestartSame = false, bool SkipMainIntro = false)
{
    internal ScTrack GetTrack(int index) => index switch { 0 => First, 1 => Second, 2 => Third, _ => Fourth };
}
internal readonly record struct ScOverlay(ScAnimationSelection Selection, float Elapsed, float? StartTime = null);

internal sealed class ScPlayback
{
    const float MixDuration = 0.3f;
    internal const int LipTrack = 5; // Slot 4 is reserved for charAnim5, matching the reference player.
    internal const string LegacyIdle = "（待機）";
    readonly record struct Rules(float? LoopStart, Animation? Relay);
    readonly record struct Track(Animation Animation, bool Loop, float Elapsed);
    readonly record struct Command(int Index, Animation Animation, bool Loop, float Start, bool Restart,
        bool SkipIntro = false, bool Initial = false);
    sealed record EntrySpec(Animation Animation, bool Loop, float Start, Dictionary<int, TimelineSample> Previous,
        bool HoldMissing, bool SkipIntro = false, DrawOrderTimeline? RelayOrder = null)
    {
        internal readonly Dictionary<(int Phase, int OrderKey), Animation> Variants = [];
    }
    sealed record EntrySnapshot(EntrySpec Spec, Animation Prepared, float TrackTime, float MixTime, float MixDuration,
        float InterruptAlpha, float TotalAlpha, float[] Rotations, EntrySnapshot? From);
    sealed record Checkpoint(float Time, EntrySnapshot?[] Tracks);
    readonly record struct Pending(Command Command, int Generation, bool Target);
    readonly record struct TimelineSample(Timeline Timeline, float Time);

    readonly SkeletonData data;
    readonly Dictionary<string, Animation> animationsByName;
    readonly AnimationState state;
    readonly Skeleton scratch;
    readonly Animation? idle;
    readonly HashSet<int> eyeAttachmentProperties;
    readonly Dictionary<int, Timeline> templates;
    readonly Dictionary<string, Rules> rules = new(StringComparer.Ordinal);
    readonly Dictionary<string, float> eyeStarts = new(StringComparer.Ordinal);
    readonly Dictionary<string, float[]> preparationBoundaries = new(StringComparer.Ordinal);
    readonly Dictionary<TrackEntry, EntrySpec> specs = new();
    readonly List<Checkpoint> checkpoints = [];
    Command[] lastCommands = [];
    internal int PlanBuildCount { get; private set; }

    internal ScPlayback(SkeletonData data)
    {
        this.data = data;
        animationsByName = data.Animations.ToDictionary(a => a.Name, StringComparer.Ordinal);
        scratch = new Skeleton(data);
        InitializeSkeleton(scratch);
        state = new AnimationState(new AnimationStateData(data) { DefaultMix = MixDuration });
        idle = data.FindAnimation("wait1") ?? data.FindAnimation("wait")
            ?? data.Animations.FirstOrDefault(a => a.Name.StartsWith("wait", StringComparison.Ordinal));
        templates = data.Animations.SelectMany(a => a.Timelines).Where(t => t is not EventTimeline)
            .GroupBy(t => t.PropertyId).ToDictionary(g => g.Key, g => g.First());
        eyeAttachmentProperties = templates.Values.OfType<AttachmentTimeline>().Where(IsEyeAttachment)
            .Select(t => t.PropertyId).ToHashSet();
        foreach (var animation in data.Animations)
        {
            float? loopStart = null;
            Animation? relay = null;
            foreach (var cue in animation.Timelines.OfType<EventTimeline>().SelectMany(t => t.Events))
            {
                if (cue.Data.Name == "loop_start" && cue.Time >= 0 && cue.Time < animation.Duration) loopStart = cue.Time;
                if (cue.Data.Name == "relay" && !string.IsNullOrEmpty(cue.String)) relay = data.FindAnimation(cue.String);
            }
            rules.Add(animation.Name, new(loopStart, relay));
            eyeStarts.Add(animation.Name, animation.Timelines.OfType<AttachmentTimeline>().Where(IsEyeAttachment)
                .Select(FirstKey).DefaultIfEmpty(0).Max());
            preparationBoundaries.Add(animation.Name, animation.Timelines.Select(FirstKey).Append(eyeStarts[animation.Name])
                .Where(t => t > 0).Distinct().Order().ToArray());
        }
    }

    internal static bool IsLip(string name) => name.StartsWith("lip_", StringComparison.Ordinal);
    Animation? Find(string? name) => string.IsNullOrEmpty(name) || name == LegacyIdle ? null : animationsByName.GetValueOrDefault(name);

    // Every result is reconstructed from immutable command checkpoints, including reverse seeks.
    internal void Apply(Skeleton skeleton, ScAnimationSelection basis, IReadOnlyList<ScOverlay> overlays,
        float itemTime, bool voiceActive, bool lipSilent = false)
    {
        InitializeSkeleton(skeleton);
        itemTime = Math.Max(0, itemTime);
        var commands = new List<Command>();
        for (int index = 0; index < 4; index++)
        {
            var choice = basis.GetTrack(index);
            var animation = Find(choice.Name) ?? (index == 0 ? idle : null);
            if (animation is not null) commands.Add(new(index, animation,
                index == 0 && Find(choice.Name) is null || choice.Loop, 0, false,
                SkipIntro: index == 0 && animation.Name != "blank" && basis.SkipMainIntro, Initial: true));
            float? youngest = null;
            var starts = new HashSet<float>();
            foreach (var overlay in overlays)
            {
                var selected = overlay.Selection.GetTrack(index);
                if (Find(selected.Name) is not { } next) continue;
                youngest ??= overlay.Elapsed;
                if (overlay.Elapsed < youngest.Value) continue; // A newer lower layer cannot override the active higher layer.
                var start = Math.Max(0, overlay.StartTime ?? (float)Math.Round(itemTime - overlay.Elapsed, 4));
                if (starts.Add(start)) commands.Add(new(index, next, selected.Loop, start,
                    overlay.Selection.RestartSame || basis.RestartSame,
                    SkipIntro: index == 0 && next.Name != "blank" && overlay.Selection.SkipMainIntro));
            }
        }
        var plan = commands.OrderBy(c => c.Start).ThenByDescending(c => c.Initial).ThenBy(c => c.Index).ToArray();
        if (checkpoints.Count == 0 || !plan.SequenceEqual(lastCommands)) Compile(plan);
        var checkpointIndex = checkpoints.BinarySearch(new Checkpoint(itemTime, []), CheckpointTimeComparer.Instance);
        if (checkpointIndex < 0) checkpointIndex = ~checkpointIndex - 1;
        var checkpoint = checkpoints[Math.Max(0, checkpointIndex)];
        Restore(checkpoint);
        Advance(itemTime, checkpoint.Time, skeleton);

        var lip = basis.Lip;
        var elapsed = itemTime;
        foreach (var overlay in overlays)
        {
            if (Find(overlay.Selection.Lip) is null) continue;
            lip = overlay.Selection.Lip;
            elapsed = overlay.Elapsed;
            break;
        }
        if (Find(lip) is { } mouth)
        {
            var entry = state.SetAnimation(LipTrack, mouth, false);
            entry.TrackTime = SampleTime(new(mouth, true, !voiceActive || lipSilent ? 0 : elapsed));
        }
        ResetPose(skeleton);
        state.Apply(skeleton);
        skeleton.UpdateWorldTransform();
    }

    sealed class CheckpointTimeComparer : IComparer<Checkpoint>
    {
        internal static readonly CheckpointTimeComparer Instance = new();
        public int Compare(Checkpoint? x, Checkpoint? y) => x!.Time.CompareTo(y!.Time);
    }

    void Compile(Command[] commands)
    {
        PlanBuildCount++;
        lastCommands = commands;
        checkpoints.Clear();
        state.ClearTracks(); specs.Clear();
        var current = new Checkpoint(0, new EntrySnapshot?[4]);
        checkpoints.Add(current);
        var queue = new PriorityQueue<Pending, (float Time, int Order)>();
        int sequence = 0;
        var generations = new int[4];
        foreach (var command in commands) queue.Enqueue(new(command, 0, false), (command.Start, sequence++));
        while (queue.TryDequeue(out var pending, out _))
        {
            var command = pending.Command;
            if (pending.Target && pending.Generation != generations[command.Index]) continue;
            Restore(current);
            Advance(command.Start, current.Time, scratch);
            var outgoing = state.GetCurrent(command.Index);
            var previous = outgoing is null ? null : specs[outgoing];
            if (!pending.Target && !command.Initial)
            {
                generations[command.Index]++;
                if (previous is not null && previous.Animation == command.Animation && previous.Loop == command.Loop
                    && !command.Restart && (!command.SkipIntro || previous.SkipIntro))
                    continue;
            }
            var relay = previous is null ? null : rules[previous.Animation.Name].Relay;
            if (command.SkipIntro)
            {
                // A cut to a settled pose bypasses both the outgoing relay and the normal mix.
                for (var entry = outgoing; entry is not null; entry = entry.MixingFrom)
                    specs.Remove(entry);
                state.ClearTrack(command.Index);
                Start(command.Index, new(command.Animation, command.Loop, command.Start, [], false, SkipIntro: true));
            }
            else if (!pending.Target && !command.Initial && relay is not null && relay != command.Animation
                && relay != previous!.Animation && relay.Duration > 0)
            {
                Start(command.Index, new(relay, false, command.Start, CapturePose(command.Index, scratch), true));
                var target = command with { Start = command.Start + Math.Max(0, relay.Duration - MixDuration) };
                queue.Enqueue(new(target, generations[command.Index], true), (target.Start, sequence++));
            }
            else
                Start(command.Index, new(command.Animation, command.Loop, command.Start,
                    CapturePose(command.Index, scratch), false,
                    RelayOrder: previous is { HoldMissing: true }
                        ? HoldRelayDrawOrder(outgoing!, previous.Animation, command.Animation, scratch)
                        : null));
            Refresh(command.Start);
            ResetPose(scratch); state.Apply(scratch);
            state.Update(0); // Release entries whose last mix contribution was zero.
            current = Snapshot(command.Start);
            if (checkpoints[^1].Time == current.Time) checkpoints[^1] = current;
            else checkpoints.Add(current);
        }
    }

    DrawOrderTimeline? HoldRelayDrawOrder(TrackEntry outgoing, Animation relay, Animation target, Skeleton skeleton)
    {
        // Relays can still be drawing alternate limbs that the target returns to zero setup alpha.
        // Switching order before those layers fade out can bring an obscured limb in front of the body.
        var targetColorSlots = target.Timelines.Select(ColorSlot).Where(i => i >= 0).ToHashSet();
        bool hasFadingLayer = outgoing.Animation.Timelines.Any(t =>
        {
            if (!templates.TryGetValue(t.PropertyId, out var original)) return false;
            int index = ColorSlot(original);
            if (index < 0 || targetColorSlots.Contains(index)) return false;
            var slot = skeleton.Slots.Items[index];
            return slot.Data.A == 0 && slot.A > 0
                && slot.Attachment is RegionAttachment or MeshAttachment;
        });
        if (!hasFadingLayer) return null;

        var authored = relay.Timelines.OfType<DrawOrderTimeline>().FirstOrDefault();
        float relayTime = outgoing.AnimationTime;
        var remaining = new List<int>();
        if (authored is not null)
            for (int i = 0; i < authored.FrameCount; i++)
            {
                float offset = authored.Frames[i] - relayTime;
                if (offset > 0 && offset < MixDuration) remaining.Add(i);
            }
        var order = new DrawOrderTimeline(remaining.Count + 1);
        order.SetFrame(0, 0, skeleton.DrawOrder.Select(slot => slot.Data.Index).ToArray());
        for (int i = 0; i < remaining.Count; i++)
        {
            int key = remaining[i];
            order.SetFrame(i + 1, authored!.Frames[key] - relayTime, authored.DrawOrders[key]);
        }
        return order;
    }

    static int ColorSlot(Timeline timeline) => timeline switch
    {
        ColorTimeline color => color.SlotIndex,
        TwoColorTimeline color => color.SlotIndex,
        _ => -1,
    };

    void Start(int index, EntrySpec spec)
    {
        var animation = Prepared(spec, 0);
        var entry = state.SetAnimation(index, animation, false);
        specs[entry] = spec;
    }

    void Advance(float time, float from, Skeleton skeleton)
    {
        state.Update(Math.Max(0, time-from));
        Refresh(time);
        ResetPose(skeleton); state.Apply(skeleton);
        state.Update(0);
    }

    void Refresh(float time)
    {
        for (int index = 0; index < 4; index++)
            for (var entry = state.GetCurrent(index); entry is not null; entry = entry.MixingFrom)
            {
                var spec = specs[entry];
                var elapsed = Math.Max(0, time - spec.Start) + IntroOffset(spec);
                var prepared = Prepared(spec, elapsed);
                if (!ReferenceEquals(entry.Animation, prepared)) entry.timelinesRotation.Clear();
                entry.animation = prepared;
                var loop = spec.Loop && (!spec.SkipIntro || rules[spec.Animation.Name].LoopStart.HasValue);
                entry.TrackTime = SampleTime(new(spec.Animation, loop, elapsed));
                entry.AnimationEnd = spec.Animation.Duration;
            }
    }

    float IntroOffset(EntrySpec spec) => spec.SkipIntro
        ? rules[spec.Animation.Name].LoopStart ?? spec.Animation.Duration
        : 0;

    Checkpoint Snapshot(float time)
    {
        EntrySnapshot? Capture(TrackEntry? entry) => entry is null ? null : new(specs[entry], entry.Animation, entry.TrackTime,
            entry.MixTime, entry.MixDuration, entry.interruptAlpha, entry.totalAlpha,
            entry.timelinesRotation.ToArray(), Capture(entry.MixingFrom));
        return new(time, Enumerable.Range(0, 4).Select(i => Capture(state.GetCurrent(i))).ToArray());
    }

    void Restore(Checkpoint checkpoint)
    {
        state.ClearTracks(); specs.Clear();
        for (int index = 0; index < checkpoint.Tracks.Length; index++)
        {
            RestoreChain(index, checkpoint.Tracks[index]);
            var entry = state.GetCurrent(index);
            for (var snapshot = checkpoint.Tracks[index]; snapshot is not null; snapshot = snapshot.From)
            {
                entry!.timelinesRotation.Clear();
                entry.timelinesRotation.AddRange(snapshot.Rotations);
                entry = entry.MixingFrom;
            }
        }
    }

    void RestoreChain(int index, EntrySnapshot? snapshot)
    {
        if (snapshot is null) return;
        RestoreChain(index, snapshot.From);
        var spec = snapshot.Spec;
        var animation = snapshot.Prepared;
        var entry = state.SetAnimation(index, animation, false);
        specs[entry] = spec;
        entry.TrackTime = snapshot.TrackTime;
        entry.nextTrackLast = snapshot.TrackTime;
        entry.trackLast = snapshot.TrackTime;
        entry.MixTime = snapshot.MixTime;
        entry.MixDuration = snapshot.MixDuration;
        entry.interruptAlpha = snapshot.InterruptAlpha;
        entry.totalAlpha = snapshot.TotalAlpha;
    }

    internal static void InitializeSkeleton(Skeleton skeleton)
    {
        if (skeleton.Data.FindSkin("normal") is { } skin && !ReferenceEquals(skeleton.Skin, skin))
        {
            skeleton.SetSkin(skin);
            skeleton.SetSlotsToSetupPose();
        }
    }

    static void ResetPose(Skeleton skeleton)
    {
        skeleton.SetToSetupPose();
        // The vendored 3.6 setup reset omits tint-black values. Reset explicitly for seek determinism.
        foreach (var slot in skeleton.Slots)
        {
            slot.R2 = slot.Data.R2; slot.G2 = slot.Data.G2; slot.B2 = slot.Data.B2;
        }
    }

    Dictionary<int, TimelineSample> CapturePose(int index, Skeleton skeleton)
    {
        var properties = new HashSet<int>();
        for (var entry = state.GetCurrent(index); entry is not null; entry = entry.MixingFrom)
            foreach (var timeline in entry.Animation.Timelines)
                if (timeline is not EventTimeline) properties.Add(timeline.PropertyId);
        var result = new Dictionary<int, TimelineSample>();
        foreach (var property in properties)
            if (templates.TryGetValue(property, out var template) && ScPoseCapture.Capture(template, skeleton) is { } timeline)
                result[property] = new(timeline, 0);
        return result;
    }

    Animation Prepared(EntrySpec spec, float elapsed)
    {
        // An instant cut starts with the authored pose, with no previous attachments to hold.
        if (spec.SkipIntro) return spec.Animation;
        var boundaries = preparationBoundaries[spec.Animation.Name];
        var phase = Array.BinarySearch(boundaries, elapsed);
        phase = phase < 0 ? ~phase : phase+1;
        var order = elapsed < MixDuration ? spec.RelayOrder : null;
        int orderKey = -1;
        if (order is not null)
        {
            orderKey = Array.BinarySearch(order.Frames, elapsed);
            if (orderKey < 0) orderKey = ~orderKey - 1;
        }
        var variant = (phase, orderKey);
        if (!spec.Variants.TryGetValue(variant, out var prepared))
        {
            var held = order is null ? (TimelineSample?)null : new(order, order.Frames[orderKey]);
            prepared = Prepare(spec.Animation, spec.Previous, elapsed, spec.HoldMissing, held);
            spec.Variants.Add(variant, prepared);
        }
        return prepared;
    }

    // A bridge often animates only an arm. Unkeyed properties keep their entry values.
    // A target takes ownership of each property at its first authored key, on every track.
    Animation Prepare(Animation animation, Dictionary<int, TimelineSample> previous,
        float time, bool holdMissing, TimelineSample? relayOrder)
    {
        // Open, closed and smiling eyes occupy different slots. A new animation may
        // clear the old alternatives at zero but introduce its eyes at a later key.
        // Acquire these attachments together, otherwise a captured blink loses both.
        var eyeStart = eyeStarts[animation.Name];
        var timelines = new ExposedList<Timeline>();
        var properties = new HashSet<int>();
        var changed = false;
        foreach (var timeline in animation.Timelines)
        {
            properties.Add(timeline.PropertyId);
            if (timeline is DrawOrderTimeline && relayOrder is { } order)
            {
                timelines.Add(new HeldTimeline(timeline.PropertyId, order));
                changed = true;
            }
            else if (time < FirstKey(timeline) || timeline is AttachmentTimeline attachment
                && IsEyeAttachment(attachment) && time < eyeStart)
            {
                var held = previous.TryGetValue(timeline.PropertyId, out var sample) ? sample : (TimelineSample?)null;
                timelines.Add(new HeldTimeline(timeline.PropertyId, held));
                changed = true;
            }
            else timelines.Add(timeline);
        }

        if (relayOrder is { } heldOrder && properties.Add(heldOrder.Timeline.PropertyId))
        {
            timelines.Add(new HeldTimeline(heldOrder.Timeline.PropertyId, heldOrder));
            changed = true;
        }

        if (holdMissing || time < eyeStart)
        {
            foreach (var (property, sample) in previous)
            {
                // A closed/smiling-eye slot may be absent from the target animation.
                // Keep it until the target eye group takes ownership, then let setup
                // clear it. This also works when the entry pose came through a relay.
                if (!properties.Contains(property) && (holdMissing || eyeAttachmentProperties.Contains(property)))
                {
                    timelines.Add(new HeldTimeline(property, sample));
                    changed = true;
                }
            }
        }

        return changed ? new Animation(animation.Name, timelines, animation.Duration) : animation;
    }

    bool IsEyeAttachment(AttachmentTimeline timeline) =>
        data.Slots.Items[timeline.SlotIndex].Name.StartsWith("eye", StringComparison.OrdinalIgnoreCase)
        && !data.Slots.Items[timeline.SlotIndex].Name.StartsWith("eyebrow", StringComparison.OrdinalIgnoreCase);

    static float FirstKey(Timeline timeline) => timeline switch
    {
        RotateTimeline value => value.Frames[0],
        TranslateTimeline value => value.Frames[0],
        ColorTimeline value => value.Frames[0],
        TwoColorTimeline value => value.Frames[0],
        AttachmentTimeline value => value.Frames[0],
        DeformTimeline value => value.Frames[0],
        DrawOrderTimeline value => value.Frames[0],
        IkConstraintTimeline value => value.Frames[0],
        TransformConstraintTimeline value => value.Frames[0],
        PathConstraintPositionTimeline value => value.Frames[0],
        PathConstraintMixTimeline value => value.Frames[0],
        _ => 0,
    };

    sealed class HeldTimeline(int property, TimelineSample? sample) : Timeline
    {
        public int PropertyId => property;

        public void Apply(Skeleton skeleton, float lastTime, float time, ExposedList<Event> events,
            float alpha, MixPose pose, MixDirection direction)
        {
            if (sample is { } held)
                held.Timeline.Apply(skeleton, held.Time, held.Time, events, alpha, pose, MixDirection.In);
        }
    }

    float SampleTime(Track track)
    {
        var time = Math.Max(0, track.Elapsed);
        var start = rules[track.Animation.Name].LoopStart;
        if (!track.Loop) return Math.Min(time, track.Animation.Duration);
        var loopStart = start ?? 0;
        if (track.Animation.Duration <= loopStart) return 0;
        return time < track.Animation.Duration ? time
            : loopStart + (time - loopStart) % (track.Animation.Duration - loopStart);
    }

}
