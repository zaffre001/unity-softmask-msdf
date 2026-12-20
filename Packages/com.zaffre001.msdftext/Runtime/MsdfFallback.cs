using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using Object = UnityEngine.Object;

namespace Zaffre.UI
{
    /// <summary>
    /// An atlas for characters that were not baked into an <see cref="MsdfFont"/>, made when they are first used. It looks in the fallback font of the
    /// font asset first, then in the fonts installed on the device (color emoji cannot become a distance field, so they do not appear).
    /// All fonts share the one atlas, which the shader gets as a global texture. So fallback characters split neither the material nor the batch,
    /// and soft masks cut them as well. When it is full it grows once. When it is full again it is emptied and refilled with what is on screen.
    /// </summary>
    public static class MsdfFallback
    {
        /// <summary>Added to the uv x of fallback glyphs as a marker (the same value as in Shaders/MsdfText.cginc).</summary>
        public const float UvOffset = 2f;
        /// <summary>Font size 1 in atlas texels.</summary>
        public const float EmSize = 52f;
        /// <summary>Thickness of underlines in atlas texels.</summary>
        internal const int StrokeSize = 4;
        /// <summary>Texels of distance field around every character. One less than the padding, because characters do not start on whole texels.</summary>
        internal const float Around = Padding - 1f;
        const int Range = 10, Padding = Range / 2, FirstSize = 1024, LastSize = 2048, ScratchSize = 512;

        static readonly int TexId = Shader.PropertyToID("_MsdfFallbackTex"), InfoId = Shader.PropertyToID("_MsdfFallbackInfo");

        /// <summary>Device fonts to try, in this order. Only the installed ones are used.</summary>
        static readonly string[] SystemFonts =
        {
            // iOS, macOS
            "Apple SD Gothic Neo", "Hiragino Sans", "PingFang SC", "Apple Symbols", "Arial Unicode MS", "Helvetica Neue", "Geeza Pro", "Thonburi", "Arial Hebrew",
            // Android
            "Noto Sans CJK KR", "Noto Sans KR", "Noto Sans CJK JP", "Noto Sans CJK SC", "Droid Sans Fallback", "Noto Sans Symbols", "Roboto",
            "Noto Naskh Arabic", "Noto Sans Thai", "Noto Sans Hebrew",
            // Windows
            "Malgun Gothic", "Yu Gothic", "Microsoft YaHei", "Segoe UI Symbol", "Segoe UI", "Leelawadee UI",
        };

        /// <summary>Glyphs made so far. Those from a device font have null as their font.</summary>
        static readonly Dictionary<(Font font, int unicode), MsdfFont.Glyph> Glyphs = new();
        /// <summary>Characters that a font does not have: not looked up again.</summary>
        static readonly HashSet<(Font font, int unicode)> Absent = new();
        static readonly Dictionary<Font, FontAsset> Sources = new();
        static readonly uint[] One = new uint[1];
        static List<FontAsset> _system;
        static Queue<string> _systemLeft;
        static Texture2D _atlas;
        static int _size = FirstSize, _shelfX, _shelfY, _shelfHeight, _clearedFrame = -1;
        static bool _dirty, _clearing, _warned;

        internal static int AtlasSize => _size;

        /// <summary>The atlas was emptied: text has to be laid out again.</summary>
        public static event Action Cleared;

        /// <summary>False if neither the fallback font nor any device font has the character (logged once per character).</summary>
        public static bool TryGlyph(Font font, int unicode, out MsdfFont.Glyph glyph)
        {
            if (font != null && Find(font, unicode, out glyph))
                return true;
            return Find(null, unicode, out glyph);
        }

        /// <summary>Is this a character that should have no picture?</summary>
        public static bool IsSpace(int unicode) => unicode < 0x10000 && char.IsWhiteSpace((char)unicode);

