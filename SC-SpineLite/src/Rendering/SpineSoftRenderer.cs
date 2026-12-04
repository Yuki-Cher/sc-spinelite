using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spine;

namespace SCSpineLite;

internal sealed class RenderStats
{
    public int Triangles;
    public int MeshSlots;
    public int RegionSlots;
    public int ClippingSlots;
    public int OtherSlots;
    public bool Premultiplied;
}

internal readonly struct Canvas
{
    public readonly int Width;
    public readonly int Height;
    public readonly double MinX;
    public readonly double MaxX;
    public readonly double MinY;
    public readonly float Scale;
    public readonly float Margin;

    public Canvas(int width, int height, double minX, double maxX, double minY, float scale, float margin)
    {
        Width = width;
        Height = height;
        MinX = minX;
        MaxX = maxX;
        MinY = minY;
        Scale = scale;
        Margin = margin;
    }
}

internal sealed class SpineSoftRenderer
{
    internal sealed class Texture2D
    {
        public string Key = "";
        public byte[] Pixels = Array.Empty<byte>();
        public int Width;
        public int Height;
        public bool Premultiplied;
    }

    internal readonly struct Triangle
    {
        public readonly double X0, Y0, U0, V0;
        public readonly double X1, Y1, U1, V1;
        public readonly double X2, Y2, U2, V2;
        public readonly (int r, int g, int b, int a) Color;
        public readonly (int r, int g, int b) SecondColor;
        public readonly bool HasSecondColor;
        public readonly BlendMode Blend;
        public readonly Texture2D Texture;

        public string TextureKey => Texture.Key;
        public byte[] TexturePixels => Texture.Pixels;
        public int TextureWidth => Texture.Width;
        public int TextureHeight => Texture.Height;
        public bool Premultiplied => Texture.Premultiplied;

        public Triangle(
            double x0, double y0, double u0, double v0,
            double x1, double y1, double u1, double v1,
            double x2, double y2, double u2, double v2,
            (int r, int g, int b, int a) color, (int r, int g, int b) secondColor, bool hasSecondColor,
            BlendMode blend, Texture2D texture)
        {
            X0 = x0; Y0 = y0; U0 = u0; V0 = v0;
            X1 = x1; Y1 = y1; U1 = u1; V1 = v1;
            X2 = x2; Y2 = y2; U2 = u2; V2 = v2;
            Color = color;
            SecondColor = secondColor;
            HasSecondColor = hasSecondColor;
            Blend = blend;
            Texture = texture;
        }
    }

    readonly Dictionary<string, Texture2D> textures = new(StringComparer.OrdinalIgnoreCase);
    readonly SkeletonClipping clipper = new();
    readonly List<Triangle> frameTriangles = [];
    static readonly int[] QuadIndices = [0, 1, 2, 2, 3, 0];
    float[] vertexBuffer = new float[8];
    byte[] pixelBuffer = [];

    float[] Vertices(int count)
    {
        if (vertexBuffer.Length < count) vertexBuffer = new float[count];
        return vertexBuffer;
    }
    readonly bool? atlasPremultiplied;

    public SpineSoftRenderer(bool? atlasPremultiplied = null) => this.atlasPremultiplied = atlasPremultiplied;

    public void Dispose()
    {
        textures.Clear(); frameTriangles.Clear(); pixelBuffer = []; vertexBuffer = [];
    }

    Texture2D? GetTexture(AtlasRegion? region)
    {
        if (region is null) return null;
        var page = region.page;
        var path = page?.rendererObject as string;
        if (path is null) return null;
        if (textures.TryGetValue(path, out var cached)) return cached;

        var decoder = new PngBitmapDecoder(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var converted = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        var stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);

        var premultiplied = atlasPremultiplied ?? LooksPremultiplied(pixels);

        var texture = new Texture2D
        {
            Key = path,
            Pixels = pixels,
            Width = converted.PixelWidth,
            Height = converted.PixelHeight,
            Premultiplied = premultiplied,
        };
        textures[path] = texture;
        return texture;
    }

