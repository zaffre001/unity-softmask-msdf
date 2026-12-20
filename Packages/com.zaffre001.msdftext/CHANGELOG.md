# Changelog

## 0.3.0

Bake your font assets again. Those baked before still draw text, but do not shape it.

- Shaping with the OpenType layout tables of the font (GSUB, GPOS, GDEF), read at run time: Arabic letters join, ligatures are made (`Ligatures` turns off the optional ones), marks sit where the font puts them, and kerning can depend on the letters around. The atlas holds glyphs instead of characters, and the baker adds the glyphs that the font makes of the chosen characters.
- Right to left text, by the Unicode Bidirectional Algorithm, mixed with left to right text and numbers. `Direction` sets the way of a paragraph, or leaves it to its first letter.
- Arabic from the fallback joins too, with the presentation forms of the device fonts.
- Line breaks: Chinese and Japanese break between characters also in `Word` mode, and punctuation never starts a line. Thai breaks at U+200B. A mark never goes to another line than its letter.
- Sprites in the text: `MsdfSpriteSheet` and `<sprite=name>`, drawn in the same batch as the text.
- Links: `<link=id>`, `MsdfText.TryGetLink` and the `MsdfLinks` component.
- Style sheets: `MsdfStyleSheet` and `<style=name>`.
- New character sets: Latin, Cyrillic, Greek, Arabic, Hebrew, Thai, Kana and Punctuation.
- Setting a text costs about what it did before with fonts that have nothing to shape, and drawing text without pictures as much as before.
- `MsdfFont.Glyph.Unicode` is now `Id`, the index of the glyph in the font file. `MsdfFont.GlyphCount` counts glyphs, `CharacterCount` characters.

## 0.2.1

- Less work for the GPU: the quads end where the style of the text ends, and the light of an effect is only computed where it is seen. The pictures stay the same.
- Holograms no longer show thin lines from neighboring characters of the atlas.

## 0.2.0

- Rich text: b, i, u, s, color, alpha, size, br and noparse. It is on by default. Turn off `RichText` to show tags as plain text.
- Kerning from the font file (GPOS or kern). Bake your font assets again to get it.
- Aurora and hologram effects, as a glow or as a fill of the letters.
- The distance range can be up to 48 texels, for wider glows.

## 0.1.0

First version.
