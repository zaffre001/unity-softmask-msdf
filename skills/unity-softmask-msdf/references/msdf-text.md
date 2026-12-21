# MSDF Text

Package `com.zaffre001.msdftext`. Runtime assembly `Zaffre.MsdfText`, editor assembly `Zaffre.MsdfText.Editor`. Namespaces `Zaffre.UI` and, for the baker, `Zaffre.UI.EditorTools`.

## Contents
- MsdfText properties and methods
- Fonts: baking, settings, charsets, the width limit, body text and titles
- Rich text tags
- Inline sprites, links, style sheets
- Glow and fill effects
- Other scripts: shaping, right to left, line breaks, fallback
- Moving from TextMeshPro
- Cost

## MsdfText

`MsdfText : MaskableGraphic, ILayoutElement`. Menu: **UI > Msdf Text**. Lengths are in canvas pixels. Use `color` (from `Graphic`) for the face color.

| Property | Default | Meaning |
|---|---|---|
| `Font` | null | An `MsdfFont` asset |
| `Text` | "" | The text |
| `RichText` | true | Read tags. Set false for text that players type |
| `FontSize` | 40 | Canvas pixels (at least 1) |
| `Alignment` | `TextAnchor.UpperLeft` | Always on screen: `MiddleLeft` is at the left, also for right to left text |
| `Wrap` | true | Break lines that are wider than the rectangle |
| `LineBreak` | `MsdfLineBreak.Word` | `Word`: at spaces, U+200B, and between Chinese and Japanese characters (Korean words stay whole). `Character`: also between Korean characters |
| `LineSpacing` | 1 | Multiplier for the line height |
| `LetterSpacing` | 0 | Extra space between characters, as a multiple of the font size |
| `Kerning` | true | Pair kerning from the font |
| `Ligatures` | true | Optional ligatures (`liga`, `clig`). Ligatures a script needs are always made |
| `Direction` | `MsdfDirection.Auto` | Auto: each paragraph by its first strong letter (Arabic and Hebrew run right to left). Also `LeftToRight`, `RightToLeft` |
| `Sprites` | null | An `MsdfSpriteSheet` for `<sprite>` |
| `StyleSheet` | null | An `MsdfStyleSheet` for `<style>`. Null uses `MsdfStyleSheet.Default` |
| `OutlineWidth` | 0 | Outline width. See the width limit below |
| `OutlineColor` | black | |
| `Shadow` | false | Shadow on or off |
| `ShadowColor` | (0, 0, 0, 0.5) | |
| `ShadowOffset` | (0, -4) | y up |
| `ShadowBlur` | 0 | Outline and shadow blur together stay within the width limit |
| `Effect` | `MsdfEffect.None` | `Aurora` or `Hologram`: a moving light |
| `GlowWidth` | 24 | Glow around a text with an effect. 0 fills only the inside, in stronger colors |
| `GlowStrength` | 1 | 0 to 1 |

Members:
- `SetShadow(Color shade, Vector2 offset, float blur = 0f)` and `ClearShadow()`.
- `MaxOutline`: the widest outline, shadow blur or glow this font allows at this size.
- `preferredWidth`, `preferredHeight`: so `ContentSizeFitter` and layout groups size the text.
- `TryGetLink(Vector2 screenPoint, Camera eventCamera, out string link)`: the camera is null for a Screen Space - Overlay canvas. `TryGetLinkAt(Vector2 localPoint, out string link)` takes a point in the text's local space. `Links` lists the link names in order.
- `static float? MsdfText.EffectTime`: the time all effects show. Null (default) is `Time.time`.
- `const float MsdfText.EffectPeriod = 8`: effects repeat every 8 seconds.

Texts with the same font share the font's material, whatever their colors, outlines, shadows, effects and tags, because all of that is written into the vertices. Do not assign `material` to style a text.

## Fonts

An `MsdfFont` is a ScriptableObject with one atlas, one material, a glyph table and the font's OpenType layout tables. It is baked in the editor only. A player cannot bake, but it makes characters that were not baked at run time (the fallback, below).

**Bake from the Project window.** Right-click a ttf or otf, then **Create > MSDF Font**. This makes `<font name> MSDF.asset` beside the font file and bakes it. To bake again, change the settings in the asset's inspector and press **Bake**.

