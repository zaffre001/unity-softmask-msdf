using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zaffre.UI
{
    /// <summary>Sets of characters to bake. Several can be combined.</summary>
    [Flags]
    public enum MsdfCharset
    {
        /// <summary>ASCII: Latin letters, digits and basic punctuation.</summary>
        Ascii = 1,
        /// <summary>The 2,350 common Korean syllables (KS X 1001). The fallback makes the others from the same font.</summary>
        Hangul2350 = 8,
        /// <summary>All 11,172 Korean syllables. The atlas gets more than four times larger.</summary>
        Hangul = 16,
    }

    /// <summary>
    /// A font baked into a multi-channel signed distance field (MSDF): one atlas, one material and a table of glyphs. <see cref="MsdfText"/> draws it.
    /// To make one, right-click a font file (ttf or otf) in the Project window and choose Create > MSDF Font.
    /// To bake it again, change the values in the inspector of this asset and press Bake.
    /// Characters that were not baked (symbols, other scripts) are made at run time by <see cref="MsdfFallback"/> and drawn together with the rest.
    /// </summary>
    public sealed class MsdfFont : ScriptableObject
    {
        /// <summary>One character. Plane is its place at font size 1, with the origin at the left end of the baseline. Uv is its place in the atlas. Width 0 means there is nothing to draw (a space).
        /// Fallback glyphs have <see cref="MsdfFallback.UvOffset"/> added to the x of their uv, which tells the shader which texture to read.</summary>
        [Serializable]
        public struct Glyph
        {
            public int Unicode;
            public float Advance;
            public Rect Plane, Uv;

            public readonly bool IsFallback => Uv.xMin >= MsdfFallback.UvOffset;
        }

        [Serializable]
        public sealed class BakeSettings
        {
            [Tooltip("GUID of the font file to bake.")]
            public string fontGuid;
            [Tooltip("Font size in texels. Gaps between strokes under 2 texels close up a little (visible in bold Korean below 48). Larger values make a larger atlas.")]
            [Range(16, 96)] public int emSize = 52;
            [Tooltip("Width of the distance field in texels, inside and outside together. Outlines, shadows and glows reach half of it: widest outline = font size x range / 2 / em size.")]
            [Range(2, 48)] public int range = 10;
            [Tooltip("Sets of characters to bake.")]
            public MsdfCharset charset = MsdfCharset.Ascii | MsdfCharset.Hangul2350;
            [Tooltip("More characters to bake.")]
            [TextArea] public string extra = "";
            [Tooltip("On (body text): a single distance, compressed for the platform (ASTC 6x6 on phones, BC4 on PC). Corners are very slightly round.\n" +
                     "Off (titles): multi-channel distances (MSDF), not compressed. Corners stay sharp beyond 150 px, but each character takes 9 times the memory, so bake only the ones you need.")]
            public bool compress = true;
        }

        /// <summary>
        /// Kerning by class: characters that kern alike share one. First and Second hold the class of every glyph (0: none), and Values the
        /// change in font units, one row for each first class. Unit turns font units into font size 1.
        /// </summary>
        [Serializable]
        public sealed class KerningTable
        {
            public ushort[] First = Array.Empty<ushort>(), Second = Array.Empty<ushort>();
            public short[] Values = Array.Empty<short>();
            public int Columns;
            public float Unit;
        }

        [SerializeField] BakeSettings bake = new();
        [Tooltip("Characters that were not baked are looked up here first, then in the fonts of the device. This font file goes into the build.")]
        [SerializeField] Font fallback;
        [SerializeField, HideInInspector] Texture2D atlas;
        [SerializeField, HideInInspector] Material material;
        [SerializeField, HideInInspector] float emSize = 1f, range = 1f, ascender, descender, lineHeight;
        [SerializeField, HideInInspector] Glyph[] glyphs = Array.Empty<Glyph>();
        [SerializeField, HideInInspector] KerningTable kerning = new();

        Dictionary<int, int> _index;

        public BakeSettings Bake => bake;
        public Texture2D Atlas => atlas;
        public Material Material => material;
        public Font Fallback { get => fallback; set => fallback = value; }
        public int GlyphCount => glyphs.Length;
        /// <summary>Font size 1 in atlas texels.</summary>
        public float EmSize => emSize;
        /// <summary>Width of the distance field in texels.</summary>
        public float Range => range;
        /// <summary>Top, bottom and line height from the baseline at font size 1 (the bottom is negative).</summary>
        public float Ascender => ascender;
        public float Descender => descender;
        public float LineHeight => lineHeight;
        /// <summary>False if the font file has no kerning, or the asset was baked before kerning was supported.</summary>
        public bool HasKerning => kerning.Values.Length > 0;

        Dictionary<int, int> Index
        {
            get
            {
                if (_index != null)
                    return _index;
                _index = new Dictionary<int, int>(glyphs.Length);
                for (var i = 0; i < glyphs.Length; i++)
                    _index[glyphs[i].Unicode] = i;
                return _index;
            }
        }

        /// <summary>Finds a glyph. A character that was not baked comes from the fallback. If it is not there either, you get □, and false if that is missing too.</summary>
        public bool TryGlyph(int unicode, out Glyph glyph)
        {
            if (Index.TryGetValue(unicode, out var at))
            {
                glyph = glyphs[at];
                return true;
            }
            if (MsdfFallback.TryGlyph(fallback, unicode, out glyph))
                return true;
            return unicode != '□' && TryGlyph('□', out glyph);
        }

        /// <summary>Change to the distance between two neighboring characters, at font size 1. 0 if either of them was not baked.</summary>
        public float Kerning(int first, int second)
        {
            if (!HasKerning || !Index.TryGetValue(first, out var a) || !Index.TryGetValue(second, out var b))
                return 0f;
            int row = kerning.First[a], column = kerning.Second[b];
            return row == 0 || column == 0 ? 0f : kerning.Values[(row - 1) * kerning.Columns + column - 1] * kerning.Unit;
        }

        /// <summary>Stores the result of a bake. Called by the baker.</summary>
        public void SetBaked(Texture2D newAtlas, Material newMaterial, float newEmSize, float newRange, float newAscender, float newDescender,
            float newLineHeight, Glyph[] newGlyphs, KerningTable newKerning)
        {
            atlas = newAtlas;
            material = newMaterial;
            emSize = newEmSize;
            range = newRange;
            ascender = newAscender;
            descender = newDescender;
            lineHeight = newLineHeight;
            glyphs = newGlyphs;
            kerning = newKerning;
            _index = null;
        }
    }
}
