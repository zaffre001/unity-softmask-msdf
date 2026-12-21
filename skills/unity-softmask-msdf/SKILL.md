---
name: unity-softmask-msdf
description: Use the Unity UI (uGUI) packages com.zaffre001.softmask and com.zaffre001.msdftext (namespace Zaffre.UI). Soft masks cut UI to rounded rectangles, pills, circles, ellipses, holes or sprite shapes with smooth or blurred edges, and draw liquid glass panels. MSDF Text draws sharp text at any size, with outlines, shadows, animated glows, rich text, inline sprites, clickable links, style sheets, kerning, and Arabic, Hebrew, Thai, Korean, Japanese and Chinese text. Use this skill whenever a Unity project uses SoftMask, LiquidGlass, MsdfText, MsdfFont, MsdfFontBaker, or has com.zaffre001 in Packages/manifest.json. Also use it when the user wants these packages, or wants rounded or soft-edged UI masks, faded scroll edges, a spotlight cutout, frosted or liquid glass UI, crisp scalable UI text, or text that a soft mask can cut, even if they do not name the packages.
---

# Soft Mask and MSDF Text for Unity UI

Two packages for Unity UI (uGUI) on Unity 6 (6000.0 or newer). Both use the namespace `Zaffre.UI`. Their assemblies are referenced automatically, so code in `Assembly-CSharp` sees them. An assembly definition of the user's own must list them in `references`:
- `Zaffre.SoftMask` (soft masks and liquid glass)
- `Zaffre.MsdfText` (text)
- `Zaffre.MsdfText.Editor` (font baker, editor only)

| Package | Components and assets |
|---|---|
| `com.zaffre001.softmask` | `SoftMask` (UI > Effects > Soft Mask), `LiquidGlass` (UI > Effects > Liquid Glass) |
| `com.zaffre001.msdftext` | `MsdfText` (UI > Msdf Text), `MsdfLinks` (UI > Msdf Links), the assets `MsdfFont`, `MsdfSpriteSheet` and `MsdfStyleSheet` |

Read the reference that fits the task before writing code:
- [references/soft-mask.md](references/soft-mask.md) covers every SoftMask and LiquidGlass property with its default, the recipes, and how to add soft masks to a custom UI shader.
- [references/msdf-text.md](references/msdf-text.md) covers every MsdfText property, baking fonts (inspector, editor code, command line), the outline width limit, rich text tags, sprites, links, style sheets, effects, other scripts, and a table for moving from TextMeshPro.

## First, look at the project

1. Read `Packages/manifest.json`. If a package is missing and the user wants it, add it there (below). Do not copy package code into `Assets`: MSDF Text's shader turns on soft masks only when `com.zaffre001.softmask` is installed as a package, and it includes `Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc` by that path. A copy in `Assets` leaves text unmasked.
2. Look for existing `MsdfFont` assets (`*MSDF.asset`) before baking a new one. The baker writes `<font name> MSDF.asset` beside the font file.
3. Check what the UI already uses (`Mask`, `RectMask2D`, `TextMeshProUGUI`, `Text`) before swapping anything.

```json
"dependencies": {
  "com.zaffre001.softmask": "https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.softmask",
  "com.zaffre001.msdftext": "https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.msdftext"
}
```

There are no release tags yet. To pin a version, append `#<commit hash>` to a URL. Each package works alone. Text is cut by soft masks only when both are installed.

## Choosing

**SoftMask instead of Mask or RectMask2D** when the edge must be smooth, rounded, elliptical, blurred, inverted (a hole) or shaped by a sprite. Unity's `Mask` uses the stencil, so its edges are jagged. `RectMask2D` cuts only to an upright rectangle. They can be used together: soft masks also work inside or around `Mask` and `RectMask2D`.

**MsdfText instead of TextMeshProUGUI or Text** when text is scaled up or animated in size, when many styles (outlines, shadows, glows) should share one material and one draw call, when text must be cut by a soft mask, or when Arabic letters must join and mixed right to left text must be ordered.

**Keep TextMeshPro** where the task needs what MsdfText lacks:
- `TMP_InputField`
- auto sizing
- ellipsis and page overflow
- the tags `<sup>`, `<sub>`, `<mark>` and `<font>`
- vertical text, color emoji
- shaping of Devanagari, Bengali, Tamil, Khmer or Myanmar

Also keep TextMeshPro where the most GPU time per pixel matters more than sharpness: plain TMP text is about twice as cheap to draw. Soft masks do not cut TextMeshPro. Its shaders lack `SoftMask.cginc`.