        /// <summary>
        /// A small square in the atlas that underlines are drawn from, so that they are in the same batch and can have outlines and glows.
        /// uv covers the square and the distance field around it. False if there is no room.
        /// </summary>
        internal static bool TryStroke(out Rect uv)
        {
            // No character has the number -1
            if (Glyphs.TryGetValue((null, -1), out var glyph))
            {
                uv = glyph.Uv;
                return true;
            }
            const int size = StrokeSize + Padding * 2;
            uv = default;
            if (!Place(size, size, out var x, out var y))
            {
                ClearLater();
                return false;
            }
            var to = _atlas.GetPixelData<byte>(0);
            for (var j = 0; j < size; j++)
            for (var i = 0; i < size; i++)
            {
                var p = new Vector2(Mathf.Abs(i + 0.5f - size * 0.5f) - StrokeSize * 0.5f, Mathf.Abs(j + 0.5f - size * 0.5f) - StrokeSize * 0.5f);
                var distance = Mathf.Min(Mathf.Max(p.x, p.y), 0f) + Vector2.Max(p, Vector2.zero).magnitude;
                to[(y + j) * _size + x + i] = (byte)Mathf.Clamp(Mathf.RoundToInt(127.5f - distance * 255f / Range), 0, 255);
            }
            _dirty = true;
            uv = new Rect(UvOffset + (x + 0.5f) / _size, (y + 0.5f) / _size, (size - 1f) / _size, (size - 1f) / _size);
            Glyphs[(null, -1)] = new MsdfFont.Glyph { Id = -1, Uv = uv };
            return true;
        }

        /// <summary>Uploads new glyphs to the GPU. Call it once, after a whole text is laid out.</summary>
        public static void Upload()
        {
            if (!_dirty)
                return;
            _dirty = false;
            _atlas.Apply(false);
        }

        static bool Find(Font font, int unicode, out MsdfFont.Glyph glyph)
        {
            if (Glyphs.TryGetValue((font, unicode), out glyph))
                return true;
            if (Absent.Contains((font, unicode)))
                return false;
            foreach (var source in font != null ? SourceOf(font) : SystemSources())
            {
                if (!TryCharacter(source, unicode, out var character))
                    continue;
                // The font has the character but an empty picture: try the next font
                if (character.glyph.glyphRect.width <= 0 && !IsSpace(unicode))
                    continue;
                // A character that found no room is not marked as absent: it is tried again after the atlas is emptied
                if (!Copy(source, character, unicode, out glyph))
                    return false;
                Glyphs[(font, unicode)] = glyph;
                return true;
            }
            Absent.Add((font, unicode));
            if (font == null)
                Debug.LogWarning($"[MsdfFallback] '{char.ConvertFromUtf32(unicode)}' (U+{unicode:X4}) is neither in the baked font nor in a fallback, so it shows as □.");
            return false;
        }

        // ── Fonts ───────────────────────────────────────────────────

        static IEnumerable<FontAsset> SourceOf(Font font)
        {
            if (!Sources.TryGetValue(font, out var source))
                Sources[font] = source = Keep(FontAsset.CreateFontAsset(font, (int)EmSize, Padding, GlyphRenderMode.SDFAA,
                    ScratchSize, ScratchSize, AtlasPopulationMode.Dynamic, false));
            if (source != null)
                yield return source;
        }

        /// <summary>A device font is opened only when the ones before it do not have the character.</summary>
        static IEnumerable<FontAsset> SystemSources()
        {
            if (_system == null)
            {
                _system = new List<FontAsset>();
                _systemLeft = new Queue<string>();
                var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
                foreach (var name in SystemFonts)
                    if (installed.Contains(name))
                        _systemLeft.Enqueue(name);
            }
            foreach (var source in _system)
                yield return source;
            while (_systemLeft.Count > 0)
            {
                var source = Keep(FontAsset.CreateFontAsset(_systemLeft.Dequeue(), "Regular", (int)EmSize));
                if (source == null)
                    continue;
                _system.Add(source);
                yield return source;
            }
        }

        static FontAsset Keep(FontAsset source)
        {
            if (source == null)
                return null;
            // One scratch texture per font: when it is full it is emptied and used again instead of adding another (TryCharacter)
            source.isMultiAtlasTexturesEnabled = false;
            source.hideFlags = source.material.hideFlags = source.atlasTexture.hideFlags = HideFlags.HideAndDontSave;
            return source;
        }

        static bool TryCharacter(FontAsset source, int unicode, out Character character)
        {
            One[0] = (uint)unicode;
            if (!source.characterLookupTable.TryGetValue(One[0], out character) && !source.TryAddCharacters(One) &&
                source.characterTable.Count > 0)
            {
                // Either the font does not have it or the scratch texture is full: empty it and try once more (earlier glyphs are already copied)
                source.ClearFontAssetData(false);
                source.TryAddCharacters(One);
            }
            return source.characterLookupTable.TryGetValue(One[0], out character) && character.glyph != null;
        }

        // ── Atlas ───────────────────────────────────────────────────

