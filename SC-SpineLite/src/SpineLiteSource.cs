using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Spine;
using Vortice.Direct2D1;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Tachie;

namespace SCSpineLite;

internal sealed class SpineLiteSource : ITachieSource2
{
    readonly IGraphicsDevicesAndContext devices;
    readonly ID2D1Bitmap empty;
    readonly Vortice.Direct2D1.Effects.AffineTransform2D transform;
    readonly ID2D1Image output;
    ID2D1CommandList? commandList;
    ID2D1Bitmap? bitmap;
    (int Width, int Height) bitmapSize;

    (string? Skeleton, string? Atlas) asset;
    Skeleton? skeleton;
    ScPlayback? playback;
    SpineSoftRenderer? renderer;
    Canvas canvas;
    float canvasScale;
    float canvasDisplayScale = 1;
    readonly SequentialFaceIndex faceIndex = new();
    string? lastError;

    public SpineLiteSource(IGraphicsDevicesAndContext devices)
    {
        this.devices = devices;
        var context = devices.DeviceContext;
        empty = context.CreateEmptyBitmap();
        transform = new Vortice.Direct2D1.Effects.AffineTransform2D(context);
        output = transform.Output;
        transform.SetInput(0, empty, true);
        transform.TransformMatrix = Matrix3x2.Identity;
    }

    public ID2D1Image Output => output;

    public void Update(TachieSourceDescription description)
    {
        var character = description.Tachie?.CharacterParameter as SpineLiteCharacterParameter;
        var requestedAsset = (character?.SkeletonPath?.Trim(), character?.AtlasPath?.Trim());
        try
        {
            if (requestedAsset != asset)
            {
                asset = requestedAsset;
                Load(requestedAsset.Item1, requestedAsset.Item2);
            }

            if (skeleton is null || playback is null || renderer is null)
            {
                ClearOutput();
                return;
            }

            var scale = character?.Scale ?? 1f;
            if (!float.IsFinite(scale) || scale <= 0) scale = 1f;
            EnsureCanvas(scale);

            var item = description.Tachie?.ItemParameter as SpineLiteItemParameter;
            var overlays = faceIndex.GetOverlays(description);
            playback.Apply(skeleton, item?.Selection ?? default, overlays,
                (float)description.ItemPosition.Time.TotalSeconds, description.VoiceVolume >= 0,
                lipSilent: !(description.VoiceVolume > 0.001));

            var triangles = renderer.Build(skeleton, out _);
            var pixels = renderer.Rasterize(triangles, canvas, out _);
            ShowFrame(pixels, canvas.Width, canvas.Height);
            lastError = null;
        }
        catch (Exception exception)
        {
            var error = $"{requestedAsset}: {exception.Message}";
            if (lastError != error)
            {
                Log.Error($"立绘加载或渲染失败 {requestedAsset}", exception);
                lastError = error;
            }
            ClearOutput();
        }
    }

    internal static ScOverlay[] GetOverlays(IEnumerable<TachieFaceDescription>? faces)
    {
        if (faces is null) return [];
        return faces.Where(face => face.FaceParameter is SpineLiteFaceParameter
                && face.ItemPosition.Frame >= 0 && face.ItemPosition.Frame < face.ItemDuration.Frame)
            .OrderByDescending(face => face.Layer)
            .Select(face => new ScOverlay(((SpineLiteFaceParameter)face.FaceParameter).Selection,
                (float)face.ItemPosition.Time.TotalSeconds))
            .ToArray();
    }

    internal static ScOverlay[] GetSequentialOverlays(TachieSourceDescription description)
    {
        using var index = new SequentialFaceIndex();
        return index.GetOverlays(description);
    }

