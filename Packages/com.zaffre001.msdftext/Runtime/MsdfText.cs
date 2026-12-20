using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Zaffre.UI
{
    /// <summary>Where lines may break.</summary>
    public enum MsdfLineBreak
    {
        /// <summary>Only at spaces.</summary>
        Word,
        /// <summary>Also between Korean, Chinese and Japanese characters. Punctuation never starts a line, and a number stays with its unit.</summary>
        Character,
    }

    /// <summary>
    /// UI text drawn from a baked distance field font (<see cref="MsdfFont"/>). At any size or tilt its edge is one screen pixel wide
    /// and corners stay sharp. Draws outlines and shadows too.
    /// <list type="bullet">
    /// <item>Color, outline and shadow are all in the vertices. Texts with the same font share one material and one batch, however they are styled.</item>
    /// <item>The same holds under a SoftMask (com.zaffre001.softmask): one material per mask. The shader takes soft masks directly when that package is installed,
    /// so there is nothing to set up. Mask (stencil) and RectMask2D work too.</item>
    /// <item>Characters that were not baked are made at run time by <see cref="MsdfFallback"/>, in the same material and batch.</item>
    /// <item>Lines break at spaces. Only a word longer than the line breaks between characters. With <see cref="LineBreak"/> set to Character,
    /// Korean, Chinese and Japanese also break inside words.</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    [AddComponentMenu("UI/Msdf Text")]
    public sealed class MsdfText : MaskableGraphic, ILayoutElement
    {
        struct Placed
        {
            public MsdfFont.Glyph Glyph;
            public float X;
        }

        struct Line
        {
            public int Start, End;
            public float Width;
        }

        static readonly List<Placed> Glyphs = new();
        static readonly List<Line> Lines = new();

        [SerializeField] MsdfFont font;
        [SerializeField, TextArea(2, 8)] string text = "";
        [SerializeField, Min(1f)] float fontSize = 40f;
        [SerializeField] TextAnchor alignment = TextAnchor.UpperLeft;
        [Tooltip("Continue on the next line when the text is wider than the rectangle.")]
        [SerializeField] bool wrap = true;
        [Tooltip("Where lines may break. Word: at spaces. Character: also between Korean, Chinese and Japanese characters.")]
        [SerializeField] MsdfLineBreak lineBreak = MsdfLineBreak.Word;
        [Tooltip("Multiplier for the line height.")]
        [SerializeField] float lineSpacing = 1f;
        [Tooltip("Extra space between characters, as a multiple of the font size.")]
        [SerializeField] float letterSpacing;

        [Header("Outline")]
        [Tooltip("Outline width (canvas pixels). Reaches at most half the distance range chosen when the font was baked.")]
        [SerializeField, Min(0f)] float outlineWidth;
        [SerializeField] Color outlineColor = Color.black;

        [Header("Shadow")]
        [SerializeField] bool shadow;
        [SerializeField] Color shadowColor = new(0f, 0f, 0f, 0.5f);
        [Tooltip("Shadow offset (canvas pixels, y up).")]
        [SerializeField] Vector2 shadowOffset = new(0f, -4f);
        [Tooltip("Width of the shadow blur (canvas pixels). Outline and blur together stay within the distance range.")]
        [SerializeField, Min(0f)] float shadowBlur;

        public MsdfFont Font
        {
            get => font;
            set
            {
                if (font == value)
                    return;
                font = value;
                SetAllDirty();
            }
        }

        public string Text
        {
            get => text;
            set
            {
                value ??= "";
                if (text == value)
                    return;
                text = value;
                Changed();
            }
        }

        public float FontSize { get => fontSize; set { fontSize = Mathf.Max(1f, value); Changed(); } }
        public TextAnchor Alignment { get => alignment; set { alignment = value; SetVerticesDirty(); } }
        public bool Wrap { get => wrap; set { wrap = value; Changed(); } }
        public MsdfLineBreak LineBreak { get => lineBreak; set { lineBreak = value; Changed(); } }
        public float LineSpacing { get => lineSpacing; set { lineSpacing = value; Changed(); } }
        public float LetterSpacing { get => letterSpacing; set { letterSpacing = value; Changed(); } }
        public float OutlineWidth { get => outlineWidth; set { outlineWidth = Mathf.Max(0f, value); SetVerticesDirty(); } }
        public Color OutlineColor { get => outlineColor; set { outlineColor = value; SetVerticesDirty(); } }

        public bool Shadow { get => shadow; set { shadow = value; SetVerticesDirty(); } }
        public Color ShadowColor { get => shadowColor; set { shadowColor = value; SetVerticesDirty(); } }
        /// <summary>Shadow offset (canvas pixels, y up).</summary>
        public Vector2 ShadowOffset { get => shadowOffset; set { shadowOffset = value; SetVerticesDirty(); } }
        /// <summary>Width of the shadow blur (canvas pixels).</summary>
        public float ShadowBlur { get => shadowBlur; set { shadowBlur = Mathf.Max(0f, value); SetVerticesDirty(); } }

        /// <summary>The widest outline that this font can draw at this size (canvas pixels).</summary>
        public float MaxOutline => font != null ? font.Range * 0.5f / font.EmSize * fontSize : 0f;

        public void SetShadow(Color shade, Vector2 offset, float blur = 0f)
        {
            shadow = true;
            shadowColor = shade;
            shadowOffset = offset;
            shadowBlur = Mathf.Max(0f, blur);
            SetVerticesDirty();
        }

        public void ClearShadow()
        {
            shadow = false;
            SetVerticesDirty();
        }

        public override Material defaultMaterial => font != null && font.Material != null ? font.Material : base.defaultMaterial;
        public override Texture mainTexture => font != null && font.Atlas != null ? font.Atlas : base.mainTexture;

        protected override void OnEnable()
        {
            base.OnEnable();
            MsdfFallback.Cleared += SetVerticesDirty;
        }

        protected override void OnDisable()
        {
            MsdfFallback.Cleared -= SetVerticesDirty;
            base.OnDisable();
        }

        void Changed()
        {
            SetVerticesDirty();
            SetLayoutDirty();
        }

        // ── Layout ──────────────────────────────────────────────────

        // Marks that may not start a line, and marks that may not end one
        const string NoLineStart = ".,!?:;)]}>%~…·、。，．！？：；）］｝〉》」』】”’";
        const string NoLineEnd = "([{<（［｛〈《「『【“‘";

        static bool IsEastAsian(int c) => c is (>= 0x1100 and <= 0x11FF) or (>= 0x3040 and <= 0x30FF) or (>= 0x3130 and <= 0x318F)
            or (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF) or (>= 0xAC00 and <= 0xD7A3);

        /// <summary>With Character breaks, may the line break between these two characters?</summary>
        static bool CanBreakBetween(int before, int c)
        {
            if (before == 0x00A0 || c == 0x00A0 || before is >= '0' and <= '9')
                return false;
            if (c < 0x10000 && NoLineStart.IndexOf((char)c) >= 0 || before < 0x10000 && NoLineEnd.IndexOf((char)before) >= 0)
                return false;
            return IsEastAsian(before) || IsEastAsian(c);
        }

        /// <summary>Splits the text into lines and fills Glyphs and Lines (x counts from the left end of the line).</summary>
        void Arrange(float maxWidth)
        {
            Glyphs.Clear();
            Lines.Clear();
            if (font == null || string.IsNullOrEmpty(text))
                return;
            float spacing = letterSpacing * fontSize, x = 0f, width = 0f;
            int lineStart = 0, wordStart = 0;
            float wordX = 0f, widthBeforeWord = 0f;
            var afterSpace = false;
            var before = 0;
            for (var i = 0; i < text.Length; i++)
            {
                int c = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    c = char.ConvertToUtf32(text[i], text[++i]);
                // Characters without width (carriage return, joiners, variation selectors)
                if (c is '\r' or (>= 0x200B and <= 0x200F) or (>= 0xFE00 and <= 0xFE0F) or 0xFEFF)
                    continue;
                if (c == '\n')
                {
                    Lines.Add(new Line { Start = lineStart, End = Glyphs.Count, Width = width });
                    lineStart = wordStart = Glyphs.Count;
                    x = width = 0f;
                    afterSpace = false;
                    before = 0;
                    continue;
                }
                if (c is ' ' or '\t' or 0x3000)
                {
                    font.TryGlyph(c == '\t' ? ' ' : c, out var space);
                    x += space.Advance * fontSize * (c == '\t' ? 4f : 1f) + spacing;
                    afterSpace = true;
                    continue;
                }
                if (!font.TryGlyph(c, out var glyph))
                    continue;
                if (afterSpace || lineBreak == MsdfLineBreak.Character && before != 0 && CanBreakBetween(before, c))
                {
                    afterSpace = false;
                    wordStart = Glyphs.Count;
                    wordX = x;
                    widthBeforeWord = width;
                }
                before = c;
                var advance = glyph.Advance * fontSize;
                if (x + advance > maxWidth && wordStart > lineStart)
                {
                    // Move the whole word to the next line
                    Lines.Add(new Line { Start = lineStart, End = wordStart, Width = widthBeforeWord });
                    for (var k = wordStart; k < Glyphs.Count; k++)
                    {
                        var moved = Glyphs[k];
                        moved.X -= wordX;
                        Glyphs[k] = moved;
                    }
                    width = Glyphs.Count > wordStart ? width - wordX : 0f;
                    x -= wordX;
                    lineStart = wordStart;
                }
                if (x + advance > maxWidth && Glyphs.Count > lineStart)
                {
                    // A single word is longer than the line: break between characters
                    Lines.Add(new Line { Start = lineStart, End = Glyphs.Count, Width = width });
                    lineStart = wordStart = Glyphs.Count;
                    x = 0f;
                }
                Glyphs.Add(new Placed { Glyph = glyph, X = x });
                width = x + advance;
                x = width + spacing;
            }
            Lines.Add(new Line { Start = lineStart, End = Glyphs.Count, Width = width });
            MsdfFallback.Upload();
        }

        float LineStep => font.LineHeight * fontSize * lineSpacing;
        float BlockHeight => font == null || Lines.Count == 0 ? 0f : (font.Ascender - font.Descender) * fontSize + (Lines.Count - 1) * LineStep;

        // A little slack, so that rounding does not wrap a text that fits exactly
        float WrapWidth => wrap ? rectTransform.rect.width + 0.01f : float.PositiveInfinity;

        void ILayoutElement.CalculateLayoutInputHorizontal() { }
        void ILayoutElement.CalculateLayoutInputVertical() { }
        public float minWidth => 0f;
        public float minHeight => 0f;
        public float flexibleWidth => -1f;
        public float flexibleHeight => -1f;
        public int layoutPriority => 0;

        public float preferredWidth
        {
            get
            {
                Arrange(float.PositiveInfinity);
                var widest = 0f;
                foreach (var line in Lines)
                    widest = Mathf.Max(widest, line.Width);
                return widest;
            }
        }

        public float preferredHeight
        {
            get
            {
                Arrange(WrapWidth);
                return BlockHeight;
            }
        }

        // ── Drawing ─────────────────────────────────────────────────

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (font == null || font.Atlas == null)
                return;
            Arrange(WrapWidth);
            if (Glyphs.Count == 0)
                return;

            // Each layer draws the whole text, so that the outline of one character does not cover the face of the one before
            if (shadow && shadowColor.a > 0f)
                AddLayer(vh, shadowOffset, Fade(shadowColor), outlineWidth, shadowBlur);
            if (outlineWidth > 0f && outlineColor.a > 0f)
                AddLayer(vh, Vector2.zero, Fade(outlineColor), outlineWidth, 0f);
            AddLayer(vh, Vector2.zero, color, 0f, 0f);
        }

        /// <summary>Outline and shadow keep their own color and take only the alpha of this component.</summary>
        Color Fade(Color c) => new(c.r, c.g, c.b, c.a * color.a);

        /// <summary>One quad per character. grow is how far it goes out from the edge of the character, blur the width of the blur (both in canvas pixels).</summary>
        void AddLayer(VertexHelper vh, Vector2 offset, Color32 tint, float grow, float blur)
        {
            var rect = rectTransform.rect;
            float ax = (int)alignment % 3 * 0.5f, ay = (int)alignment / 3 * 0.5f;
            var baseline = Mathf.Lerp(rect.yMax, rect.yMin + BlockHeight, ay) - font.Ascender * fontSize + offset.y;
            var vertex = UIVertex.simpleVert;
            vertex.color = tint;
            foreach (var line in Lines)
            {
                var left = Mathf.Lerp(rect.xMin, rect.xMax - line.Width, ax) + offset.x;
                for (var i = line.Start; i < line.End; i++)
                {
                    var g = Glyphs[i].Glyph;
                    if (g.Plane.width <= 0f)
                        continue;
                    float x0 = left + Glyphs[i].X + g.Plane.xMin * fontSize, x1 = left + Glyphs[i].X + g.Plane.xMax * fontSize;
                    float y0 = baseline + g.Plane.yMin * fontSize, y1 = baseline + g.Plane.yMax * fontSize;
                    // The shader wants texels of the atlas that the character is in
                    var texels = (g.IsFallback ? MsdfFallback.EmSize : font.EmSize) / fontSize;
                    float tg = grow * texels, tb = blur * texels;
                    var n = vh.currentVertCount;
                    Corner(vh, ref vertex, x0, y0, g.Uv.xMin, g.Uv.yMin, tg, tb);
                    Corner(vh, ref vertex, x0, y1, g.Uv.xMin, g.Uv.yMax, tg, tb);
                    Corner(vh, ref vertex, x1, y1, g.Uv.xMax, g.Uv.yMax, tg, tb);
                    Corner(vh, ref vertex, x1, y0, g.Uv.xMax, g.Uv.yMin, tg, tb);
                    vh.AddTriangle(n, n + 1, n + 2);
                    vh.AddTriangle(n + 2, n + 3, n);
                }
                baseline -= LineStep;
            }
        }

        static void Corner(VertexHelper vh, ref UIVertex vertex, float x, float y, float u, float v, float grow, float blur)
        {
            vertex.position = new Vector3(x, y);
            vertex.uv0 = new Vector4(u, v, grow, blur);
            vh.AddVert(vertex);
        }
    }
}
