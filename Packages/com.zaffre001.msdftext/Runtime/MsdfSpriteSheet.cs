using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zaffre.UI
{
    /// <summary>
    /// Pictures that <see cref="MsdfText"/> draws inside its lines: &lt;sprite=coin&gt;, &lt;sprite=3&gt; or &lt;sprite name="coin" tint=1&gt;.
    /// The sprites all come from one texture, which the material of the font reads beside its atlas: texts with the same font and sheet stay one batch,
    /// with their pictures. A sprite is as tall as the font size (times <see cref="Scale"/>), with its middle a little above the baseline, where the
    /// middle of capital letters is. It keeps its own colors, or takes the color of the text with tint=1.
    /// </summary>
    [CreateAssetMenu(menuName = "MSDF Sprite Sheet", fileName = "Sprite Sheet", order = 1002)]
    public sealed class MsdfSpriteSheet : ScriptableObject
    {
        static readonly int SpriteTexId = Shader.PropertyToID("_MsdfSpriteTex");

        [Tooltip("Sprites of one texture. Their names, or their numbers from 0, pick them in the text.")]
        [SerializeField] Sprite[] sprites = Array.Empty<Sprite>();
        [Tooltip("Height of a sprite as a multiple of the font size.")]
        [SerializeField, Min(0.1f)] float scale = 1f;
        [Tooltip("Middle of a sprite above the baseline, as a multiple of the font size.")]
        [SerializeField] float middle = 0.35f;

        readonly Dictionary<Material, Material> _materials = new();

        public int Count => sprites.Length;
        public float Scale { get => scale; set => scale = Mathf.Max(0.1f, value); }
        public float Middle { get => middle; set => middle = value; }

        public Texture Texture => sprites.Length > 0 && sprites[0] != null ? sprites[0].texture : null;

        public IReadOnlyList<Sprite> Sprites => sprites;

        /// <summary>Sets the sprites. They must come from one texture.</summary>
        public void SetSprites(Sprite[] value)
        {
            sprites = value ?? Array.Empty<Sprite>();
            Refresh();
        }

        public int IndexOf(ReadOnlySpan<char> name)
        {
            for (var i = 0; i < sprites.Length; i++)
                if (sprites[i] != null && name.Equals(sprites[i].name.AsSpan(), StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        /// <summary>
        /// The sprite as a glyph: where it is at font size 1 and where it is in the texture. 2 is added to v, which tells the shader to read the sprite texture.
        /// </summary>
        internal bool TryGlyph(int index, out MsdfFont.Glyph glyph)
        {
            glyph = default;
            var sprite = index >= 0 && index < sprites.Length ? sprites[index] : null;
            if (sprite == null || sprite.texture != Texture)
                return false;
            var rect = sprite.textureRect;
            var texture = sprite.texture;
            var width = rect.height > 0f ? scale * rect.width / rect.height : 0f;
            glyph.Id = -1;
            glyph.Advance = width;
            glyph.Plane = new Rect(0f, middle - scale * 0.5f, width, scale);
            glyph.Uv = new Rect(rect.x / texture.width, 2f + rect.y / texture.height, rect.width / texture.width, rect.height / texture.height);
            return true;
        }

        /// <summary>A copy of the material of a font that reads this texture too. One for each font.</summary>
        internal Material MaterialFor(Material font)
        {
            if (font == null)
                return null;
            if (_materials.TryGetValue(font, out var material) && material != null)
                return material;
            material = new Material(font) { name = $"{font.name} + {name}", hideFlags = HideFlags.DontSave };
            material.SetTexture(SpriteTexId, Texture);
            // The shader only looks for pictures with this on
            material.EnableKeyword("MSDF_SPRITES");
            return _materials[font] = material;
        }

        void Refresh()
        {
            foreach (var material in _materials.Values)
                if (material != null)
                    material.SetTexture(SpriteTexId, Texture);
        }

        void OnValidate() => Refresh();

        void OnDestroy()
        {
            foreach (var material in _materials.Values)
                if (material != null)
                {
                    if (Application.isPlaying)
                        Destroy(material);
                    else
                        DestroyImmediate(material);
                }
            _materials.Clear();
        }
    }
}
