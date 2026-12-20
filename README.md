# Soft Mask and MSDF Text for Unity UI

Two small packages for Unity UI (uGUI). Use either one alone, or both together.

| Package | What it does |
|---|---|
| [`com.zaffre001.softmask`](Packages/com.zaffre001.softmask) | Cuts UI to rounded rectangles, ellipses, holes or pictures, with smooth or blurred edges. Also draws liquid glass panels |
| [`com.zaffre001.msdftext`](Packages/com.zaffre001.msdftext) | Draws text that stays sharp at any size, with rich text, kerning, outlines, shadows and moving light effects |

- **Cleaner text.** From 16 to 384 px, edges are about twice as close to the outline in the font file as with TextMeshPro at its default settings, and 2 to 10 times as close when the font is baked without compression, as titles should be. UI Text is even more exact at its own size, but blurs when it is scaled ([measurements](#compared-with-ui-text-and-textmeshpro)).
- **One material, whatever the style.** Colors, outlines, shadows, glows and rich text are all in the vertices, so texts in different styles draw in one call.
- **Soft masks included.** Install both packages and the text is masked like everything else. There is nothing to set up.

TextMeshPro takes less GPU time, and it has sprites, links and style sheets. Choose it if you need those.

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

### Liquid glass

![A glass card, a lens, a frosted pill and round glass buttons that bend the picture behind them](docs/liquid-glass.png)

Add **UI > Effects > Liquid Glass** to an object and set **Background** to the RawImage behind it.

```csharp
glass.Background = rawImage;
glass.Radius = SoftMask.Pill;
glass.Bevel = 44f;                                     // width of the curved edge
glass.Refraction = 80f;                                // how far the picture is shifted at the border
glass.Blur = 4f;
glass.Dispersion = 0.4f;                               // how much the colors split in the bends
```

- It bends one picture and does not read the screen, so it needs no extra pass. For a background that moves, let a camera draw it into a render texture and show that in the RawImage, as the demo scene does. Other UI between the two does not show through the glass.
- Panels in front of the same background share one material.
- Above a blur of about 8, use a picture with mipmaps.
- To cut the content of a panel to its shape, add a Soft Mask with the same radius and turn off **Mask Self**.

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

- Color, outline, shadow, effect and rich text are in the vertices. Texts with the same font share one material, however they are styled.
- Characters you did not bake are made when they first appear, from the fallback font and then from the fonts of the device. They are drawn in the same batch.

### Rich text and kerning

![Bold, italic, underlined, struck, colored and resized text, and the same words with kerning off and on](docs/rich-text.png)

| Tag | Does |
|---|---|
| `<b>` `<i>` `<u>` `<s>` | Bold, italic, underline, strikethrough |
| `<color=#3ddbb4>` `<#3ddbb4>` `<color=red>` | Color of the face |
| `<alpha=#80>` | Opacity, until the next one or `</alpha>` |
| `<size=48>` `<size=+8>` `<size=150%>` | Font size in canvas pixels, a change, or a part of the size of the component |
| `<br>` | Line break |
| `<noparse>` | Shows tags as plain text |

- Anything else in angle brackets is shown as it is. Set `RichText` to false for text that players type.
- Bold and italic are made from the one baked font: the letters grow or lean.
- Kerning is read from the font file (GPOS or the older kern table) when you bake. Font assets baked with 0.1.0 have none until you bake them again.

### Glow and fill effects

[![The words aurora and hologram, glowing while their colors move](docs/glow.gif)](docs/glow.png)

```csharp
text.Effect = MsdfEffect.Aurora;                       // or MsdfEffect.Hologram
text.GlowWidth = 40f;                                  // 0 fills only the inside of the letters
text.GlowStrength = 0.8f;
```

With a glow width of 0 the light stays inside the letters. Outlines and shadows still work:

[![The same words filled with moving colors, without a glow](docs/fill.gif)](docs/fill.png)

- The effects tint the color of the text, so they show best on white text.
- A wide glow needs a wide **Distance range**. The font in the pictures is baked with 40 texels.
- The effects stop while `Time.timeScale` is 0. To keep them moving, set `MsdfText.EffectTime = Time.unscaledTime` every frame.

### Body text or titles

Choose with **Compress** in the inspector of the font asset, then press **Bake**:

| Compress | Holds | Use it for |
|---|---|---|
| On (default) | One distance, as BC4 on PC and ASTC 6x6 on phones | Body text. Edges get slightly uneven on very large text |
| Off | Multi-channel distances, not compressed, 9 times the memory of ASTC 6x6 | Titles above about 150 px. Bake only the characters you need |

The demo font with 2,445 characters, compressed, is a 2816 x 2800 atlas of 3.8 MB. It bakes in about 5 seconds on an 18-core Mac.

Outlines, shadows and glows reach at most half of **Distance range**. The inspector shows the limit as a part of the font size.

To bake from the command line:

```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii
```

The other options are listed in [`MsdfFontBaker.cs`](Packages/com.zaffre001.msdftext/Editor/MsdfFontBaker.cs).

### Limits

- No ligatures, contextual kerning or right-to-left layout. Rich text has no sprites or links.
- No color emoji.
- Variable fonts are baked in their default shape. CFF2 and bitmap fonts cannot be baked.

## Compared with UI Text and TextMeshPro

![The letters R and k at 340 px: blurred with UI Text at 4x scale, rounded corners with TextMeshPro, uneven edges with compressed MSDF Text, and clean with MSDF Text](docs/comparison.png)

**Accuracy.** Average distance between the drawn edge and the outline in the font file, in hundredths of a pixel (seven characters, white on black):

| Font size (px) | 16 | 24 | 48 | 96 | 192 | 384 |
|---|---|---|---|---|---|---|
| UI Text at its own size | 3.9 | 3.0 | 3.0 | 3.3 | 3.3 | 3.5 |
| UI Text at 4x scale | 74.9 | 98.8 | 116.9 | 125.2 | 129.7 | 131.0 |
| TextMeshPro, 90 px SDFAA (default) | 10.7 | 10.1 | 15.5 | 27.2 | 52.5 | 105.0 |
| TextMeshPro, 90 px SDF32 | 10.7 | 10.0 | 12.5 | 18.7 | 33.2 | 64.4 |
| MSDF Text, 52 px, compressed | 4.9 | 4.2 | 6.6 | 11.7 | 22.6 | 44.4 |
| MSDF Text, 52 px | 4.9 | 4.0 | 4.8 | 5.3 | 7.0 | 10.8 |

Above about 150 px the compressed atlas looks worse than TextMeshPro in spite of its smaller error, because its edges are uneven. Turn **Compress** off for titles.

**Atlas.** The 2,445 characters of the demo font take 3.8 MB in the compressed MSDF atlas (BC4). In TextMeshPro with default settings, the characters alone cover 21.8 MB (Alpha8).

**CPU.** Microseconds to set a new text and build its mesh:

| | UI Text | TextMeshPro | MSDF Text |
|---|---|---|---|
| 12 characters | 6.8 | 10.6 | 7.9 |
| 102 characters, wrapped | 34 | 88 | 45 |
| The same with an outline | 236 | 88 | 82 |

**Draw calls.** 40 labels in 10 outline styles: UI Text 1, TextMeshPro 10 (one material preset for each style), MSDF Text 1.

**GPU.** Microseconds to draw one 1920 x 1080 screen full of 28 px text:

| | Plain | Outline |
|---|---|---|
| UI Text | 12 | 83 |
| TextMeshPro, Mobile shader (default) | 10 | 14 |
| TextMeshPro, Distance Field shader | 22 | 22 |
| MSDF Text | 25 | 58 |

The outlines are not equally wide, so compare them only roughly. Effects cost more: a fill takes 44 (aurora) or 55 µs (hologram), a 3 px glow 126 or 137 µs. TextMeshPro's own glow takes 35 µs. It has one still color and is drawn together with the letters, so it also falls on the letter before. Here the glow is a layer of its own under the whole text. A liquid glass panel that fills the screen takes 298 µs.

The speeds are from a macOS player (Mono, release) on an M5 Max, each the median of six runs. Other programs were running at the same time. Phones have not been measured. To repeat this, import the TMP Essential Resources and use **Demo > Benchmark**.

## What has been tested

Unity 6000.2.10f1 on macOS, with the Built-in pipeline and with URP 17.2. A macOS player builds and runs. The shaders also compile for Direct3D 11, Vulkan, OpenGL ES 3 and Metal on iOS, but have not been run there. Kerning matches CoreText for every pair of ASCII characters in five fonts (contextual forms off). HDRP and XR have not been tested.

## Development

This repository is a Unity project with both packages inside. Open it in Unity to work on them.

- Tests: **Window > General > Test Runner**, Edit Mode.
- Demo: the scenes in `Assets/Demo`. **Demo > Rebuild Scenes and Pictures** makes them and the pictures above again. The moving pictures come from the frames that `-effectFrames <folder>` writes on the command line.
- Benchmark: **Demo > Benchmark**, after importing the TMP Essential Resources (git ignores them).

## License

[MIT](LICENSE). The distance field generator is a C# port of [msdfgen](https://github.com/chlumsky/msdfgen) by Viktor Chlumsky, also MIT ([notice](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)). The demo fonts are under the SIL Open Font License and are not part of the packages: LevelUp by Hada Type Foundry ([license](Assets/Demo/Fonts/LevelUp-LICENSE.txt)) and Inter by The Inter Project Authors ([license](Assets/Demo/Fonts/Inter-LICENSE.txt)).
