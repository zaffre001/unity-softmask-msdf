using UnityEngine;
using UnityEngine.UI;

namespace Zaffre.UI
{
    /// <summary>
    /// A panel of liquid glass: the picture behind it bends at its edges, with a little color in the bends, a bright rim and a soft shadow.
    /// <list type="bullet">
    /// <item>It does not read the screen. It bends one picture, the <see cref="Background"/>, so it needs no extra pass and works the same in every
    /// render pipeline. For a background that moves, let a camera draw it into a render texture and show that in the RawImage.
    /// Other UI between the two is not seen through the glass.</item>
    /// <item>Panels in front of the same background share one material and batch. All settings are in the vertices.</item>
    /// <item>To cut what is inside the panel to the same shape, add a <see cref="SoftMask"/> with the same radius and Mask Self off.</item>
    /// </list>
    /// The color tints the glass (as much as <see cref="Tint"/> says), and its alpha fades the whole panel.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(CanvasRenderer)), AddComponentMenu("UI/Effects/Liquid Glass")]
    public sealed class LiquidGlass : MaskableGraphic
    {
        const AdditionalCanvasShaderChannels Channels =
            AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3;

        static Material _shared;

        [Tooltip("The picture behind the glass. It may also show the render texture of a camera.")]
        [SerializeField] RawImage background;
        [Tooltip("Corner radius (canvas pixels). Past half the shorter side it becomes a pill or a circle.")]
        [SerializeField, Min(0f)] float radius = 40f;
        [Tooltip("Width of the curved edge (canvas pixels).")]
        [SerializeField, Min(1f)] float bevel = 36f;
        [Tooltip("How far the picture is shifted at the border (canvas pixels).")]
        [SerializeField, Min(0f)] float refraction = 60f;
        [Tooltip("Blur of the picture (canvas pixels). Above about 8 the picture needs mipmaps to stay smooth.")]
        [SerializeField, Min(0f)] float blur = 2f;
        [Tooltip("How much the colors split in the bends.")]
        [SerializeField, Range(0f, 1f)] float dispersion = 0.4f;
        [Tooltip("Bright rim and shine.")]
        [SerializeField, Range(0f, 1f)] float highlight = 0.8f;
        [Tooltip("How much of the color of this component is mixed in.")]
        [SerializeField, Range(0f, 1f)] float tint = 0.08f;
        [SerializeField, Range(0f, 1f)] float shadow = 0.35f;

        /// <summary>Pixels of the panel to the uv of the background, as the mesh has it now.</summary>
        (Vector2 right, Vector2 up, Vector2 center) _shown;
        Texture _texture;

        public RawImage Background { get => background; set { background = value; SetAllDirty(); } }
        /// <summary>Corner radius. <see cref="SoftMask.Pill"/> makes a pill or a circle.</summary>
        public float Radius { get => radius; set { radius = Mathf.Max(0f, value); SetVerticesDirty(); } }
        /// <summary>Width of the curved edge.</summary>
        public float Bevel { get => bevel; set { bevel = Mathf.Max(1f, value); SetVerticesDirty(); } }
        /// <summary>How far the picture is shifted at the border.</summary>
        public float Refraction { get => refraction; set { refraction = Mathf.Max(0f, value); SetVerticesDirty(); } }
        public float Blur { get => blur; set { blur = Mathf.Max(0f, value); SetVerticesDirty(); } }
        /// <summary>How much the colors split in the bends, 0 to 1.</summary>
        public float Dispersion { get => dispersion; set { dispersion = Mathf.Clamp01(value); SetVerticesDirty(); } }
        /// <summary>Bright rim and shine, 0 to 1.</summary>
        public float Highlight { get => highlight; set { highlight = Mathf.Clamp01(value); SetVerticesDirty(); } }
        /// <summary>How much of the color of this component is mixed in, 0 to 1.</summary>
        public float Tint { get => tint; set { tint = Mathf.Clamp01(value); SetVerticesDirty(); } }
        public float Shadow { get => shadow; set { shadow = Mathf.Clamp01(value); SetVerticesDirty(); } }

        public override Texture mainTexture => background != null && background.texture != null ? background.texture : s_WhiteTexture;

        public override Material defaultMaterial
        {
            get
            {
                if (_shared != null)
                    return _shared;
                var shader = Resources.Load<Shader>("ZaffreLiquidGlass");
                if (shader == null)
                {
                    Debug.LogError("[LiquidGlass] The shader Zaffre/UI/LiquidGlass is missing.");
                    return base.defaultMaterial;
                }
                return _shared = new Material(shader) { name = "Liquid Glass", hideFlags = HideFlags.HideAndDontSave };
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Canvas.preWillRenderCanvases += Follow;
        }

        protected override void OnDisable()
        {
            Canvas.preWillRenderCanvases -= Follow;
            base.OnDisable();
        }

        /// <summary>Notices when the panel or its background has moved, the background shows another texture, or the panel is on another canvas.</summary>
        void Follow()
        {
            if (canvas != null && (canvas.additionalShaderChannels & Channels) != Channels)
                canvas.additionalShaderChannels |= Channels;
            if (Mapping() != _shown)
                SetVerticesDirty();
            if (_texture != mainTexture)
                SetMaterialDirty();
        }

        protected override void UpdateMaterial()
        {
            base.UpdateMaterial();
            _texture = mainTexture;
        }

        (Vector2 right, Vector2 up, Vector2 center) Mapping()
        {
            if (background == null)
                return default;
            var source = background.rectTransform;
            var area = source.rect;
            if (area.width <= 0f || area.height <= 0f)
                return default;
            var toSource = source.worldToLocalMatrix * rectTransform.localToWorldMatrix;
            var uv = background.uvRect;
            var scale = new Vector2(uv.width / area.width, uv.height / area.height);
            Vector2 center = toSource.MultiplyPoint3x4(rectTransform.rect.center);
            return (Vector2.Scale(toSource.MultiplyVector(Vector3.right), scale), Vector2.Scale(toSource.MultiplyVector(Vector3.up), scale),
                uv.position + Vector2.Scale(center - area.min, scale));
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            _shown = Mapping();
            var rect = rectTransform.rect;
            var half = rect.size * 0.5f;
            var limit = Mathf.Min(half.x, half.y);
            if (limit <= 0f)
                return;
            var edge = Mathf.Min(bevel, limit);
            // Room for the shadow (as far as the shader draws it), or for the smooth edge
            var room = shadow > 0f ? edge * 2f : 1f;
            static float Pack(float whole, float part) => Mathf.Round(whole * 255f) + Mathf.Clamp01(part) * 0.99f;

            var vertex = UIVertex.simpleVert;
            vertex.color = color;
            vertex.uv1 = new Vector4(Mathf.Min(radius, limit), edge, refraction, blur);
            vertex.uv2 = new Vector4(_shown.right.x, _shown.right.y, _shown.up.x, _shown.up.y);
            float look = Pack(dispersion, highlight), light = Pack(shadow, background != null ? tint : 1f);
            for (var i = 0; i < 4; i++)
            {
                var p = new Vector2((i >> 1) * 2f - 1f, ((i + 1) >> 1 & 1) * 2f - 1f) * (half + new Vector2(room, room));
                var uv = _shown.center + p.x * _shown.right + p.y * _shown.up;
                vertex.position = rect.center + p;
                vertex.uv0 = new Vector4(p.x, p.y, half.x, half.y);
                vertex.uv3 = new Vector4(uv.x, uv.y, look, light);
                vh.AddVert(vertex);
            }
            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(2, 3, 0);
        }
    }
}