    internal List<Triangle> Build(Skeleton skeleton, out RenderStats stats)
    {
        stats = new RenderStats();
        var triangles = frameTriangles;
        triangles.Clear();

        // Clipping ends at a slot, even when that slot has no visible attachment
        // (for example an eyeball hidden by a blink). Never leak it to later slots.
        clipper.ClipEnd();
        foreach (var slot in skeleton.DrawOrder)
        {
            var attachment = slot.Attachment;
            if (attachment is null)
            {
                clipper.ClipEnd(slot);
                continue;
            }

            var sr = Clamp(slot.R);
            var sg = Clamp(slot.G);
            var sb = Clamp(slot.B);
            var sa = Clamp(slot.A);

            if (attachment is ClippingAttachment clip)
            {
                stats.ClippingSlots++;
                clipper.ClipStart(slot, clip);
                clipper.ClipEnd(slot);
                continue;
            }

            if (attachment is RegionAttachment region)
            {
                stats.RegionSlots++;
                AddRegion(slot, region, sr, sg, sb, sa, triangles);
            }
            else if (attachment is MeshAttachment mesh)
            {
                stats.MeshSlots++;
                AddMesh(slot, mesh, sr, sg, sb, sa, triangles);
            }
            else
            {
                stats.OtherSlots++;
            }

            clipper.ClipEnd(slot);
        }

        clipper.ClipEnd();

        stats.Triangles = triangles.Count;
        return triangles;
    }

    internal Canvas Measure(IReadOnlyList<Triangle> first, IReadOnlyList<Triangle>? second, float scale)
    {
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;

        Accumulate(first, ref minX, ref minY, ref maxX, ref maxY);
        if (second is not null) Accumulate(second, ref minX, ref minY, ref maxX, ref maxY);

        if (minX > maxX)
        {
            return new Canvas(1, 1, 0, 0, 0, scale, 8);
        }

        const int margin = 8;
        var width = (int)Math.Clamp(Math.Floor((maxX - minX) * scale) + margin * 2, 1, 1_000_000);
        var height = (int)Math.Clamp(Math.Floor((maxY - minY) * scale) + margin * 2, 1, 1_000_000);
        return new Canvas(width, height, minX, maxX, maxY, scale, margin);
    }

    // Keep the full world bounds. Resolution limits reduce sampling, never crop geometry.
    internal Canvas CreateStableCanvas(IReadOnlyList<Triangle> triangles, float requestedScale, out float displayScale)
    {
        var measured = Measure(triangles, null, requestedScale);
        // Preserve the existing logical padding and anchor at ordinary scales.
        // Only the offscreen sampling density changes when a texture would be too large.
        var logicalWidth = (int)(measured.Width*1.6f);
        var logicalHeight = (int)(measured.Height*1.6f);
        const int maxPixels = 2048;
        var factor = Math.Min(1f, Math.Min(maxPixels/(float)logicalWidth, maxPixels/(float)logicalHeight));
        displayScale = 1/factor;
        var addX = Math.Max(0, measured.Width-measured.Margin*2)/requestedScale*.3;
        var addY = Math.Max(0, measured.Height-measured.Margin*2)/requestedScale*.3;
        return new Canvas(Math.Min(maxPixels, (int)Math.Ceiling(logicalWidth*factor)),
            Math.Min(maxPixels, (int)Math.Ceiling(logicalHeight*factor)),
            measured.MinX-addX, measured.MaxX+addX, measured.MinY+addY,
            requestedScale*factor, measured.Margin*factor);
    }

    internal byte[] Rasterize(IReadOnlyList<Triangle> triangles, Canvas canvas, out bool premultiplied)
    {
        premultiplied = false;
        var length = checked(canvas.Width * canvas.Height * 4);
        if (pixelBuffer.Length != length) pixelBuffer = new byte[length];
        else Array.Clear(pixelBuffer);
        var buffer = pixelBuffer;
        if (triangles.Count == 0) return buffer;

        premultiplied = triangles[0].Texture.Premultiplied;

        foreach (var triangle in triangles)
        {
            if (triangle.Color.a > 0) Rasterize(buffer, canvas.Width, canvas.Height, triangle, canvas);
        }

        return buffer;
    }

