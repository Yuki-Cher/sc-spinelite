using Spine;

namespace SCSpineLite;

// Immutable, one-key native timelines capture the *mixed* entry pose. No model data is mutated.
internal static class ScPoseCapture
{
    internal static Timeline? Capture(Timeline template, Skeleton skeleton)
    {
        switch (template)
        {
            case RotateTimeline t:
                var bone = skeleton.Bones.Items[t.BoneIndex];
                var rotate = new RotateTimeline(1) { BoneIndex = t.BoneIndex };
                rotate.SetFrame(0, 0, bone.Rotation - bone.Data.Rotation); return rotate;
            case ScaleTimeline t:
                bone = skeleton.Bones.Items[t.BoneIndex];
                var scale = new ScaleTimeline(1) { BoneIndex = t.BoneIndex };
                scale.SetFrame(0, 0, bone.Data.ScaleX == 0 ? 1 : bone.ScaleX / bone.Data.ScaleX,
                    bone.Data.ScaleY == 0 ? 1 : bone.ScaleY / bone.Data.ScaleY); return scale;
            case ShearTimeline t:
                bone = skeleton.Bones.Items[t.BoneIndex];
                var shear = new ShearTimeline(1) { BoneIndex = t.BoneIndex };
                shear.SetFrame(0, 0, bone.ShearX - bone.Data.ShearX, bone.ShearY - bone.Data.ShearY); return shear;
            case TranslateTimeline t:
                bone = skeleton.Bones.Items[t.BoneIndex];
                var translate = new TranslateTimeline(1) { BoneIndex = t.BoneIndex };
                translate.SetFrame(0, 0, bone.X - bone.Data.X, bone.Y - bone.Data.Y); return translate;
            case AttachmentTimeline t:
                // Skin lookup keys need not equal attachment.Name. Preserve the actual resolved object.
                return new AttachmentPose(t.PropertyId, t.SlotIndex, skeleton.Slots.Items[t.SlotIndex].Attachment);
            case ColorTimeline t:
                var slot = skeleton.Slots.Items[t.SlotIndex];
                var color = new ColorTimeline(1) { SlotIndex = t.SlotIndex };
                color.SetFrame(0, 0, slot.R, slot.G, slot.B, slot.A); return color;
            case TwoColorTimeline t:
                slot = skeleton.Slots.Items[t.SlotIndex];
                var two = new TwoColorTimeline(1) { SlotIndex = t.SlotIndex };
                two.SetFrame(0, 0, slot.R, slot.G, slot.B, slot.A, slot.R2, slot.G2, slot.B2); return two;
            case DeformTimeline t:
                slot = skeleton.Slots.Items[t.SlotIndex];
                if (slot.Attachment is not VertexAttachment vertex || !vertex.ApplyDeform(t.Attachment)) return null;
                var deform = new DeformTimeline(1) { SlotIndex = t.SlotIndex, Attachment = t.Attachment };
                var values = slot.AttachmentVertices.Count > 0 ? slot.AttachmentVertices.ToArray()
                    : t.Attachment.Bones is null ? t.Attachment.Vertices.ToArray() : new float[t.Vertices[0].Length];
                deform.SetFrame(0, 0, values); return deform;
            case DrawOrderTimeline:
                var order = new DrawOrderTimeline(1);
                order.SetFrame(0, 0, skeleton.DrawOrder.Select(s => s.Data.Index).ToArray()); return order;
            case IkConstraintTimeline t:
                var ik = skeleton.IkConstraints.Items[t.IkConstraintIndex];
                var ikTimeline = new IkConstraintTimeline(1) { IkConstraintIndex = t.IkConstraintIndex };
                ikTimeline.SetFrame(0, 0, ik.Mix, ik.BendDirection); return ikTimeline;
            case TransformConstraintTimeline t:
                var transform = skeleton.TransformConstraints.Items[t.TransformConstraintIndex];
                var transformTimeline = new TransformConstraintTimeline(1) { TransformConstraintIndex = t.TransformConstraintIndex };
                transformTimeline.SetFrame(0, 0, transform.RotateMix, transform.TranslateMix, transform.ScaleMix, transform.ShearMix); return transformTimeline;
            case PathConstraintSpacingTimeline t:
                var spacing = new PathConstraintSpacingTimeline(1) { PathConstraintIndex = t.PathConstraintIndex };
                spacing.SetFrame(0, 0, skeleton.PathConstraints.Items[t.PathConstraintIndex].Spacing); return spacing;
            case PathConstraintPositionTimeline t:
                var position = new PathConstraintPositionTimeline(1) { PathConstraintIndex = t.PathConstraintIndex };
                position.SetFrame(0, 0, skeleton.PathConstraints.Items[t.PathConstraintIndex].Position); return position;
            case PathConstraintMixTimeline t:
                var path = skeleton.PathConstraints.Items[t.PathConstraintIndex];
                var mix = new PathConstraintMixTimeline(1) { PathConstraintIndex = t.PathConstraintIndex };
                mix.SetFrame(0, 0, path.RotateMix, path.TranslateMix); return mix;
            default: return null;
        }
    }

    sealed class AttachmentPose(int property, int slot, Attachment? attachment) : Timeline
    {
        public int PropertyId => property;
        public void Apply(Skeleton skeleton, float lastTime, float time, ExposedList<Event> events,
            float alpha, MixPose pose, MixDirection direction) => skeleton.Slots.Items[slot].Attachment = attachment!;
    }
}