**Bake from editor code:**
```csharp
using Zaffre.UI;
using Zaffre.UI.EditorTools;

// Makes "<name> MSDF.asset" beside the font file, or takes the one that is there, then bakes it.
MsdfFont font = MsdfFontBaker.CreateAndBake("Assets/Fonts/Body.ttf", (asset, s) =>
{
    s.charset = MsdfCharset.Ascii | MsdfCharset.Hangul2350 | MsdfCharset.Punctuation;
    s.extra = "€₩→";      // more characters
    s.range = 16;           // see the width limit
    s.compress = true;      // body text
});

// Change settings and bake again:
font.Bake.range = 24;
MsdfFontBaker.Bake(font);
```

**Bake from the command line** (Unity must not already have the project open):
```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii,Hangul2350
```
Options:
- `-font a.ttf;b.otf`: one or more fonts, separated by `;`.
- `-charset Ascii,Latin`: flag names joined by commas, or `None`.
- `-extra "…"`: more characters.
- `-em 52`: em size.
- `-range 10`: distance range.
- `-uncompressed`: turns compression off.
- `-fallback Assets/Fonts/Other.ttf`: the fallback font.

**Bake settings** (`font.Bake`):

| Field | Default | Meaning |
|---|---|---|
| `emSize` | 52 | Font size in atlas texels (16 to 96). Below 48, gaps between strokes of bold Korean close up a little. Larger makes a larger atlas |
| `range` | 10 | Distance range in texels (2 to 48). Limits outline, shadow blur and glow |
| `charset` | `Ascii \| Hangul2350` | Flags, below |
| `extra` | "" | More characters to bake |
| `compress` | true | On: one distance channel, BC4 on PC, ASTC 6x6 on phones. Off: multi-channel, uncompressed, about 9 times the memory |

**Charsets** (`MsdfCharset`, combine with `|`):
- `Ascii`: Latin letters, digits and basic punctuation.
- `Latin`: Latin-1 and Latin Extended-A, U+00A0 to U+017F.
- `Cyrillic`: U+0400 to U+045F and U+0490 to U+04FF.
- `Greek`: U+0370 to U+03FF.
- `Arabic`: U+0600 to U+06FF, with the forms the font makes of the letters.
- `Hebrew`: U+0591 to U+05F4.
- `Thai`: U+0E01 to U+0E5B.
- `Kana`: hiragana, katakana, and Chinese and Japanese punctuation and brackets.
- `Punctuation`: General Punctuation and currency signs.
- `Hangul2350`: the 2,350 common Korean syllables.
- `Hangul`: all 11,172 syllables. The atlas is more than 4 times larger.

There is no set for Chinese characters (kanji, hanzi): put the ones used in `extra`, or leave them to the fallback.

The baker also bakes the glyphs the font makes from the chosen characters (Arabic joining forms, ligatures, marks). For example, Noto Sans Arabic baked with 263 characters holds 186 more glyphs.

Other members:
- `Fallback` (a Unity `Font`): where characters that were not baked come from. `CreateAndBake` sets it to the source font, so Korean syllables outside `Hangul2350` still appear in the same typeface.
- `CanShape`: false for assets baked before 0.3, which draw but do not shape. Bake them again.
- `HasCharacter(int)`, `HasKerning`, `CharacterCount`, `GlyphCount`, `Range`, `EmSize`, `Atlas`, `Material`.

### The width limit

Outline, shadow blur (with the outline) and glow reach at most:

    FontSize × range / 2 / emSize    (canvas pixels)

`text.MaxOutline` gives this value. Wider values are cut off without a warning.

Examples with emSize 52:

| FontSize | range 10 (default) | range 24 | range 48 (max) |
|---|---|---|---|
| 24 | 2.3 | 5.5 | 11 |
| 40 | 3.8 | 9.2 | 18 |
| 96 | 9.2 | 22 | 44 |

To get a width `w` at size `f`, bake with `range ≥ ceil(w × 2 × emSize / f)`. The default `GlowWidth` of 24 needs a large range or a large font: the demo in the package's repository bakes its glow font with range 40.

### Body text and titles

- **Compress on** (default) suits body text. Above about 150 px, corners turn slightly uneven.
- **Compress off** suits large titles: corners stay sharp at any size, but it costs about 9 times the memory. Bake only the characters the titles use (`charset = 0`, `extra = "VICTORYDEFAT"`, for example).
- The demo font with 2,445 characters, compressed, is a 2816 x 2800 atlas of 3.8 MB and bakes in about 5 seconds on an 18-core Mac.

## Rich text tags

