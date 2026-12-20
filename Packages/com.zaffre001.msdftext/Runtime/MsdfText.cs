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

    /// <summary>A light that moves over the text and glows around it. With a glow width of 0 it only fills the text.</summary>
    public enum MsdfEffect
    {
        None,
        /// <summary>Northern lights: green, blue and violet bands that drift slowly, with a glow of uneven height.</summary>
        Aurora,
        /// <summary>A projection: scan lines, shifting colors, bright edges and a slight flicker.</summary>
        Hologram,
    }

    /// <summary>
    /// UI text drawn from a baked distance field font (<see cref="MsdfFont"/>). At any size or tilt its edge is one screen pixel wide
    /// and corners stay sharp. Draws outlines, shadows and glows too, and knows rich text and kerning.
    /// <list type="bullet">
    /// <item>Colors, outline, shadow, effect and rich text are all in the vertices. Texts with the same font share one material and one batch, however they are styled.</item>
    /// <item>The same holds under a SoftMask (com.zaffre001.softmask): one material per mask. The shader takes soft masks directly when that package is installed,
    /// so there is nothing to set up. Mask (stencil) and RectMask2D work too.</item>
    /// <item>Characters that were not baked are made at run time by <see cref="MsdfFallback"/>, in the same material and batch.</item>
    /// <item>Lines break at spaces. Only a word longer than the line breaks between characters. With <see cref="LineBreak"/> set to Character,
    /// Korean, Chinese and Japanese also break inside words.</item>
    /// <item>Rich text: &lt;b&gt;, &lt;i&gt;, &lt;u&gt;, &lt;s&gt;, &lt;color=#ff8000&gt;, &lt;alpha=#80&gt;, &lt;size=150%&gt;, &lt;br&gt; and &lt;noparse&gt;.
    /// Bold and italic are made from the one baked font: the letters grow or lean.</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    [AddComponentMenu("UI/Msdf Text")]
    public sealed class MsdfText : MaskableGraphic, ILayoutElement
    {
        struct Placed
        {
            public MsdfFont.Glyph Glyph;
            public MsdfStyle Style;
            /// <summary>From the left end of the line to the origin of the glyph, and from there to the next one.</summary>
            public float X, Advance;
        }

        struct Line
        {
            public int Start, End;
            /// <summary>Baseline is the distance down from the top of the text.</summary>
            public float Width, Size, Baseline;
        }

        /// <summary>Bold: how far the edge moves out, at font size 1.</summary>
        const float BoldGrow = 0.022f;
        /// <summary>Italic: how far the top leans over, for each unit of height (about 12 degrees).</summary>
        const float Slant = 0.21f;
        /// <summary>Middle of the line from the baseline, at font size 1.</summary>
        const float UnderlineAt = -0.13f, StrikeAt = 0.3f;
        /// <summary>Width of the bright edge of a hologram, at font size 1.</summary>
        const float RimWidth = 0.04f;
        /// <summary>How far a hologram moves red and blue aside, in texels (HOLOGRAM_ASIDE in MsdfText.cginc).</summary>
        const float Aside = 0.625f;
        /// <summary>Seconds after which the effects repeat (EFFECT_PERIOD in MsdfEffects.cginc).</summary>
        public const float EffectPeriod = 8f;
        static readonly int EffectTimeId = Shader.PropertyToID("_MsdfEffectTime");
        static float? _effectTime;

        static readonly List<Placed> Glyphs = new();
        static readonly List<Line> Lines = new();

        [SerializeField] MsdfFont font;
        [SerializeField, TextArea(2, 8)] string text = "";
        [Tooltip("Read tags: <b> <i> <u> <s> <color=#ff8000> <alpha=#80> <size=150%> <br> <noparse>.")]
        [SerializeField] bool richText = true;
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
        [Tooltip("Move pairs such as AV closer together, as the font says.")]
        [SerializeField] bool kerning = true;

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

        [Header("Effect")]
        [Tooltip("A moving light on the text. It tints the color of the text, so it shows best on white.")]
        [SerializeField] MsdfEffect effect;
        [Tooltip("Width of the glow (canvas pixels). 0 fills only the inside of the text, in stronger colors. Reaches at most half the distance range chosen when the font was baked.")]
        [SerializeField, Min(0f)] float glowWidth = 24f;
        [SerializeField, Range(0f, 1f)] float glowStrength = 1f;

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

        public bool RichText { get => richText; set { richText = value; Changed(); } }
        public float FontSize { get => fontSize; set { fontSize = Mathf.Max(1f, value); Changed(); } }
        public TextAnchor Alignment { get => alignment; set { alignment = value; SetVerticesDirty(); } }
        public bool Wrap { get => wrap; set { wrap = value; Changed(); } }
        public MsdfLineBreak LineBreak { get => lineBreak; set { lineBreak = value; Changed(); } }
        public float LineSpacing { get => lineSpacing; set { lineSpacing = value; Changed(); } }
        public float LetterSpacing { get => letterSpacing; set { letterSpacing = value; Changed(); } }
        public bool Kerning { get => kerning; set { kerning = value; Changed(); } }
        public float OutlineWidth { get => outlineWidth; set { outlineWidth = Mathf.Max(0f, value); SetVerticesDirty(); } }
        public Color OutlineColor { get => outlineColor; set { outlineColor = value; SetVerticesDirty(); } }

        public bool Shadow { get => shadow; set { shadow = value; SetVerticesDirty(); } }
        public Color ShadowColor { get => shadowColor; set { shadowColor = value; SetVerticesDirty(); } }
        /// <summary>Shadow offset (canvas pixels, y up).</summary>
        public Vector2 ShadowOffset { get => shadowOffset; set { shadowOffset = value; SetVerticesDirty(); } }
        /// <summary>Width of the shadow blur (canvas pixels).</summary>
        public float ShadowBlur { get => shadowBlur; set { shadowBlur = Mathf.Max(0f, value); SetVerticesDirty(); } }

        public MsdfEffect Effect { get => effect; set { effect = value; SetVerticesDirty(); } }
        /// <summary>Width of the glow around a text with an effect (canvas pixels). 0 fills only the inside of the text.</summary>
        public float GlowWidth { get => glowWidth; set { glowWidth = Mathf.Max(0f, value); SetVerticesDirty(); } }
        public float GlowStrength { get => glowStrength; set { glowStrength = Mathf.Clamp01(value); SetVerticesDirty(); } }

        /// <summary>
        /// The time that the effects of all texts show, in seconds. null (default) is the time of the game, which stands still while Time.timeScale is 0.
        /// Set it every frame (to Time.unscaledTime for example) to keep them moving, or once to hold one moment.
        /// </summary>
        public static float? EffectTime
        {
            get => _effectTime;
            set
            {
                _effectTime = value;
                Shader.SetGlobalVector(EffectTimeId, value is { } time ? new Vector4(Mathf.Repeat(time, EffectPeriod), 1f) : Vector4.zero);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetTime() => EffectTime = null;

        /// <summary>The widest outline or glow that this font can draw at this size (canvas pixels).</summary>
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
            float x = 0f, width = 0f;
            int lineStart = 0, wordStart = 0;
            float wordX = 0f, widthBeforeWord = 0f;
            var afterSpace = false;
            var style = MsdfTags.Begin(fontSize);
            // The character before this one: for line breaks without spaces, for kerning with them
            int before = 0, neighbor = 0;
            var neighborSize = 0f;
            for (var i = 0; i < text.Length; i++)
            {
                int c = text[i];
                if (richText && c == '<' && MsdfTags.TryRead(text, i, fontSize, ref style, out var tagEnd, out var br))
                {
                    i = tagEnd;
                    if (!br)
                        continue;
                    c = '\n';
                }
                else if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    c = char.ConvertToUtf32(text[i], text[++i]);
                // Characters without width (carriage return, joiners, variation selectors)
                if (c is '\r' or (>= 0x200B and <= 0x200F) or (>= 0xFE00 and <= 0xFE0F) or 0xFEFF)
                    continue;
                if (c == '\n')
                {
                    Lines.Add(new Line { Start = lineStart, End = Glyphs.Count, Width = width, Size = style.Size });
                    lineStart = wordStart = Glyphs.Count;
                    x = width = 0f;
                    afterSpace = false;
                    before = neighbor = 0;
                    continue;
                }
                var size = style.Size;
                if (kerning && neighbor != 0 && neighborSize == size)
                    x += font.Kerning(neighbor, c) * size;
                neighbor = c;
                neighborSize = size;
                var spacing = letterSpacing * size;
                if (c is ' ' or '\t' or 0x3000)
                {
                    font.TryGlyph(c == '\t' ? ' ' : c, out var space);
                    x += space.Advance * size * (c == '\t' ? 4f : 1f) + spacing;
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
                var advance = (glyph.Advance + (style.Bold ? BoldGrow * 2f : 0f)) * size;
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
                Glyphs.Add(new Placed { Glyph = glyph, Style = style, X = x, Advance = advance });
                width = x + advance;
                x = width + spacing;
            }
            Lines.Add(new Line { Start = lineStart, End = Glyphs.Count, Width = width, Size = style.Size });
            PlaceLines();
            MsdfFallback.Upload();
        }

        /// <summary>Sets the baseline of each line. A line is as high as its largest character asks for.</summary>
        void PlaceLines()
        {
            float y = 0f, above = 0f, gap = font.LineHeight - font.Ascender + font.Descender;
            for (var i = 0; i < Lines.Count; i++)
            {
                var line = Lines[i];
                if (line.End > line.Start)
                    line.Size = 0f;
                for (var k = line.Start; k < line.End; k++)
                    line.Size = Mathf.Max(line.Size, Glyphs[k].Style.Size);
                y += i == 0 ? font.Ascender * line.Size : ((font.Ascender + gap) * line.Size - font.Descender * above) * lineSpacing;
                line.Baseline = y;
                above = line.Size;
                Lines[i] = line;
            }
        }

        float BlockHeight => font == null || Lines.Count == 0 ? 0f : Lines[^1].Baseline - font.Descender * Lines[^1].Size;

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
            if (HasGlow)
                AddLayer(vh, Vector2.zero, new Color(1f, 1f, 1f, glowStrength * color.a), 0f, glowWidth, effect);
            if (shadow && shadowColor.a > 0f)
                AddLayer(vh, shadowOffset, Fade(shadowColor), outlineWidth, shadowBlur);
            if (outlineWidth > 0f && outlineColor.a > 0f)
                AddLayer(vh, Vector2.zero, Fade(outlineColor), outlineWidth, 0f);
            AddLayer(vh, Vector2.zero, color, 0f, 0f, effect, true);
            // The cell that lines are drawn from may be new
            MsdfFallback.Upload();
        }

        bool HasGlow => effect != MsdfEffect.None && glowWidth > 0f && glowStrength > 0f;

        /// <summary>What the shader needs to know of a face with an effect (w of TEXCOORD0), at font size 1.</summary>
        float FaceWidth => effect == MsdfEffect.Hologram ? -RimWidth : effect == MsdfEffect.Aurora && !HasGlow ? -1f : 0f;

        /// <summary>Outline and shadow keep their own color and take only the alpha of this component.</summary>
        Color Fade(Color c) => new(c.r, c.g, c.b, c.a * color.a);

        /// <summary>
        /// One quad per character, and the lines under and through them. grow is how far it goes out from the edge of the character, blur the width
        /// of the blur (both in canvas pixels). Only the face takes the colors of the tags. The others take only their alpha.
        /// </summary>
        void AddLayer(VertexHelper vh, Vector2 offset, Color tint, float grow, float blur, MsdfEffect light = MsdfEffect.None, bool face = false)
        {
            var rect = rectTransform.rect;
            float ax = (int)alignment % 3 * 0.5f, ay = (int)alignment / 3 * 0.5f;
            var top = Mathf.Lerp(rect.yMax, rect.yMin + BlockHeight, ay) + offset.y;
            // The shader reads the effect from u, in steps of 4
            var mark = (int)light * 4f;
            // How far the layer is seen outside the characters. A shadow has half of its blur inside
            var reach = grow + (light == MsdfEffect.None ? blur * 0.5f : blur);
            var aside = face && light == MsdfEffect.Hologram ? Aside : 0f;
            foreach (var line in Lines)
            {
                var left = Mathf.Lerp(rect.xMin, rect.xMax - line.Width, ax) + offset.x;
                var baseline = top - line.Baseline;
                for (var i = line.Start; i < line.End; i++)
                {
                    var placed = Glyphs[i];
                    var style = placed.Style;
                    var g = placed.Glyph;
                    if (g.Plane.width <= 0f)
                        continue;
                    var size = style.Size;
                    var bold = style.Bold ? BoldGrow * size : 0f;
                    float x = left + placed.X + bold, lean = style.Italic ? Slant * size : 0f;
                    // The shader wants texels of the atlas that the character is in
                    var em = g.IsFallback ? MsdfFallback.EmSize : font.EmSize;
                    var texels = em / size;
                    // Pixels that stay empty cost as much as the others, so the quad ends where the layer does
                    var spare = Spare((g.IsFallback ? MsdfFallback.Around : font.Range * 0.5f) - aside, reach + bold, size, texels);
                    Rect plane = g.Plane, uv = g.Uv;
                    float cut = spare / em, w = plane.width, h = plane.height, cutU = cut / w * uv.width, cutV = cut / h * uv.height;
                    float x0 = plane.x + cut, x1 = plane.x + w - cut, y0 = plane.y + cut, y1 = plane.y + h - cut;
                    Quad(vh, new Vector2(x + x0 * size, baseline + y0 * size), new Vector2(x + x1 * size, baseline + y1 * size), y0 * lean, y1 * lean,
                        new Rect(uv.x + mark + cutU, uv.y + cutV, uv.width - 2f * cutU, uv.height - 2f * cutV),
                        (grow + bold) * texels, (face ? FaceWidth * size : blur) * texels, Tint(tint, style, face));
                }
                for (var i = line.Start; i < line.End;)
                    i = AddStroke(vh, line, i, left, baseline, true, tint, grow, blur, mark, face);
                for (var i = line.Start; i < line.End;)
                    i = AddStroke(vh, line, i, left, baseline, false, tint, grow, blur, mark, face);
            }
        }

        /// <summary>
        /// Texels at the border of a character that a layer does not need. around is how many there are, and reach how far the layer goes out (canvas pixels).
        /// What is left has room for a smooth edge, also when the text is scaled down: to half its size, or to 16 px for larger text.
        /// </summary>
        static float Spare(float around, float reach, float size, float texels) => Mathf.Max(0f, around - (reach + Mathf.Max(1f, size / 32f)) * texels);

        static Color32 Tint(Color tint, in MsdfStyle style, bool face)
        {
            if (!style.HasColor)
                tint.a *= style.Alpha;
            else if (face)
                tint = new Color(style.Color.r / 255f, style.Color.g / 255f, style.Color.b / 255f, style.Color.a / 255f * style.Alpha * tint.a);
            else
                tint.a *= style.Color.a / 255f * style.Alpha;
            return tint;
        }

        /// <summary>Draws the line under (or through) the characters from i on, as long as they are in the same part and color. Returns the next one to look at.</summary>
        int AddStroke(VertexHelper vh, in Line line, int i, float left, float baseline, bool under, Color tint, float grow, float blur, float mark, bool face)
        {
            static int Part(in MsdfStyle style, bool under) => under ? style.Underline : style.Strike;

            var first = Glyphs[i];
            var part = Part(first.Style, under);
            var end = i + 1;
            if (part == 0)
                return end;
            // The thickness comes from the largest character of the part on this line
            var size = first.Style.Size;
            for (var k = i - 1; k >= line.Start && Part(Glyphs[k].Style, under) == part; k--)
                size = Mathf.Max(size, Glyphs[k].Style.Size);
            for (var k = i + 1; k < line.End && Part(Glyphs[k].Style, under) == part; k++)
                size = Mathf.Max(size, Glyphs[k].Style.Size);
            Color32 color = Tint(tint, first.Style, face);
            while (end < line.End && Part(Glyphs[end].Style, under) == part && Same(Tint(tint, Glyphs[end].Style, face), color))
                end++;
            if (!MsdfFallback.TryStroke(out var uv))
                return end;

            // Where the color changes inside a part, the line goes on up to the next character
            var last = Glyphs[end - 1];
            var joined = end < line.End && Part(Glyphs[end].Style, under) == part;
            float x0 = left + first.X, x1 = left + (joined ? Glyphs[end].X : last.X + last.Advance);
            var texel = size / MsdfFallback.EmSize;
            float y = baseline + (under ? UnderlineAt : StrikeAt) * size, half = uv.height * 0.5f * MsdfFallback.AtlasSize * texel;
            float cap = Mathf.Min(MsdfFallback.StrokeSize * 0.5f * texel, (x1 - x0) * 0.5f), outside = half - MsdfFallback.StrokeSize * 0.5f * texel;
            float u0 = uv.xMin + mark, u1 = uv.xMax + mark, middle = uv.center.x + mark, tg = grow / texel;
            // Half the bright edge of the letters, as lines are thin
            var tb = (face ? FaceWidth * 0.5f * size : blur) / texel;
            // Both ends, and between them the middle of the cell stretched
            Quad(vh, new Vector2(x0 - outside, y - half), new Vector2(x0 + cap, y + half), 0f, 0f, Rect.MinMaxRect(u0, uv.yMin, middle, uv.yMax), tg, tb, color);
            Quad(vh, new Vector2(x0 + cap, y - half), new Vector2(x1 - cap, y + half), 0f, 0f, Rect.MinMaxRect(middle, uv.yMin, middle, uv.yMax), tg, tb, color);
            Quad(vh, new Vector2(x1 - cap, y - half), new Vector2(x1 + outside, y + half), 0f, 0f, Rect.MinMaxRect(middle, uv.yMin, u1, uv.yMax), tg, tb, color);
            return end;
        }

        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        /// <summary>leanBottom and leanTop move the bottom and top edge to the right.</summary>
        static void Quad(VertexHelper vh, Vector2 min, Vector2 max, float leanBottom, float leanTop, Rect uv, float grow, float blur, Color32 color)
        {
            var vertex = UIVertex.simpleVert;
            vertex.color = color;
            var n = vh.currentVertCount;
            Corner(vh, ref vertex, min.x + leanBottom, min.y, uv.xMin, uv.yMin, grow, blur);
            Corner(vh, ref vertex, min.x + leanTop, max.y, uv.xMin, uv.yMax, grow, blur);
            Corner(vh, ref vertex, max.x + leanTop, max.y, uv.xMax, uv.yMax, grow, blur);
            Corner(vh, ref vertex, max.x + leanBottom, min.y, uv.xMax, uv.yMin, grow, blur);
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n + 2, n + 3, n);
        }

        static void Corner(VertexHelper vh, ref UIVertex vertex, float x, float y, float u, float v, float grow, float blur)
        {
            vertex.position = new Vector3(x, y);
            vertex.uv0 = new Vector4(u, v, grow, blur);
            vh.AddVert(vertex);
        }
    }
}
