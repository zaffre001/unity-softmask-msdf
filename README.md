# Soft Mask and MSDF Text for Unity UI

Two small packages for Unity UI (uGUI). Use either one alone, or both together.

| Package | What it does |
|---|---|
| [`com.zaffre001.softmask`](Packages/com.zaffre001.softmask) | Cuts UI to rounded rectangles, ellipses, holes or pictures, with smooth or blurred edges. Also draws liquid glass panels |
| [`com.zaffre001.msdftext`](Packages/com.zaffre001.msdftext) | Draws text that stays sharp at any size, in Latin, Cyrillic, Greek, Arabic, Hebrew, Thai, Korean, Chinese and Japanese, with rich text, pictures, links, outlines, shadows and moving light effects |

- **Cleaner text rendering.** From 16 to 384 px, edges are about twice as close to the outline in the font file as with TextMeshPro at its default settings, and 2 to 10 times as close when the font is baked without compression, as titles should be. UI Text is even more exact at its own size, but blurs when it is scaled ([measurements](#compared-with-ui-text-and-textmeshpro)).
- **One material, whatever the effect.** Colors, outlines, shadows, glows and rich text are all in the vertices, so texts in one font draw in one call, whatever their style.
- **Smooth mask edges.** Unity's Mask leaves jagged edges, and RectMask2D cuts only to rectangles. A soft mask draws its shape from a formula, so its edge is one screen pixel wide at any scale or rotation, and moving the mask changes no material, so batches hold.
- **Soft mask integration.** Install both packages and the text is masked like everything else. There is nothing to set up.
- **Multilingual support.** The OpenType tables of the font are read as the text is laid out: Arabic letters join, marks sit where the font puts them, and right to left text mixes with left to right text and numbers by the Unicode Bidirectional Algorithm. Ten sample lines in Arabic, Thai, Latin and Cyrillic come out glyph for glyph, and within one font unit of where macOS CoreText puts them. TextMeshPro copies kerning, ligatures and marks into its font assets, but it does not join Arabic letters or put mixed directions in order ([more](#multilingual-support)).

TextMeshPro takes less GPU time. It has an input field, auto-sizing, ellipses and pages, and more tags, such as `<sup>`, `<mark>` and `<font>`. Choose it if you need those.

Neither package has been run on a phone yet. [Test environment](#test-environment) lists what has been tested and what has not.

[한국어](README.ko.md)

## Install

You need Unity 6 (6000.0 or newer). In the Package Manager, choose **Install package from git URL** and enter one or both:

```
https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.softmask
https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.msdftext
```

Install them as packages. If you copy the soft mask into `Assets` instead, the text does not find it and is not masked.

### Skill for AI coding agents

[`skills/unity-softmask-msdf`](skills/unity-softmask-msdf) is an Agent Skill that helps AI coding agents such as Claude Code use both packages correctly. It holds every property of the components with its default, font baking, the limit on outline widths, and a table for moving from TextMeshPro. Copy the folder into `.claude/skills/` in your project, and Claude Code reads it when it needs it. For other agents that read skills, copy it into their skills folder.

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

A liquid glass panel bends the picture behind it at its edges. It can also blur the picture and split its colors where it bends.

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

### Custom UI shaders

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
text.LineBreak = MsdfLineBreak.Character;              // also break between Korean characters
text.Direction = MsdfDirection.Auto;                   // right to left if the paragraph starts with Arabic or Hebrew
```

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
| `<sprite=coin>` `<sprite=3>` `<sprite name="coin" tint=1>` | A picture from the sprite sheet of the text |
| `<link=id>` | A part that can be clicked |
| `<style=Title>` | The tags of a style in the style sheet |

- Anything else in angle brackets is shown as it is. Set `RichText` to false for text that players type.
- Bold and italic are made from the one baked font: the letters grow or lean.
- Kerning comes from the font file: the GPOS table, read as the text is laid out, or the older kern table, read when you bake.

### Multilingual support

![Arabic with vowel marks, Arabic with numbers and brackets, a Hebrew word in an English line, Thai, Cyrillic and Greek, Japanese that wraps without putting a full stop at the start of a line, and Korean words that stay whole](docs/world.png)

- **Shaping.** The font asset keeps the GSUB, GPOS and GDEF tables of the font file, and the text reads them when it is laid out: the forms of Arabic letters (`isol` `fina` `medi` `init`), the ligatures a script needs (`rlig`, `rclt`, `ccmp`, `locl`, `calt`), the optional ones (`liga`, `clig`, off with `Ligatures`), kerning (`kern`, `dist`) and marks (`mark`, `mkmk`, `abvm`, `blwm`). The baker adds the glyphs that the font makes of the characters you chose: Noto Sans Arabic, baked with 263 characters, holds 186 more glyphs that the font makes of them.
- **Right to left.** Paragraphs that start with Arabic or Hebrew run from the right, or set `Direction`. Numbers, brackets, embeddings and isolates (U+202A to U+202E, U+2066 to U+2069) follow the Unicode Bidirectional Algorithm, and brackets are mirrored. Alignment stays on the screen: `MiddleLeft` is at the left in any direction.
- **Line breaks.** At spaces, between Chinese and Japanese characters, and at U+200B. Punctuation such as 。 and 」 never starts a line, and ( never ends one. Korean words stay whole, unless `LineBreak` is `Character`. Thai has no spaces between words and no dictionary here: put U+200B between them. A word longer than the line breaks between characters, never between a letter and its marks.
- **Character sets.** Latin, Cyrillic, Greek, Arabic, Hebrew, Thai, Kana, Punctuation, and the two Korean sets. Chinese characters are too many for one set: add the ones you use as more characters, or leave them to the fallback.
- **The fallback.** Characters from the fallback font or the fonts of the device are laid out without layout tables. So Arabic from there takes the presentation forms of the font: its letters join, but it has no other ligatures, and its marks are only centered on their letters. Right to left text is put in order all the same.

Font assets baked before 0.3 still draw text, but they do not shape it. Bake them again.

### Inline sprites, links and style sheets

![Coins, gems and hearts in a line of numbers, stars that take the color of the text, two links, damage numbers from a style sheet and a card that uses all of it](docs/inline.png)

```csharp
text.Sprites = sheet;                                   // an MSDF Sprite Sheet: sprites of one texture
text.StyleSheet = styles;                               // or MsdfStyleSheet.Default for every text
text.Text = "Deals <style=Damage>120</style> damage. Costs <sprite=coin> 400. See <link=burn>Burn</link>.";
text.gameObject.AddComponent<MsdfLinks>().Clicked.AddListener(id => Open(id));
```

- A sprite is as tall as the text and sits where capital letters do. **Scale** and **Middle** of the sheet move it. It keeps its colors, or takes the color of the text with `tint=1`.
- A text with a sheet draws with a copy of the material of its font that also reads the texture of the sheet, so the pictures go in the batch of the text. Each font and sheet make one such copy. Texts without a sheet keep the material of the font.
- Add **UI > Msdf Links** to a text that is a raycast target. It calls `Clicked` with the id of the link under a click. Clicks elsewhere go on to the parents, so a text in a button is still the button. `TryGetLink` finds the link under any point.
- A style is opening tags and closing tags. Left empty, the closing tags are those of the opening ones. Styles can use other styles. After you change `MsdfStyleSheet.Default` or a sheet while texts are shown, call `SetAllDirty` on them.

### Glow and fill effects

Aurora has green, blue and violet bands that drift slowly, with a glow of uneven height. Hologram looks like a projection, with scan lines, shifting colors, bright edges and a slight flicker.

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

### Bake settings

Choose with **Compress** in the inspector of the font asset, then press **Bake**:

| Compress | Holds | Use it for |
|---|---|---|
| On (default) | One distance, as BC4 on PC and ASTC 6x6 on phones | Body text. Edges get slightly uneven on very large text |
| Off | Multi-channel distances, not compressed, 9 times the memory of ASTC 6x6 | Titles above about 150 px. Bake only the characters you need |

The demo font with 2,445 characters, compressed, makes a 2816 x 2800 atlas. It bakes in about 5 seconds on an 18-core Mac.

Outlines, shadows and glows reach at most half of **Distance range**. The inspector shows the limit as a part of the font size.

To bake from the command line:

```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii
```

The other options are listed in [`MsdfFontBaker.cs`](Packages/com.zaffre001.msdftext/Editor/MsdfFontBaker.cs).

### Limits

- Scripts that reorder or split their letters, such as Devanagari, Bengali, Tamil, Khmer and Myanmar, are not shaped. Neither is cursive attachment, which Nastaliq Urdu needs.
- No vertical text and no color emoji. Thai and Lao do not break between words without U+200B.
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
| 12 characters | 6.6 | 10.5 | 7.5 |
| 102 Korean characters, wrapped | 33 | 87 | 45 |
| The same with an outline | 239 | 87 | 78 |

Fonts with layout features to apply take longer. The demo font above (LevelUp) has none.

| Wrapped text | MSDF Text |
|---|---|
| 102 characters of English, LevelUp (nothing to apply) | 47 |
| 102 characters of English, Inter (kerning and contextual forms) | 71 |
| 97 characters of Arabic, Noto Sans Arabic (joining, ligatures, right to left) | 98 |

TextMeshPro and UI Text were not measured with these fonts. Neither joins Arabic letters.

**Draw calls.** 40 labels in 10 outline styles: UI Text 1, TextMeshPro 10 (one material preset for each style), MSDF Text 1.

**GPU.** Microseconds to draw one 1920 x 1080 screen full of 28 px text:

| | Plain | Outline |
|---|---|---|
| UI Text | 12 | 83 |
| TextMeshPro, Mobile shader (default) | 11 | 14 |
| TextMeshPro, Distance Field shader | 22 | 23 |
| MSDF Text | 26 | 59 |

The outlines are not equally wide, so compare them only roughly.

Effects take longer on the same screen:

| Effect | Microseconds |
|---|---|
| MSDF Text, aurora fill | 44 |
| MSDF Text, hologram fill | 56 |
| MSDF Text, aurora 3 px glow | 128 |
| MSDF Text, hologram 3 px glow | 138 |
| TextMeshPro, glow of the Distance Field shader | 35 |
| Liquid glass panel filling the screen | 297 |

TextMeshPro's glow has one still color and is drawn together with the letters, so it also falls on the letter before. MSDF Text draws its glow as a layer of its own under the whole text. Texts without pictures are drawn by a shader variant that does not read them, so they do not pay for pictures.

The speeds are from a macOS player (Mono, release) on an M5 Max, each the median of six runs. Other programs were running at the same time. Phones have not been measured. TextMeshPro is the one in uGUI 2.0.0, with Unity 6000.2.10f1. [Development](#development) tells how to measure again.

## Test environment

- Unity 6000.2.10f1 on macOS with the Built-in pipeline, where a macOS player also builds and runs.
- Version 0.2 also passed its tests with URP 17.2.
- The shaders compile without warnings for Direct3D 11, Vulkan, OpenGL ES 3, OpenGL Core and Metal on iOS, but have not been run there.
- Kerning matches CoreText for every pair of ASCII characters in five fonts, one of which has only the older kern table.
- Shaping matches CoreText glyph for glyph in ten lines of Arabic, Thai, Latin and Cyrillic in Noto Sans Arabic, Noto Sans Thai and Inter.
- The bidirectional algorithm is checked with examples, not with the conformance tests of Unicode.
- Phones, HDRP and XR have not been tested.

## Development

This repository is a Unity project with both packages inside. Open it in Unity to work on them.

- Tests: **Window > General > Test Runner**, Edit Mode.
- Demo: the scenes in `Assets/Demo`. **Demo > Rebuild Scenes and Pictures** makes them, the pictures above and the social preview of the repository (`docs/social-preview.png`) again. The moving pictures come from the frames that `-effectFrames <folder>` writes on the command line.
- Benchmarks: first import the TMP Essential Resources (git ignores them). **Demo > Benchmark > Accuracy** measures the accuracy in the editor. **Demo > Benchmark > Build Speed Player** builds a macOS player in `Builds/Speed.app`: run it with `-out <file>`, and it writes the tables of speeds there and quits.

## License

[MIT](LICENSE).

- The distance field generator is a C# port of [msdfgen](https://github.com/chlumsky/msdfgen) by Viktor Chlumsky, also MIT ([notice](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)).
- Tables of the bidirectional algorithm and of Arabic letters come from the Unicode Character Database ([notice](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)).
- The demo fonts are under the SIL Open Font License and are not part of the packages: LevelUp by Hada Type Foundry ([license](Assets/Demo/Fonts/LevelUp-LICENSE.txt)), Inter by The Inter Project Authors ([license](Assets/Demo/Fonts/Inter-LICENSE.txt)), and Noto Sans Arabic and Noto Sans Thai by The Noto Project Authors ([Arabic](Assets/Demo/Fonts/NotoSansArabic-LICENSE.txt), [Thai](Assets/Demo/Fonts/NotoSansThai-LICENSE.txt)).