| Tag | Does |
|---|---|
| `<b>` `<i>` `<u>` `<s>` | Bold, italic, underline, strikethrough. Bold and italic are made from the one baked font: strokes grow, letters lean |
| `<color=#3ddbb4>` `<#3ddbb4>` `<color=red>` | Face color: #RGB, #RGBA, #RRGGBB, #RRGGBBAA, or a name Unity knows |
| `<alpha=#80>` | Opacity until the next alpha tag or `</alpha>` |
| `<size=48>` `<size=+8>` `<size=150%>` | Canvas pixels, a change, or a part of the component's size |
| `<br>` | Line break |
| `<noparse>…</noparse>` | Shows tags as plain text |
| `<sprite=coin>` `<sprite=3>` `<sprite name="coin" tint=1>` | A sprite from the text's sheet, by name or number from 0 |
| `<link=id>…</link>` | A clickable part |
| `<style=Title>…</style>` | The tags of a style |

Any other text in angle brackets is shown as written, including unknown style names.

## Inline sprites

1. **Assets > Create > MSDF Sprite Sheet**. Fill `sprites` with sprites that all come from one texture (one atlas), or call `sheet.SetSprites(Sprite[])`.
2. Set `text.Sprites = sheet` and write `<sprite=coin>` or `<sprite=0>`.

Sizing and color:
- A sprite is `FontSize × Scale` tall (`Scale` defaults to 1).
- Its middle sits `Middle × FontSize` above the baseline (`Middle` defaults to 0.35, about the middle of capital letters).
- It keeps its own colors. `tint=1` makes it take the text color.

A text with a sheet draws with a copy of the font's material that also reads the sheet's texture: one copy per pair of font and sheet. So sprites stay in the text's draw call. Texts without a sheet keep the font's material, and their shader variant does not read sprites at all.

## Links

```csharp
text.Text = "See <link=burn>Burn</link> and <link=freeze>Freeze</link>.";
text.raycastTarget = true;                                   // on by default; clicks need it
var links = text.gameObject.AddComponent<MsdfLinks>();       // UI > Msdf Links
links.Clicked.AddListener(id => ShowGlossary(id));           // UnityEvent<string>
```
- A click outside any link goes on to the parents, so a text inside a Button still presses the button.
- For hover or custom input, use `text.TryGetLink(screenPoint, eventCamera, out var id)`.
- Links are not styled automatically. Add tags such as `<u><color=#4af>` inside the link, or use a style.

## Style sheets

1. **Assets > Create > MSDF Style Sheet**. Each style has a `name`, `opening` tags such as `<b><color=#ffcc00><size=120%>`, and optional `closing` tags. Empty closing tags close the opening ones in reverse order.
2. Set `text.StyleSheet = sheet`, or set `MsdfStyleSheet.Default = sheet` once for every text without its own.
3. Write `<style=Damage>120</style>`. Styles may use other styles.

From code: `sheet.Set("Damage", "<b><color=#ff5040>", null);`. If you change a sheet or `MsdfStyleSheet.Default` while texts are on screen, call `SetAllDirty()` on those texts.

## Glow and fill effects

```csharp
text.Effect = MsdfEffect.Aurora;    // or MsdfEffect.Hologram
text.GlowWidth = 12f;               // within MaxOutline; 0 fills only the inside
text.GlowStrength = 0.8f;
text.color = Color.white;           // effects multiply the text color, so white shows them best
```
- **Aurora:** green, blue and violet bands that drift slowly, with a glow of uneven height.
- **Hologram:** scan lines, shifting colors, bright edges and a slight flicker.
- **Fill only:** with `GlowWidth = 0` the light only fills the letters. Outline and shadow still work with either effect.
- **During pause:** effects stand still while `Time.timeScale` is 0. To keep them moving, set `MsdfText.EffectTime = Time.unscaledTime` every frame. To hold one moment, set it once.
- **No still glow:** there is no glow with one unchanging color. For a soft halo in one color, use a shadow with zero offset and a blur: `text.SetShadow(glowColor, Vector2.zero, 6f)`. This stays within the width limit.
- **Draw order:** the glow is drawn as one layer under the whole text, so it never covers neighboring letters.

## Other scripts

- **Shaping.** It uses the font's GSUB, GPOS and GDEF tables:
  - Arabic positional forms (`isol` `fina` `medi` `init`).
  - Required ligatures and substitutions (`rlig` `rclt` `ccmp` `locl` `calt`).
  - Optional ligatures (`liga` `clig`, controlled by `Ligatures`).
  - Kerning (`kern` `dist`, controlled by `Kerning`).
  - Mark placement (`mark` `mkmk` `abvm` `blwm`).

  Choose a font that has these tables for the script, for example Noto Sans Arabic or Noto Sans Thai.