    public static void Blend(byte[] target, byte[] overlay, float weight)
    {
        if (weight <= 0) return;
        if (weight >= 1)
        {
            Buffer.BlockCopy(overlay, 0, target, 0, Math.Min(overlay.Length, target.Length));
            return;
        }

        var length = Math.Min(overlay.Length, target.Length);
        for (var i = 0; i < length; i += 4)
        {
            var oa = overlay[i + 3] / 255f;
            var ta = target[i + 3] / 255f;
            var outA = oa * weight + ta * (1 - weight);
            if (outA <= 0)
            {
                target[i] = target[i + 1] = target[i + 2] = target[i + 3] = 0;
                continue;
            }

            target[i] = (byte)Math.Min(255, (overlay[i] * weight + target[i] * (1 - weight)));
            target[i + 1] = (byte)Math.Min(255, (overlay[i + 1] * weight + target[i + 1] * (1 - weight)));
            target[i + 2] = (byte)Math.Min(255, (overlay[i + 2] * weight + target[i + 2] * (1 - weight)));
            target[i + 3] = (byte)Math.Min(255, outA * 255f);
        }
    }

    static bool LooksPremultiplied(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            if (pixels[i] > a || pixels[i + 1] > a || pixels[i + 2] > a) return false;
        }

        return true;
    }
    void AddRegion(Slot slot, RegionAttachment region, float sr, float sg, float sb, float sa, List<Triangle> triangles)
    {
        var texture = GetTexture(region.RendererObject as AtlasRegion);
        if (texture is null) return;

        var vertices = Vertices(8);
        region.ComputeWorldVertices(slot.Bone, vertices, 0, 2);
        var uvs = region.UVs;
        var indices = QuadIndices;
        var indexCount = indices.Length;
        var color = Combine(sr * region.R, sg * region.G, sb * region.B, sa * region.A);
        var second = slot.HasSecondColor ? SecondColorOf(slot) : (0, 0, 0);
        var hasSecond = slot.HasSecondColor;

        if (clipper.IsClipping)
        {
            clipper.ClipTriangles(vertices, 8, indices, indices.Length, uvs);
            vertices = clipper.ClippedVertices.Items;
            uvs = clipper.ClippedUVs.Items;
            indices = clipper.ClippedTriangles.Items;
            indexCount = clipper.ClippedTriangles.Count;
        }

        if (indexCount == 0) return;
        for (var i = 0; i + 2 < indexCount; i += 3)
        {
            AddTriangle(triangles, vertices, uvs, indices[i], indices[i + 1], indices[i + 2], color, second, hasSecond, slot.Data.BlendMode, texture);
        }
    }

    void AddMesh(Slot slot, MeshAttachment mesh, float sr, float sg, float sb, float sa, List<Triangle> triangles)
    {
        var texture = GetTexture(mesh.RendererObject as AtlasRegion);
        if (texture is null) return;

        var vertices = Vertices(mesh.WorldVerticesLength);
        mesh.ComputeWorldVertices(slot, 0, mesh.WorldVerticesLength, vertices, 0, 2);
        var uvs = mesh.UVs;
        var indices = mesh.Triangles;
        var indexCount = indices.Length;
        var color = Combine(sr * mesh.R, sg * mesh.G, sb * mesh.B, sa * mesh.A);
        var second = slot.HasSecondColor ? SecondColorOf(slot) : (0, 0, 0);
        var hasSecond = slot.HasSecondColor;

        if (clipper.IsClipping)
        {
            clipper.ClipTriangles(vertices, mesh.WorldVerticesLength, indices, indices.Length, uvs);
            vertices = clipper.ClippedVertices.Items;
            uvs = clipper.ClippedUVs.Items;
            indices = clipper.ClippedTriangles.Items;
            indexCount = clipper.ClippedTriangles.Count;
        }

        if (indexCount == 0) return;
        for (var i = 0; i + 2 < indexCount; i += 3)
        {
            AddTriangle(triangles, vertices, uvs, indices[i], indices[i + 1], indices[i + 2], color, second, hasSecond, slot.Data.BlendMode, texture);
        }
    }

    static void AddTriangle(List<Triangle> triangles, float[] vertices, float[] uvs, int i0, int i1, int i2, (int r, int g, int b, int a) color, (int r, int g, int b) secondColor, bool hasSecondColor, BlendMode blend, Texture2D texture)
    {
        triangles.Add(new Triangle(
            vertices[i0 * 2], vertices[i0 * 2 + 1], uvs[i0 * 2], uvs[i0 * 2 + 1],
            vertices[i1 * 2], vertices[i1 * 2 + 1], uvs[i1 * 2], uvs[i1 * 2 + 1],
            vertices[i2 * 2], vertices[i2 * 2 + 1], uvs[i2 * 2], uvs[i2 * 2 + 1],
            color, secondColor, hasSecondColor, blend, texture));
    }

    static void Accumulate(IReadOnlyList<Triangle> triangles, ref double minX, ref double minY, ref double maxX, ref double maxY)
    {
        foreach (var t in triangles)
        {
            foreach (var (x, y) in new[] { (t.X0, t.Y0), (t.X1, t.Y1), (t.X2, t.Y2) })
            {
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }
    }

    static bool Covers(double w0, double w1, double w2,
        double x0, double y0, double x1, double y1, double x2, double y2, double area)
    {
        const double Eps = 1e-9;
        if (w0 < -Eps || w1 < -Eps || w2 < -Eps) return false;
        if (w0 > Eps && w1 > Eps && w2 > Eps) return true;

        var sign = area > 0 ? 1 : -1;
        if (w0 <= Eps && !TopLeft(x1, y1, x2, y2, sign)) return false;
        if (w1 <= Eps && !TopLeft(x2, y2, x0, y0, sign)) return false;
        if (w2 <= Eps && !TopLeft(x0, y0, x1, y1, sign)) return false;
        return true;
    }

    static bool TopLeft(double ax, double ay, double bx, double by, int sign)
    {
        var dx = (bx - ax) * sign;
        var dy = (by - ay) * sign;
        return (dy == 0 && dx > 0) || dy < 0;
    }

    static void Rasterize(byte[] dst, int w, int h, in Triangle t, Canvas canvas)
    {
        var x0 = (t.X0 - canvas.MinX) * canvas.Scale + canvas.Margin;
        var y0 = (canvas.MinY - t.Y0) * canvas.Scale + canvas.Margin;
        var x1 = (t.X1 - canvas.MinX) * canvas.Scale + canvas.Margin;
        var y1 = (canvas.MinY - t.Y1) * canvas.Scale + canvas.Margin;
        var x2 = (t.X2 - canvas.MinX) * canvas.Scale + canvas.Margin;
        var y2 = (canvas.MinY - t.Y2) * canvas.Scale + canvas.Margin;

        var area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
        if (Math.Abs(area) < 1e-9) return;

        var minXi = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
        var maxXi = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
        var minYi = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
        var maxYi = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));

        var tex = t.Texture;
        var color = t.Color;

        for (var y = minYi; y <= maxYi; y++)
        {
            var yc = y + 0.5;
            for (var x = minXi; x <= maxXi; x++)
            {
                var xc = x + 0.5;

                var w0 = ((x1 - xc) * (y2 - yc) - (x2 - xc) * (y1 - yc)) / area;
                var w1 = ((x2 - xc) * (y0 - yc) - (x0 - xc) * (y2 - yc)) / area;
                var w2 = 1.0 - w0 - w1;
                if (!Covers(w0, w1, w2, x0, y0, x1, y1, x2, y2, area)) continue;

                var u = w0 * t.U0 + w1 * t.U1 + w2 * t.U2;
                var v = w0 * t.V0 + w1 * t.V1 + w2 * t.V2;
                if (u < 0 || u > 1 || v < 0 || v > 1) continue;

                var fracX = u * tex.Width - 0.5f;
                var fracY = v * tex.Height - 0.5f;
                var cellX = (int)Math.Floor(fracX);
                var cellY = (int)Math.Floor(fracY);
                var blendX = fracX - cellX;
                var blendY = fracY - cellY;

                var cellX1 = Math.Clamp(cellX + 1, 0, tex.Width - 1);
                var cellY1 = Math.Clamp(cellY + 1, 0, tex.Height - 1);
                cellX = Math.Clamp(cellX, 0, tex.Width - 1);
                cellY = Math.Clamp(cellY, 0, tex.Height - 1);

                var i00 = (cellY * tex.Width + cellX) * 4;
                var i10 = (cellY * tex.Width + cellX1) * 4;
                var i01 = (cellY1 * tex.Width + cellX) * 4;
                var i11 = (cellY1 * tex.Width + cellX1) * 4;

                var w00 = (1 - blendX) * (1 - blendY);
                var w10 = blendX * (1 - blendY);
                var w01 = (1 - blendX) * blendY;
                var w11 = blendX * blendY;

                var tb = (int)(tex.Pixels[i00] * w00 + tex.Pixels[i10] * w10 + tex.Pixels[i01] * w01 + tex.Pixels[i11] * w11);
                var tg = (int)(tex.Pixels[i00 + 1] * w00 + tex.Pixels[i10 + 1] * w10 + tex.Pixels[i01 + 1] * w01 + tex.Pixels[i11 + 1] * w11);
                var tr = (int)(tex.Pixels[i00 + 2] * w00 + tex.Pixels[i10 + 2] * w10 + tex.Pixels[i01 + 2] * w01 + tex.Pixels[i11 + 2] * w11);
                var ta = (int)(tex.Pixels[i00 + 3] * w00 + tex.Pixels[i10 + 3] * w10 + tex.Pixels[i01 + 3] * w01 + tex.Pixels[i11 + 3] * w11);
                if (ta == 0) continue;

                var ca = color.a / 255.0;

                double tintR, tintG, tintB;
                if (t.HasSecondColor)
                {
                    var alpha01 = ta / 255.0;
                    var texR = tr / 255.0;
                    var texG = tg / 255.0;
                    var texB = tb / 255.0;
                    tintR = (int)((alpha01 - texR) * (t.SecondColor.r / 255.0) * 255.0 + texR * color.r);
                    tintG = (int)((alpha01 - texG) * (t.SecondColor.g / 255.0) * 255.0 + texG * color.g);
                    tintB = (int)((alpha01 - texB) * (t.SecondColor.b / 255.0) * 255.0 + texB * color.b);
                }
                else
                {
                    tintR = tr * color.r / 255.0;
                    tintG = tg * color.g / 255.0;
                    tintB = tb * color.b / 255.0;
                }

                int sr8, sg8, sb8, sa8;
                if (tex.Premultiplied)
                {
                    sr8 = (int)(tintR * ca);
                    sg8 = (int)(tintG * ca);
                    sb8 = (int)(tintB * ca);
                    sa8 = (int)(ta * ca);
                }
                else
                {
                    var alpha = (ta / 255.0) * ca;
                    sr8 = (int)(tintR * alpha);
                    sg8 = (int)(tintG * alpha);
                    sb8 = (int)(tintB * alpha);
                    sa8 = (int)(alpha * 255);
                }

                if (sa8 == 0) continue;

                var di = (y * w + x) * 4;
                var inv = 1.0 - sa8 / 255.0;
                dst[di] = Mix(t.Blend, sb8, dst[di], inv);
                dst[di + 1] = Mix(t.Blend, sg8, dst[di + 1], inv);
                dst[di + 2] = Mix(t.Blend, sr8, dst[di + 2], inv);
                dst[di + 3] = Mix(t.Blend, sa8, dst[di + 3], inv);
            }
        }
    }

    static float Clamp(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

    static byte Mix(BlendMode mode, int src, int dst, double inv)
    {
        var value = mode switch
        {
            BlendMode.Additive => src + dst,
            BlendMode.Multiply => dst * (src + inv * 255.0) / 255.0,
            BlendMode.Screen => src + dst - src * dst / 255.0,
            _ => src + dst * inv,
        };

        return (byte)Math.Clamp(value, 0.0, 255.0);
    }

    static (int r, int g, int b, int a) Combine(float r, float g, float b, float a)
    {
        static int ToByte(float v) => (int)Math.Round(Math.Clamp(v, 0f, 1f) * 255f);
        return (ToByte(r), ToByte(g), ToByte(b), ToByte(a));
    }


    static (int r, int g, int b) SecondColorOf(Slot slot)
    {
        static int ToByte(float v) => (int)Math.Round(Math.Clamp(v, 0f, 1f) * 255f);
        return (ToByte(slot.R2), ToByte(slot.G2), ToByte(slot.B2));
    }

    public static void SavePng(byte[] bgra, int w, int h, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(src));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}

