# Changelog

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
