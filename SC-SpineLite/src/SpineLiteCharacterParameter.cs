using System.ComponentModel.DataAnnotations;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Tachie;

namespace SCSpineLite;

public sealed class SpineLiteCharacterParameter : TachieCharacterParameterBase
{
    [Display(Name = "立绘模型", Description = "SC 立绘的 data.json 完整路径")]
    [TextEditor]
    public string? SkeletonPath
    {
        get => skeletonPath;
        set => Set(ref skeletonPath, value);
    }
    string? skeletonPath;

    [Display(Name = "纹理图集", Description = "留空时使用模型同目录下的同名 .atlas 文件")]
    [TextEditor]
    public string? AtlasPath
    {
        get => atlasPath;
        set => Set(ref atlasPath, value);
    }
    string? atlasPath;

    [Display(Name = "模型缩放", Description = "Spine 坐标转换为像素的倍率")]
    [TextBoxSlider("F2", "x", 0.1, 4.0)]
    public float Scale
    {
        get => scale;
        set => Set(ref scale, value);
    }
    float scale = 1f;
}
