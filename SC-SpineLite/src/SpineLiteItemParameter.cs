using System.ComponentModel.DataAnnotations;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Tachie;

namespace SCSpineLite;

public sealed class SpineLiteItemParameter : TachieItemParameterBase
{
    [Display(Name = "主动作", Description = "基础动作。留空时播放待机")]
    [SpineAnimationSelector(Idle = true, Role = SpineAnimationRole.Main)]
    public string? AnimationName
    {
        get => animationName;
        set => Set(ref animationName, value);
    }
    string? animationName;

    [Display(Name = "循环动画 1", Description = "勾选后重复播放动画 1")]
    [ToggleSlider]
    public bool Loop
    {
        get => loop;
        set => Set(ref loop, value);
    }
    bool loop = true;

    [Display(Name = "跳过主动作开头", Description = "直接从主动作的待机循环开始。若没有循环起点，则保持该动作的末帧")]
    [ToggleSlider]
    public bool SkipMainIntro
    {
        get => skipMainIntro;
        set => Set(ref skipMainIntro, value);
    }
    bool skipMainIntro;

    [Display(Name = "表情", Description = "对应 charAnim2 的表情轨")]
    [SpineAnimationSelector(Role = SpineAnimationRole.Expression)]
    public string? Animation2
    {
        get => animation2;
        set => Set(ref animation2, value);
    }
    string? animation2;

    [Display(Name = "循环动画 2", Description = "勾选后重复播放动画 2")]
    [ToggleSlider]
    public bool Loop2
    {
        get => loop2;
        set => Set(ref loop2, value);
    }
    bool loop2 = true;

    [Display(Name = "附加动作", Description = "对应 charAnim3 的附加动作，如 yes、no 或手臂动作")]
    [SpineAnimationSelector(Role = SpineAnimationRole.Additional)]
    public string? Animation3
    {
        get => animation3;
        set => Set(ref animation3, value);
    }
    string? animation3;

    [Display(Name = "循环动画 3", Description = "勾选后重复播放动画 3")]
    [ToggleSlider]
    public bool Loop3
    {
        get => loop3;
        set => Set(ref loop3, value);
    }
    bool loop3;

    [Display(Name = "视线", Description = "独立视线轨；不占用附加动作")]
    [SpineAnimationSelector(Role = SpineAnimationRole.Gaze)]
    public string? Animation4
    {
        get => animation4;
        set => Set(ref animation4, value);
    }
    string? animation4;

    [Display(Name = "循环视线", Description = "是否循环播放视线动画")]
    [ToggleSlider]
    public bool Loop4
    {
        get => loop4;
        set => Set(ref loop4, value);
    }
    bool loop4 = true;

    [Display(Name = "重播同名动作", Description = "此立绘上的覆盖片段重复指定同名动作时从头重播；默认关闭")]
    [ToggleSlider]
    public bool RestartSameAnimation
    {
        get => restartSameAnimation;
        set => Set(ref restartSameAnimation, value);
    }
    bool restartSameAnimation;

    [Display(Name = "口型", Description = "在语音期间叠加的 lip 动画")]
    [SpineAnimationSelector(Lip = true)]
    public string? MouthAnimation
    {
        get => mouthAnimation;
        set => Set(ref mouthAnimation, value);
    }
    string? mouthAnimation;

    internal ScAnimationSelection Selection => new(new(AnimationName, Loop),
        new(Animation2, Loop2), new(Animation3, Loop3), MouthAnimation, new(Animation4, Loop4), RestartSameAnimation,
        SkipMainIntro);

    protected override IEnumerable<IAnimatable> GetAnimatables() => [];
}