        /// <summary>Copies the distance field made by the font into the atlas. False if there is no room.</summary>
        static bool Copy(FontAsset source, Character character, int unicode, out MsdfFont.Glyph glyph)
        {
            var metrics = character.glyph.metrics;
            var rect = character.glyph.glyphRect;
            glyph = new MsdfFont.Glyph { Id = unicode, Advance = metrics.horizontalAdvance / EmSize };
            if (rect.width <= 0 || rect.height <= 0)
                return true;
            int w = rect.width + Padding * 2, h = rect.height + Padding * 2;
            if (!Place(w, h, out var x, out var y))
            {
                ClearLater();
                return false;
            }

            var from = source.atlasTexture.GetPixelData<byte>(0);
            var to = _atlas.GetPixelData<byte>(0);
            var stride = source.atlasTexture.width;
            // Fonts differ in the width of their distance field: convert to the width of this atlas
            var gain = 2f * (source.atlasPadding + 1) / Range;
            for (var j = 0; j < h; j++)
            for (var i = 0; i < w; i++)
                to[(y + j) * _size + x + i] = (byte)Mathf.Clamp(
                    Mathf.RoundToInt(127.5f + (from[(rect.y - Padding + j) * stride + rect.x - Padding + i] - 127.5f) * gain), 0, 255);
            _dirty = true;

            // The outer half texel of a cell is not used, so that texels of neighbors do not mix in
            const float inset = Padding - 0.5f;
            glyph.Plane = new Rect((metrics.horizontalBearingX - inset) / EmSize, (metrics.horizontalBearingY - metrics.height - inset) / EmSize,
                (metrics.width + inset * 2f) / EmSize, (metrics.height + inset * 2f) / EmSize);
            glyph.Uv = new Rect(UvOffset + (x + 0.5f) / _size, (y + 0.5f) / _size, (w - 1f) / _size, (h - 1f) / _size);
            return true;
        }

        static bool Place(int w, int h, out int x, out int y)
        {
            if (_atlas == null)
            {
                _atlas = new Texture2D(_size, _size, TextureFormat.R8, false, true)
                {
                    name = "MsdfFallback", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                Shader.SetGlobalTexture(TexId, _atlas);
                Shader.SetGlobalVector(InfoId, new Vector4(_size, _size, Range, 1f));
            }
            if (_shelfX + w > _size)
            {
                _shelfX = 0;
                _shelfY += _shelfHeight;
                _shelfHeight = 0;
            }
            x = _shelfX;
            y = _shelfY;
            if (y + h > _size)
                return false;
            _shelfX += w;
            _shelfHeight = Mathf.Max(_shelfHeight, h);
            return true;
        }

        /// <summary>It cannot be emptied while drawing (glyphs placed earlier would break), so that happens before the next canvas update.</summary>
        static void ClearLater()
        {
            if (_clearing)
                return;
            if (_clearedFrame >= 0 && Time.frameCount - _clearedFrame <= 1)
            {
                if (!_warned)
                    Debug.LogWarning("[MsdfFallback] One screen has more fallback characters than fit in the atlas, so some show as □. Bake the common ones into the font asset.");
                _warned = true;
                return;
            }
            _clearing = true;
            Canvas.preWillRenderCanvases += Clear;
        }

        static void Clear()
        {
            Canvas.preWillRenderCanvases -= Clear;
            _clearedFrame = Time.frameCount;
            _clearing = false;
            if (_size < LastSize)
            {
                _size = LastSize;
                _atlas.Reinitialize(_size, _size);
                Shader.SetGlobalVector(InfoId, new Vector4(_size, _size, Range, 1f));
            }
            _shelfX = _shelfY = _shelfHeight = 0;
            Glyphs.Clear();
            Cleared?.Invoke();
        }

#if UNITY_EDITOR
        /// <summary>After a script reload this class has forgotten its textures, but they still exist: destroy them first.</summary>
        [UnityEditor.InitializeOnLoadMethod]
        static void ReleaseOnReload() => UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += () =>
        {
            foreach (var source in Sources.Values)
                Release(source);
            _system?.ForEach(Release);
            Object.DestroyImmediate(_atlas);
        };

        static void Release(FontAsset source)
        {
            if (source == null)
                return;
            Object.DestroyImmediate(source.atlasTexture);
            Object.DestroyImmediate(source.material);
            Object.DestroyImmediate(source);
        }
#endif
    }
}
