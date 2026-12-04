# SC-SpineLite 1.0.0 中文版

用于 YMM4 的闪耀色彩 Spine 3.6.53 立绘插件。

## 安装与使用

从 GitHub Releases 下载 `SC-SpineLite-1.0.0.ymme`。关闭 YMM4，然后双击安装包，按安装器提示操作。启动 YMM4 后，在角色设置中选择 **SC-SpineLite 1.0.0（中文）**。如果双击没有启动安装器，可在 YMM4 的帮助菜单中注册文件扩展名关联。

插件和源码均不附带 Spine 模型、贴图或游戏剧情素材。请使用自己有权使用的模型，在角色设置中选择模型的 `data.json`。图集留空时使用同名 `.atlas`，贴图放在图集指定的位置。

## 官方轨道布局

| 控件 | 剧情字段 | 用途 |
|---|---|---|
| 主动作 | charAnim1 | 身体动作、待机 |
| 表情 | charAnim2 | face_* 表情 |
| 附加动作 | charAnim3 | yes、no、手臂等附加动作 |
| 视线 | charAnim4 | eye_*、face_left 等视线动作 |
| 口型 | charLipAnim | 独立的最高口型轨 |

内部普通轨为 0～3，预留轨 4，口型位于轨 5。charAnim5 未作为界面功能开放。动作名保持素材原名。常用列表按职责筛选；**右键动作框，勾选“显示全部动作（兼容）”**，可选择其他合法的非口型动画。已有特殊动作值会保留。

每条普通轨都有循环设置。新参数的主动作、表情、视线默认循环，附加动作默认不循环；有 `loop_start` 的动作循环时保留引入段并从指定点续播。

**重播同名动作**默认关闭：在相邻片段重复选择相同动作、循环设置也相同时，沿用播放进度。勾选后，此片段明确指定的同名普通动画会重新开始。留空的轨不受该开关影响。立绘物件开启此项时，会作为其覆盖片段的统一重播策略。

**跳过主动作开头**默认关闭。切换镜头或重新摆放立绘时，可在新立绘片段上打开该开关。主动作直接从模型标记的待机循环起点开始，并按该片段的循环设置播放。没有循环起点的主动作会保持末帧。表情及台词片段也可对自己指定的主动作使用此开关。

## 片段继承与口型

- 立绘主动作留空时播放待机；其余普通轨留空时不添加覆盖。
- 表情或台词片段的空轨继承下层。`blank` 是显式空动画，用于替换该轨的覆盖，不能等同于留空。
- 同角色、同层、首尾相接的表情片段自动衔接动作，无需把旧表情拉长叠层；空隙、隐藏片段或换层会中断追溯。不追溯已结束的语音片段。
- 指定口型后，有声时播放；语音内静音、接近静音或没有语音物件时保持所选口型第 0 帧。标准 SC 口型该帧为闭口。未指定口型时由其他动画轨控制嘴形。
- YMM4 按同角色最高层号的台词选择口型音源，普通音频物件不作为该接口的角色口型音源。拆分字幕时可使用文本物件，或把完整有声台词放到更高层号。

本版本不包含剧情 JSON 自动导入。

## 首个公开版本

本版修复了中间过渡动作仍在淡出旧部件时，下一动作的绘制顺序提前将它们画到身体前面的问题。此类过渡在淡出阶段继续使用中间动作的绘制顺序，淡出结束后由目标动作接管。

新增独立视线轨、分类选项和同名动作重播。播放核心使用每轨指令历史及不可变状态检查点，保存未完成的混合和 relay 延迟；支持正放、倒退、直接定位时重建同一姿势。保留眼部附件交接、裁剪终点隐藏和静音闭口修复，并优先选择素材的 normal 皮肤（不存在时使用默认皮肤）。

软件渲染器复用像素、顶点和三角形工作区；原有裁剪、变形、顶点颜色及像素边缘规则保留。高倍率模型缩放受内部采样分辨率上限约束时，会降低采样并按原比例显示，不再直接截断模型范围。极高倍率的清晰度仍受采样上限影响。

打开重要工程前请保存副本。

## 构建与验证

需要 Windows x64、.NET 10 SDK 和本地 YMM4。已使用 YMM4 4.56.1.0 的程序集构建。

从 [Spine Runtimes 的固定提交 `654c20e5b0e523040b6366bbd1042510d2645134`](https://github.com/EsotericSoftware/spine-runtimes/tree/654c20e5b0e523040b6366bbd1042510d2645134/spine-csharp/src) 取得 `spine-csharp/src/`，将其中的文件和子目录直接复制到 `SC-SpineLite/third_party/spine-csharp/`。例如，复制后的路径为 `SC-SpineLite/third_party/spine-csharp/Animation.cs`。这是本版本构建用的 3.6 分支提交，包含 Spine 3.6.53 标签之后的图集读取器更新。取得和使用运行时需遵循其许可证。

在仓库根目录运行以下命令，将示例路径替换为本机 YMM4 所在目录。

```powershell
dotnet build SC-SpineLite/SpineLite.csproj -c Release -p:YMM4Dir="C:\path\to\YMM4"
dotnet build tests/Tests.csproj -c Release -p:YMM4Dir="C:\path\to\YMM4"
```

插件程序集位于 `SC-SpineLite/bin/Release/SCSpineLite.dll`。构建不会自动安装。Release 构建不生成调试符号。

### 运行回归测试

测试使用自备模型。模型清单为 UTF-8 文本，每行一个 `data.json` 的绝对路径或相对于模型根目录的路径。默认回归还会查找几个固定的相对路径，见测试源码。

```powershell
$env:SC_SPINELITE_MODEL_ROOT = 'C:\path\to\idols'
$env:SC_SPINELITE_MODEL_LIST = 'C:\path\to\models.txt'
dotnet tests/bin/Release/ScSpineLite.Verification.dll
dotnet tests/bin/Release/ScSpineLite.Verification.dll --sweep
```

运行 `--eyes` 或 `--all-models` 时，将全量模型清单路径填入 `SC_SPINELITE_ALL_MODEL_LIST`。

## 许可证

本仓库的原创插件及测试代码采用 [MIT 许可证](LICENSE)。Spine Runtimes 源码需自行按其许可证取得，且不随本仓库分发。安装包内的插件 DLL 集成了运行时，随包附有其许可和版权文本。运行时的使用和分发适用 [Spine Runtimes License Agreement](https://esotericsoftware.com/spine-runtimes-license)。