- **Right to left.** `Direction = Auto` runs a paragraph right to left when its first strong letter is Arabic or Hebrew. Numbers, brackets and the bidi controls U+202A to U+202E and U+2066 to U+2069 follow the Unicode Bidirectional Algorithm, and brackets mirror. `Alignment` stays on screen, so right-aligned Arabic needs `MiddleRight` or similar.
- **Line breaks.**
  - Lines break at spaces, U+200B, and between Chinese and Japanese characters.
  - Closing punctuation such as 。 and 」 never starts a line, and ( never ends one.
  - Korean breaks by word, or between syllables with `LineBreak = Character`.
  - Thai has no spaces and no dictionary here: insert U+200B between words.
  - A word longer than the line breaks between characters, never between a letter and its marks.
- **Fallback.** Characters that were not baked are made on first use, from the font asset's `Fallback` font, then from fonts installed on the device.
  - They share one global atlas and the same material and draw call.
  - They are not shaped by layout tables. Arabic from the fallback joins through Unicode presentation forms, without other ligatures, and its marks are centered.
  - A character that no font has shows as □, and is logged once.
  - Color emoji cannot appear.
- **Not supported:**
  - Shaping of scripts that reorder or split letters (Devanagari, Bengali, Tamil, Khmer, Myanmar).
  - Nastaliq cursive attachment.
  - Vertical text.
  - Color emoji.
  - Baking variable fonts except in their default shape. CFF2 and bitmap fonts cannot be baked.

## Moving from TextMeshPro

| TextMeshProUGUI | MsdfText |
|---|---|
| `text` | `Text` |
| `font` (TMP_FontAsset) | `Font` (MsdfFont baked from the same ttf or otf) |
| `fontSize` | `FontSize` (canvas pixels) |
| `color` | `color` |
| `alignment` (TextAlignmentOptions) | `Alignment` (TextAnchor) |
| `textWrappingMode` / `enableWordWrapping` | `Wrap` |
| `lineSpacing` | `LineSpacing` (a multiplier, 1 = normal; units differ) |
| `characterSpacing` | `LetterSpacing` (a multiple of the font size; units differ) |
| `richText` | `RichText` |
| `fontFeatures` (older: `enableKerning`) | `Kerning`, `Ligatures` |
| `isRightToLeftText` | `Direction` (real bidi and Arabic joining, not just reversal) |
| outline in a material preset | `OutlineWidth`, `OutlineColor` on the component |
| underlay in a material preset | `SetShadow(color, offset, blur)` |
| glow in a material preset | `Effect` with `GlowWidth` (animated only), or a zero-offset blurred shadow |
| `spriteAsset` | `Sprites` (MsdfSpriteSheet) |
| `styleSheet` | `StyleSheet` or `MsdfStyleSheet.Default` |
| `<link>` with `TMP_TextUtilities.FindIntersectingLink` | `MsdfLinks.Clicked`, or `TryGetLink` |
| `preferredWidth` / `GetPreferredValues` | `preferredWidth`, `preferredHeight` |

These have no equivalent, so keep TextMeshPro where they matter:
- `TMP_InputField`
- `enableAutoSizing`
- `overflowMode` (ellipsis, pages, linked text)
- the tags `<sup>`, `<sub>`, `<mark>`, `<font>`, `<voffset>`, `<cspace>` and the like
- per-character mesh access (`textInfo`) for vertex animation

Bake the outline width into the MSDF font's `range` before porting a thick TMP outline, or it is cut off. TMP material presets disappear: every style is per component, and texts in one font stay in one draw call.

## Cost

Measured in a macOS player on an M5 Max, median of six runs:

| | UI Text | TextMeshPro | MSDF Text |
|---|---|---|---|
| CPU: set 102 Korean characters (wrapped) and build the mesh | 33 µs | 87 µs | 45 µs |
| CPU: the same with an outline | 239 µs | 87 µs | 78 µs |
| Draw calls: 40 labels in 10 outline styles | 1 | 10 | 1 |
| GPU: a 1920 x 1080 screen of 28 px text, plain | 12 µs | 11 µs (Mobile shader) | 26 µs |
| GPU: the same with an outline | 83 µs | 14 µs (Mobile shader) | 59 µs |

Effects on the same screen:
- Fills: 44 µs (aurora), 56 µs (hologram).
- 3 px glows: 128 µs (aurora), 138 µs (hologram).

Fonts with layout features to apply cost more on the CPU. Setting 102 English characters took 47 µs with a font that has none, and 71 µs with Inter (kerning, contextual alternates). 97 Arabic characters in Noto Sans Arabic took 98 µs.
