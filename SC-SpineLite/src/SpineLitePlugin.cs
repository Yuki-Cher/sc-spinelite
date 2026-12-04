using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Plugin.Tachie;

namespace SCSpineLite;

public sealed class SpineLitePlugin : ITachiePlugin
{
    public string Name => $"SC-SpineLite {typeof(SpineLitePlugin).Assembly.GetName().Version?.ToString(3)}（中文）";

    public ITachieCharacterParameter CreateCharacterParameter() => new SpineLiteCharacterParameter();

    public ITachieItemParameter CreateItemParameter() => new SpineLiteItemParameter();

    public ITachieFaceParameter CreateFaceParameter() => new SpineLiteFaceParameter();

    public IEnumerable<ExoItem> CreateExoItems(
        int FPS,
        IEnumerable<TachieItemExoDescription> tachieItemDescriptions,
        IEnumerable<TachieFaceItemExoDescription> faceItemDescriptions,
        IEnumerable<TachieVoiceItemExoDescription> voiceDescriptions)
        => [];

    public bool HasScriptFile => false;

    public void CreateScriptFile(string scriptDirectoryPath)
    {
    }

    public ITachieSource CreateTachieSource(IGraphicsDevicesAndContext devices)
        => new SpineLiteSource(devices);
}
