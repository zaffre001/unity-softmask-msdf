using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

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
        /// <summary>Latin-1 and Latin Extended-A: the letters of the languages of Europe, and the common signs (U+00A0 to U+017F).</summary>
        Latin = 32,
        /// <summary>Cyrillic (U+0400 to U+045F and U+0490 to U+04FF): Russian, Ukrainian, Bulgarian, Serbian, Kazakh ...</summary>
        Cyrillic = 64,
        /// <summary>Greek (U+0370 to U+03FF).</summary>
        Greek = 128,
        /// <summary>Arabic (U+0600 to U+06FF), with the forms that the font makes of the letters.</summary>
        Arabic = 256,
        /// <summary>Hebrew (U+0591 to U+05F4).</summary>
        Hebrew = 512,
        /// <summary>Thai (U+0E01 to U+0E5B).</summary>
        Thai = 1024,
        /// <summary>Hiragana, katakana, and the signs and brackets of Chinese and Japanese. Kanji come from the fallback, or add the ones you use as more characters.</summary>
        Kana = 2048,
        /// <summary>Quotes, dashes, the ellipsis, the bullet and other signs of General Punctuation, and currency signs (U+2010 to U+205E, U+20A0 to U+20BF).</summary>
        Punctuation = 4096,
    }

    /// <summary>
    /// A font baked into a multi-channel signed distance field (MSDF): one atlas, one material and a table of glyphs. <see cref="MsdfText"/> draws it.
    /// To make one, right-click a font file (ttf or otf) in the Project window and choose Create > MSDF Font.
    /// To bake it again, change the values in the inspector of this asset and press Bake.
    /// Characters that were not baked (symbols, other scripts) are made at run time by <see cref="MsdfFallback"/> and drawn together with the rest.
    /// </summary>
    public sealed class MsdfFont : ScriptableObject
    {
        /// <summary>One glyph. Plane is its place at font size 1, with the origin at the left end of the baseline. Uv is its place in the atlas. Width 0 means there is nothing to draw (a space).
        /// Fallback glyphs have <see cref="MsdfFallback.UvOffset"/> added to the x of their uv, which tells the shader which texture to read.</summary>
        [Serializable]
        public struct Glyph
        {
            /// <summary>Index of the glyph in the font file. For fallback glyphs, and in fonts baked before 0.3, the character.</summary>
            [FormerlySerializedAs("Unicode")] public int Id;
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
        [Tooltip("The characters that were baked, and the glyph of each (an index into glyphs).")]
        [SerializeField, HideInInspector] int[] characters = Array.Empty<int>(), characterGlyphs = Array.Empty<int>();
        [Tooltip("The OpenType layout tables of the font file (GSUB, GPOS, GDEF), read while text is shaped.")]
        [SerializeField, HideInInspector] byte[] gsub = Array.Empty<byte>(), gpos = Array.Empty<byte>(), gdef = Array.Empty<byte>();
        [SerializeField, HideInInspector] int unitsPerEm = 1000;

        Dictionary<int, int> _index, _characters;
        OtLayout _layout;
        bool _layoutRead;

        public BakeSettings Bake => bake;
        public Texture2D Atlas => atlas;
        public Material Material => material;
        public Font Fallback { get => fallback; set => fallback = value; }
        public int GlyphCount => glyphs.Length;
        /// <summary>Number of characters that were baked. Some of them may share a glyph, and the font may have made more glyphs of them.</summary>
        public int CharacterCount => characters.Length > 0 ? characters.Length : glyphs.Length;
        /// <summary>Font size 1 in atlas texels.</summary>
        public float EmSize => emSize;
        /// <summary>Width of the distance field in texels.</summary>
        public float Range => range;
        /// <summary>Top, bottom and line height from the baseline at font size 1 (the bottom is negative).</summary>
        public float Ascender => ascender;
        public float Descender => descender;
        public float LineHeight => lineHeight;
        /// <summary>False if the font file has no kerning, or the asset was baked before kerning was supported.</summary>
        public bool HasKerning => kerning.Values.Length > 0 || Layout != null && Layout.Has(true, OtLayout.Kern);
        /// <summary>Whether the font can shape text: join Arabic letters, make ligatures and place marks. Fonts baked before 0.3 cannot.</summary>
        public bool CanShape => Layout != null;

        /// <summary>Glyphs by their index in the font file.</summary>
        Dictionary<int, int> Index
        {
            get
            {
                if (_index != null)
                    return _index;
                _index = new Dictionary<int, int>(glyphs.Length);
                for (var i = 0; i < glyphs.Length; i++)
                    _index[glyphs[i].Id] = i;
                return _index;
            }
        }

        /// <summary>Glyphs by character. Fonts baked before 0.3 have a glyph for each character, under its number.</summary>
        Dictionary<int, int> Characters
        {
            get
            {
                if (_characters != null)
                    return _characters;
                if (characters.Length == 0)
                    return _characters = Index;
                _characters = new Dictionary<int, int>(characters.Length);
                for (var i = 0; i < characters.Length; i++)
                    _characters[characters[i]] = characterGlyphs[i];
                return _characters;
            }
        }

        internal OtLayout Layout
        {
            get
            {
                if (_layoutRead)
                    return _layout;
                _layoutRead = true;
                if (characters.Length > 0 && (gsub.Length > 0 || gpos.Length > 0 || gdef.Length > 0))
                    _layout = new OtLayout(gsub, gpos, gdef, unitsPerEm);
                return _layout;
            }
        }

        /// <summary>Was the character baked?</summary>
        public bool HasCharacter(int unicode) => Characters.ContainsKey(unicode);

        /// <summary>The glyph of a baked character: its index in the font file, and where it is in this asset.</summary>
        internal bool TryCharacter(int unicode, out int id)
        {
            if (Characters.TryGetValue(unicode, out var at))
            {
                id = glyphs[at].Id;
                return true;
            }
            id = 0;
            return false;
        }

        /// <summary>Where the glyph of a baked character is in this asset, or -1.</summary>
        internal int SlotOf(int unicode) => Characters.TryGetValue(unicode, out var at) ? at : -1;

        /// <summary>Where a glyph is in this asset, by its index in the font file, or -1.</summary>
        internal int SlotOfId(int id) => Index.TryGetValue(id, out var at) ? at : -1;

        internal ref readonly Glyph GlyphAt(int slot) => ref glyphs[slot];

        /// <summary>Finds the glyph of a character. A character that was not baked comes from the fallback. If it is not there either, you get □, and false if that is missing too.</summary>
        public bool TryGlyph(int unicode, out Glyph glyph)
        {
            if (Characters.TryGetValue(unicode, out var at))
            {
                glyph = glyphs[at];
                return true;
            }
            if (MsdfFallback.TryGlyph(fallback, unicode, out glyph))
                return true;
            return unicode != '□' && TryGlyph('□', out glyph);
        }

        /// <summary>Change to the distance between two neighboring characters, at font size 1, as the kern feature of the font says. 0 if either of them was not baked.</summary>
        public float Kerning(int first, int second)
        {
            if (!TryCharacter(first, out var a) || !TryCharacter(second, out var b))
                return 0f;
            if (Layout != null && Layout.Has(true, OtLayout.Kern))
            {
                var pair = new OtBuffer();
                foreach (var id in new[] { a, b })
                    pair.Add(new OtGlyph { Id = id, Mask = OtLayout.Everywhere, Class = (byte)Layout.GlyphClass(id) });
                Layout.Position(pair, Layout.PlanFor(true, MsdfScripts.TagOf(MsdfScripts.ScriptOf(first)), OtLayout.Kern));
                return pair[0].Advance + pair[1].X;
            }
            return KerningOfGlyphs(a, b);
        }

        /// <summary>From the kerning table of fonts that have no GPOS (by the index of the glyphs in the font file).</summary>
        internal float KerningOfGlyphs(int first, int second)
        {
            if (kerning.Values.Length == 0 || !Index.TryGetValue(first, out var a) || !Index.TryGetValue(second, out var b))
                return 0f;
            int row = kerning.First[a], column = kerning.Second[b];
            return row == 0 || column == 0 ? 0f : kerning.Values[(row - 1) * kerning.Columns + column - 1] * kerning.Unit;
        }

        /// <summary>The same as <see cref="KerningOfGlyphs"/>, by where the glyphs are in this asset.</summary>
        internal float KerningOfSlots(int first, int second)
        {
            if (first < 0 || second < 0 || first >= kerning.First.Length || second >= kerning.Second.Length)
                return 0f;
            int row = kerning.First[first], column = kerning.Second[second];
            return row == 0 || column == 0 ? 0f : kerning.Values[(row - 1) * kerning.Columns + column - 1] * kerning.Unit;
        }

        internal bool HasKerningTable => kerning.Values.Length > 0;

        /// <summary>Stores the result of a bake. Called by the baker.</summary>
        public void SetBaked(Texture2D newAtlas, Material newMaterial, float newEmSize, float newRange, float newAscender, float newDescender,
            float newLineHeight, Glyph[] newGlyphs, KerningTable newKerning, int[] newCharacters, int[] newCharacterGlyphs, int newUnitsPerEm,
            byte[] newGsub, byte[] newGpos, byte[] newGdef)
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
            characters = newCharacters;
            characterGlyphs = newCharacterGlyphs;
            unitsPerEm = newUnitsPerEm;
            gsub = newGsub ?? Array.Empty<byte>();
            gpos = newGpos ?? Array.Empty<byte>();
            gdef = newGdef ?? Array.Empty<byte>();
            _index = _characters = null;
            _layout = null;
            _layoutRead = false;
        }

        void OnValidate()
        {
            _index = _characters = null;
            _layout = null;
            _layoutRead = false;
        }
    }
}