    void Load(string? skeletonPath, string? atlasPath)
    {
        renderer?.Dispose();
        renderer = null;
        skeleton = null;
        playback = null;
        canvasScale = 0;
        lastError = null;
        if (string.IsNullOrWhiteSpace(skeletonPath)) return;

        var path = Path.GetFullPath(skeletonPath);
        var atlasFile = string.IsNullOrWhiteSpace(atlasPath) ? Path.ChangeExtension(path, ".atlas")
            : Path.GetFullPath(atlasPath);
        var atlas = new Atlas(atlasFile, new TexturePathLoader());
        var data = new SkeletonJson(atlas).ReadSkeletonData(path);
        var newPlayback = new ScPlayback(data);
        var newSkeleton = new Skeleton(data);
        ScPlayback.InitializeSkeleton(newSkeleton);
        bool? premultiplied = null;
        foreach (var line in File.ReadLines(atlasFile))
        {
            if (!line.TrimStart().StartsWith("pma:", StringComparison.OrdinalIgnoreCase)) continue;
            if (bool.TryParse(line[(line.IndexOf(':') + 1)..].Trim(), out var value))
                premultiplied = value;
            break;
        }

        renderer = new SpineSoftRenderer(premultiplied);
        skeleton = newSkeleton;
        playback = newPlayback;
    }

    void EnsureCanvas(float scale)
    {
        if (canvasScale == scale) return;
        skeleton!.SetToSetupPose();
        skeleton.UpdateWorldTransform();
        var triangles = renderer!.Build(skeleton, out _);
        canvas = renderer.CreateStableCanvas(triangles, scale, out canvasDisplayScale);
        canvasScale = scale;
    }

    void ShowFrame(byte[] pixels, int width, int height)
    {
        transform.TransformMatrix = Matrix3x2.CreateScale(canvasDisplayScale)
            * Matrix3x2.CreateTranslation(-width*canvasDisplayScale/2f, -height*canvasDisplayScale/2f);
        if (bitmap is not null && bitmapSize == (width, height))
        {
            Upload(bitmap, pixels, width);
            return;
        }

        var context = devices.DeviceContext;
        var properties = new BitmapProperties1(
            new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
            96f, 96f, BitmapOptions.None);
        var nextBitmap = context.CreateBitmap(new Vortice.Mathematics.SizeI(width, height), properties);
        ID2D1CommandList? nextList = null;
        try
        {
            Upload(nextBitmap, pixels, width);
            nextList = context.CreateCommandList();
            try
            {
                context.Target = nextList;
                context.Transform = Matrix3x2.Identity;
                context.BeginDraw();
                try
                {
                    context.Clear(null);
                    context.DrawImage(nextBitmap, compositeMode: CompositeMode.SourceOver);
                }
                finally
                {
                    context.EndDraw().CheckError();
                }
            }
            finally
            {
                context.Target = null;
            }

            nextList.Close().CheckError();
            transform.SetInput(0, nextList, true);
        }
        catch
        {
            nextList?.Dispose();
            nextBitmap.Dispose();
            throw;
        }

        commandList?.Dispose();
        bitmap?.Dispose();
        commandList = nextList;
        bitmap = nextBitmap;
        bitmapSize = (width, height);
    }

    static void Upload(ID2D1Bitmap target, byte[] pixels, int width)
    {
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            target.CopyFromMemory(handle.AddrOfPinnedObject(), width * 4).CheckError();
        }
        finally
        {
            handle.Free();
        }
    }

    void ClearOutput()
    {
        if (commandList is null) return;
        transform.SetInput(0, empty, true);
        transform.TransformMatrix = Matrix3x2.Identity;
        commandList.Dispose();
        commandList = null;
        bitmap?.Dispose();
        bitmap = null;
    }

    public void Dispose()
    {
        faceIndex.Dispose();
        renderer?.Dispose();
        transform.SetInput(0, null, true);
        output.Dispose();
        transform.Dispose();
        commandList?.Dispose();
        bitmap?.Dispose();
        empty.Dispose();
    }

    sealed class TexturePathLoader : TextureLoader
    {
        public void Load(AtlasPage page, string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("找不到图集纹理", path);
            page.rendererObject = path;
        }

        public void Unload(object texture)
        {
        }
    }
}
