# Soft Mask and MSDF Text for Unity UI

Two small packages for Unity UI (uGUI). Use either one alone, or both together.

| Package | What it does |
|---|---|
| [`com.zaffre001.softmask`](Packages/com.zaffre001.softmask) | Cuts UI to rounded rectangles, ellipses, holes or pictures, with smooth or blurred edges |
| [`com.zaffre001.msdftext`](Packages/com.zaffre001.msdftext) | Draws text that stays sharp at any size, with outlines and shadows |

When both are installed, the text is masked too. There is nothing to set up.

[한국어](README.ko.md)

## Install

You need Unity 6 (6000.0 or newer). In the Package Manager, choose **Install package from git URL** and enter one or both:

```
https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.softmask
https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.msdftext
```

Install them as packages. If you copy the soft mask into `Assets` instead, the text does not find it and is not masked.

## Soft Mask

![Eight soft masks: a radius per corner, a blurred edge, an ellipse, a hole, a star texture, the same star blurred, two nested masks and a tilted mask](docs/softmask.png)

Add **UI > Effects > Soft Mask** to a panel. Everything under the panel is cut to its shape, including objects you add later.

```csharp
using Zaffre.UI;

var mask = panel.AddComponent<SoftMask>();
mask.Radius = 40f;                                     // SoftMask.Pill for a pill or a circle
mask.EdgeBlur = 24f;                                   // fades in from the border
mask.CornerRadii = new Vector4(40f, 40f, 0f, 0f);      // top left, top right, bottom right, bottom left
mask.Shape = SoftMask.MaskShape.Ellipse;
mask.Sprite = star;                                    // multiplies the shape by a picture, also from an atlas
mask.TextureBlur = 12f;
mask.Invert = true;                                    // keeps only what is outside
```

- The shape is a formula, so its edge is one screen pixel wide at any scale, rotation or tilt.
- Graphics under the same mask share one material, so they still batch. Moving a mask or changing its shape changes no material.
- A mask needs no render texture. Only a blurred picture gets a small one, baked once and again when the picture or its size changes.
- Clicks land only where something is left. Turn off **Raycast Filter** if you do not want that.
- `Mask`, `RectMask2D` and nested soft masks work together.

### Your own UI shaders

Graphics with the default UI material are masked by themselves. Any other shader needs a few lines, listed at the top of [`SoftMask.cginc`](Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc):

```hlsl
#include "Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc"
```

### Limits

- Masks nest two deep, and 63 can be on at once. Beyond that you get a warning in the console.
- TextMeshPro is not masked, because its shaders do not include `SoftMask.cginc`.
- Each graphic is cut on its own. Where an edge is half transparent, a graphic lets the one behind it show through.

## MSDF Text

![Large titles, small sizes, characters made at run time, a comparison with the legacy Text, outlines, shadows, tilted text and two kinds of line breaks](docs/msdf-text.png)

1. Right-click a font file (ttf or otf) in the Project window and choose **Create > MSDF Font**. The baker runs inside Unity and needs no other tool.
2. Add **UI > Msdf Text** to an object and assign the font asset.

```csharp
using Zaffre.UI;

text.Font = font;
text.Text = "Victory";
text.FontSize = 96f;
text.OutlineWidth = 6f;
text.OutlineColor = Color.black;
text.SetShadow(Color.red, new Vector2(0f, -8f), 4f);   // color, offset, blur
text.LineBreak = MsdfLineBreak.Character;              // also break between Korean, Chinese and Japanese characters
```

- Color, outline and shadow are in the vertices. Texts with the same font share one material, however they are styled.
- Characters you did not bake are made when they first appear, from the fallback font and then from the fonts of the device. They are drawn in the same batch.

### Body text or titles

Choose with **Compress** in the inspector of the font asset, then press **Bake**:

| Compress | Holds | Use it for |
|---|---|---|
| On (default) | One distance, as BC4 on PC and ASTC 6x6 on phones | Body text. Edges get slightly uneven on very large text |
| Off | Multi-channel distances, not compressed, 9 times the memory of ASTC 6x6 | Titles above about 150 px. Bake only the characters you need |

The demo font with 2,445 characters, compressed, is a 2816 x 2800 atlas of 3.8 MB. It bakes in about 5 seconds on an 18-core Mac.

Outlines and shadows reach at most half of **Distance range**. The inspector shows the limit as a part of the font size.

To bake from the command line:

```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii
```

The other options are listed in [`MsdfFontBaker.cs`](Packages/com.zaffre001.msdftext/Editor/MsdfFontBaker.cs).

### Limits

- No rich text, kerning, ligatures or right-to-left layout. Use TextMeshPro if you need them.
- No color emoji.
- Variable fonts are baked in their default shape. CFF2 and bitmap fonts cannot be baked.

## What has been tested

Unity 6000.2.10f1 on macOS, with the Built-in pipeline and with URP 17.2. A macOS player builds without errors. HDRP and XR have not been tested.

## Development

This repository is a Unity project with both packages inside. Open it in Unity to work on them.

- Tests: **Window > General > Test Runner**, Edit Mode.
- Demo: the two scenes in `Assets/Demo`. **Demo > Rebuild Scenes and Pictures** makes them and the pictures above again.

## License

[MIT](LICENSE). The distance field generator is a C# port of [msdfgen](https://github.com/chlumsky/msdfgen) by Viktor Chlumsky, also MIT ([notice](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)). The demo font, LevelUp by Hada Type Foundry, is under the [SIL Open Font License](Assets/Demo/Fonts/LevelUp-LICENSE.txt) and is not part of the packages.