## Soft mask in one minute

```csharp
using Zaffre.UI;

var mask = panel.AddComponent<SoftMask>();   // everything under panel is cut, including children added later
mask.Radius = 24f;                           // canvas pixels; SoftMask.Pill for a pill or a circle
mask.EdgeBlur = 0f;                          // > 0 fades in from the border, on every side
mask.Shape = SoftMask.MaskShape.Ellipse;     // Rectangle (default), Ellipse, or None (only the texture cuts)
mask.Invert = true;                          // keep only what is outside: a hole
```

- **The shape comes from the RectTransform of the mask.** Resize or move that object to change it. Children may extend past it.
- **MaskSelf (on by default)** also cuts the graphic on the mask's own object, such as the panel background.
- **RaycastFilter (on by default)** means cut parts take no clicks. That is what lets clicks pass through a hole.
- **Never add `SoftMaskable` by hand.** Every object under a mask gets one by itself, hidden and not saved.

## MSDF Text in one minute

A font must be baked into an `MsdfFont` asset first. That happens in the editor only. In the Project window, right-click a ttf or otf and choose **Create > MSDF Font**. From editor code:

```csharp
using Zaffre.UI;
using Zaffre.UI.EditorTools;   // editor assembly only

MsdfFont font = MsdfFontBaker.CreateAndBake("Assets/Fonts/Title.ttf", (asset, s) =>
{
    s.charset = MsdfCharset.Ascii | MsdfCharset.Hangul2350;   // flags; see references/msdf-text.md
    s.range = 10;                                             // distance range in texels: limits outline, shadow blur and glow
});
```

```csharp
var text = go.AddComponent<MsdfText>();   // go needs a RectTransform under a Canvas
text.Font = font;
text.Text = "<b>Victory</b>";
text.FontSize = 64f;                      // canvas pixels
text.Alignment = TextAnchor.MiddleCenter;
text.OutlineWidth = 3f;                   // canvas pixels
text.OutlineColor = Color.black;
text.SetShadow(new Color(0, 0, 0, 0.5f), new Vector2(0f, -4f), 2f);   // color, offset, blur
```

**The width limit.** Outline, shadow blur and glow reach at most `FontSize × range / 2 / emSize` canvas pixels. `text.MaxOutline` returns this value. The defaults are range 10 and emSize 52, so a 40 px text gets only about 3.8 px. Wider settings are cut off silently: the outline looks clipped or square.

To fix it, set the font's `Bake.range` (2 to 48) to at least `ceil(width × 2 × emSize / FontSize)` and bake again. If that is over 48, use a larger font size or a narrower effect.

## Things that commonly go wrong

- **Text not cut by a soft mask.** It is TextMeshPro, or the soft mask package was copied into `Assets` instead of installed, or a custom shader lacks the `SoftMask.cginc` lines.
- **A mask does nothing.** Masks nest two deep, and 63 can be on at once. Beyond that, `IsMasking` is false and the console warns.
- **A half transparent edge shows the graphic behind it.** Each graphic is cut separately, so overlapping graphics under a blurred edge show through each other.
- **Missing characters show as □.** Characters not baked come from the font asset's `Fallback` font, then from fonts on the device. A □ means none of those has the character. Bake it with `Bake.extra` or a charset.
- **Arabic letters do not join, or ligatures are missing.** The asset was baked before 0.3 (`font.CanShape` is false): bake it again. Characters that come from the fallback only join through presentation forms, without other ligatures.
- **Thai does not wrap between words.** There is no Thai dictionary. Insert U+200B between words.
- **Tags appear in player-typed text.** Set `RichText = false` for text that players type.
- **Effects freeze during pause.** Effects follow `Time.time`. Set `MsdfText.EffectTime = Time.unscaledTime` every frame to keep them moving.
- **A style sheet edit does not show.** After changing `MsdfStyleSheet.Default` or a sheet while texts are shown, call `SetAllDirty()` on those texts.
- **Liquid glass shows the wrong thing.** It bends only its `Background` RawImage, not the screen. UI between the glass and that RawImage does not show through.

## Working style

- Prefer setting properties in code or in prefabs over reaching into materials. Everything a text or mask needs lives on the component and in the vertices. Never assign a material to MsdfText to style it.
- When replacing TextMeshPro, keep the text content and layout, map the properties with the table in references/msdf-text.md, and bake an `MsdfFont` from the same font file the TMP font asset came from.
- Say which font asset and charset you baked, and the distance range you chose, so the user can bake again later.
