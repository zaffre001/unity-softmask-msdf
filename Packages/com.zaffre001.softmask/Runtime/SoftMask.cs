using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Zaffre.UI
{
    /// <summary>
    /// Soft mask: cuts the UI under this RectTransform (and, by default, the graphic on this object) to a shape with smooth edges.
    /// <list type="bullet">
    /// <item>Shape: a rounded rectangle (one radius per corner), an ellipse, or none. It is a formula, not a picture, so however it is
    /// scaled, rotated or tilted
    /// the edge stays one screen pixel wide. No render texture is used.</item>
    /// <item>Edge blur: fades in over that width, from the border inwards.</item>
    /// <item>Texture mask: multiplies the shape by one channel of a picture (a sprite in an atlas works too). Outside the picture nothing is left.
    /// With a blur, the picture is blurred once into a small render texture, and again only when it changes (the blur spreads past the picture).</item>
    /// <item>Invert: keeps only what is outside the shape (punches a hole). Clicks also land only on what is left.</item>
    /// </list>
    /// Masks nest two deep (the innermost two count). Up to <see cref="SoftMaskSlots.Usable"/> masks can be on at once (slot 0 means "no mask").
    /// Every object under a mask gets a hidden <see cref="SoftMaskable"/> by itself (it is never saved in the scene).
    /// Graphics with the default UI material (UI/Default) are cut: Image, RawImage, Text and your own Graphic classes.
    /// Any other UI shader is cut too once it includes Shaders/SoftMask.cginc.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UI/Effects/Soft Mask")]
    public sealed class SoftMask : UIBehaviour, ICanvasRaycastFilter
    {
        public enum MaskShape { None, Rectangle, Ellipse }
        public enum MaskChannel { Alpha, Red, Green, Blue }

        /// <summary>A radius this large shrinks to half the shorter side: a pill, or a circle.</summary>
        public const float Pill = 1e5f;

        /// <summary>Gaussian standard deviation per unit of texture blur. The mask goes from 10% to 90% over about the blur width.</summary>
        const float SigmaPerBlur = 0.4f;
        /// <summary>For a blur smaller than this (standard deviation in source texels) the picture is used as it is.</summary>
        const float MinSigma = 0.35f;
        /// <summary>The picture is halved until the standard deviation is about this many texels (matches the number of samples in the shader).</summary>
        const float BakeSigma = 3f;
        const int MaxBakeSize = 2048;
        const float RaycastThreshold = 0.5f;

        [Tooltip("Shape of the mask. With None only the texture cuts.")]
        [SerializeField] MaskShape shape = MaskShape.Rectangle;
        [Tooltip("Corner radius (canvas pixels). Past half the shorter side it becomes a pill or a circle.")]
        [SerializeField, Min(0f)] float radius = 24f;
        [Tooltip("Give every corner its own radius.")]
        [SerializeField] bool perCorner;
        [Tooltip("Radius per corner: x top left, y top right, z bottom right, w bottom left (the order of CSS border-radius).")]
        [SerializeField] Vector4 cornerRadii = new(24f, 24f, 24f, 24f);
        [Tooltip("Moves the shape inwards by this much on every side. Negative values make it larger.")]
        [SerializeField] float inset;
        [Tooltip("Width of the edge blur (canvas pixels). Fades in from the border inwards.")]
        [SerializeField, Min(0f)] float edgeBlur;

        [Tooltip("Texture mask. Stretched to the rectangle of the mask.")]
        [SerializeField] Texture texture;
        [Tooltip("Sprite mask (may be in an atlas). Used instead of the texture when set.")]
        [SerializeField] Sprite sprite;
        [Tooltip("Which part of the picture fills the rectangle of the mask (0 to 1). Outside the picture nothing is left.")]
        [SerializeField] Rect uvRect = new(0f, 0f, 1f, 1f);
        [Tooltip("Channel of the picture to read.")]
        [SerializeField] MaskChannel channel = MaskChannel.Alpha;
        [Tooltip("Texture blur (canvas pixels). The edge is blurred over about this width.")]
        [SerializeField, Min(0f)] float textureBlur;

        [Tooltip("Keep only what is outside the shape (punch a hole).")]
        [SerializeField] bool invert;
        [Tooltip("Also cut the graphic on this object, such as the background of a panel.")]
        [SerializeField] bool maskSelf = true;
        [Tooltip("Parts that are cut away take no clicks.")]
        [SerializeField] bool raycastFilter = true;

        int _slot = -1;
        Canvas _root;
        Texture _shown;
        RenderTexture _blurred;
        BakeKey _baked;
        // In the picture that is shown: where the mask picture is (uv), what it covers (0 outside), and the channel to read
        Rect _region, _bakedRegion;
        Vector4 _clamp, _channel;

        static Material _blurMaterial;
        static readonly int SrcRectId = Shader.PropertyToID("_SrcRect"), BoundsId = Shader.PropertyToID("_Bounds"),
            ChannelId = Shader.PropertyToID("_Channel"),
            DirId = Shader.PropertyToID("_Dir"), SigmaId = Shader.PropertyToID("_Sigma");

        public MaskShape Shape { get => shape; set => shape = value; }

        /// <summary>The same radius for all four corners. Setting it turns the separate radii off.</summary>
        public float Radius
        {
            get => radius;
            set
            {
                radius = Mathf.Max(0f, value);
                perCorner = false;
            }
        }

        /// <summary>Radius per corner: x top left, y top right, z bottom right, w bottom left. Setting it turns separate radii on.</summary>
        public Vector4 CornerRadii
        {
            get => perCorner ? cornerRadii : new Vector4(radius, radius, radius, radius);
            set
            {
                cornerRadii = Vector4.Max(value, Vector4.zero);
                perCorner = true;
            }
        }

        public float Inset { get => inset; set => inset = value; }
        public float EdgeBlur { get => edgeBlur; set => edgeBlur = Mathf.Max(0f, value); }
        public Texture Texture { get => texture; set => texture = value; }
        public Sprite Sprite { get => sprite; set => sprite = value; }
        public Rect UvRect { get => uvRect; set => uvRect = value; }
        public MaskChannel Channel { get => channel; set => channel = value; }
        public float TextureBlur { get => textureBlur; set => textureBlur = Mathf.Max(0f, value); }
        public bool Invert { get => invert; set => invert = value; }
        public bool RaycastFilter { get => raycastFilter; set => raycastFilter = value; }

        public bool MaskSelf
        {
            get => maskSelf;
            set
            {
                if (maskSelf == value)
                    return;
                maskSelf = value;
                RefreshMaskables();
            }
        }

        /// <summary>Is it masking now? With too many masks on, one that found no free slot stays off.</summary>
        public bool IsMasking => _slot >= 0;

        internal int Slot => _slot;
        internal Texture ShownTexture => _shown;

        RectTransform Rt => (RectTransform)transform;

        Canvas RootCanvas
        {
            get
            {
                if (_root == null)
                {
                    var canvas = GetComponentInParent<Canvas>();
                    _root = canvas != null ? canvas.rootCanvas : null;
                }
                return _root;
            }
        }

        /// <summary>
        /// Reads the mask picture again. Call it when the picture is a render texture whose content has changed
        /// (a new picture, sprite, area, channel, blur or size is noticed by itself).
        /// </summary>
        public void RefreshTexture()
        {
            _baked = default;
            SyncTexture();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _root = null;
            _slot = SoftMaskSlots.Acquire(this);
            if (_slot < 0)
            {
                Debug.LogWarning($"[SoftMask] More than {SoftMaskSlots.Usable} soft masks are on, so '{name}' does not mask.", this);
                return;
            }
            SyncTexture();
            SyncParams();
            SoftMaskable.Spread(transform);
            RefreshMaskables();
        }

        protected override void OnDisable()
        {
            if (_slot >= 0)
            {
                SoftMaskSlots.Release(_slot);
                _slot = -1;
            }
            RefreshMaskables();
            ReleaseBlur();
            _shown = null;
            base.OnDisable();
        }

        protected override void OnTransformParentChanged()
        {
            base.OnTransformParentChanged();
            _root = null;
        }

        protected override void OnCanvasHierarchyChanged()
        {
            base.OnCanvasHierarchyChanged();
            _root = null;
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            radius = Mathf.Max(0f, radius);
            cornerRadii = Vector4.Max(cornerRadii, Vector4.zero);
            if (_slot >= 0)
                RefreshMaskables();
        }
#endif

        /// <summary>
        /// How much is left at a point in the local space of this RectTransform, 0 to 1. The same formula as the shader,
        /// without the one-pixel edge and the texture blur. The texture counts only if it is a readable Texture2D.
        /// </summary>
        public float AlphaAt(Vector2 local)
        {
            var r = Rt.rect;
            var a = 1f;
            if (shape != MaskShape.None)
            {
                var (center, half, radii) = ShapeOf(r);
                var p = local - center;
                var d = shape == MaskShape.Ellipse ? Ellipse(p, half) : RoundBox(p, half, radii);
                a = edgeBlur > 0f ? Mathf.Clamp01(-d / edgeBlur) : d <= 0f ? 1f : 0f;
                a = a * a * (3f - 2f * a);
            }

            var source = sprite != null ? sprite.texture : texture;
            if (source is Texture2D readable && readable.isReadable && r.width > 0f && r.height > 0f)
            {
                var region = SourceRegion(source);
                var n = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
                var uv = new Vector2(uvRect.x + n.x * uvRect.width, uvRect.y + n.y * uvRect.height);
                if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f)
                    a = 0f;
                else
                    a *= Vector4.Dot(readable.GetPixelBilinear(region.x + uv.x * region.width, region.y + uv.y * region.height),
                        ChannelVector(channel));
            }
            return invert ? 1f - a : a;
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!raycastFilter || _slot < 0)
                return true;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Rt, screenPoint, eventCamera, out var local))
                return true;
            return AlphaAt(local) >= RaycastThreshold;
        }

        /// <summary>Writes position, size and shape to the shader arrays. SoftMaskSlots calls it before every render.</summary>
        internal void SyncParams()
        {
            var root = RootCanvas;
            if (_slot < 0 || root == null)
                return;
            var rt = Rt;
            var r = rt.rect;
            var (center, half, radii) = ShapeOf(r);
            var toMask = rt.worldToLocalMatrix * root.transform.localToWorldMatrix;

            // Mask space to the uv of the shown picture. The picture fills the whole rectangle, whatever the inset is
            Vector4 st = Vector4.zero;
            if (_shown != null && r.width > 1e-4f && r.height > 1e-4f)
            {
                var ax = uvRect.width * _region.width / r.width;
                var ay = uvRect.height * _region.height / r.height;
                st = new Vector4(ax, ay,
                    _region.x + uvRect.x * _region.width - r.xMin * ax,
                    _region.y + uvRect.y * _region.height - r.yMin * ay);
            }

            var prm = new Vector4(edgeBlur, (float)shape, invert ? 1f : 0f, _shown != null ? 1f : 0f);
            SoftMaskSlots.Write(_slot, toMask, new Vector4(center.x, center.y, half.x, half.y), radii, prm, st, _clamp, _channel);
        }

        /// <summary>Picks the picture to show (the original or a blurred copy) again if anything about it changed.</summary>
        internal void SyncTexture()
        {
            if (_slot < 0)
                return;
            Texture shown = null;
            var source = sprite != null ? sprite.texture : texture;
            if (source != null && source.width > 0 && source.height > 0)
            {
                var region = SourceRegion(source);
                var size = Rt.rect.size;
                // How many source texels one canvas pixel covers
                var perUnit = new Vector2(
                    size.x > 1e-3f ? Mathf.Abs(uvRect.width) * region.width * source.width / size.x : 0f,
                    size.y > 1e-3f ? Mathf.Abs(uvRect.height) * region.height * source.height / size.y : 0f);
                var sigma = perUnit * (textureBlur * SigmaPerBlur);
                if (Mathf.Max(sigma.x, sigma.y) < MinSigma)
                {
                    ReleaseBlur();
                    shown = source;
                    _region = region;
                    _clamp = new Vector4(region.xMin, region.yMin, region.xMax, region.yMax);
                    _channel = ChannelVector(channel);
                }
                else
                {
                    var key = new BakeKey(source, region, channel, sigma);
                    if (_blurred == null || !_blurred.IsCreated() || !key.Matches(_baked))
                    {
                        Bake(source, region, sigma);
                        _baked = key;
                    }
                    shown = _blurred;
                    // The blurred picture has room around it for the blur to spread. The mask picture sits inside that
                    _region = _bakedRegion;
                    _clamp = new Vector4(0f, 0f, 1f, 1f);
                    _channel = new Vector4(1f, 0f, 0f, 0f);
                }
            }
            else
            {
                ReleaseBlur();
            }

            if (shown != _shown)
            {
                _shown = shown;
                RefreshMaskables();
            }
        }

        void RefreshMaskables()
        {
            var list = UnityEngine.Pool.ListPool<SoftMaskable>.Get();
            GetComponentsInChildren(true, list);
            foreach (var maskable in list)
                maskable.Refresh();
            UnityEngine.Pool.ListPool<SoftMaskable>.Release(list);
        }

        /// <summary>Center and half size of the shape after the inset, and the radii in shader order (top right, bottom right, top left, bottom left).</summary>
        (Vector2 center, Vector2 half, Vector4 radii) ShapeOf(Rect r)
        {
            var half = new Vector2(Mathf.Max(0f, r.width * 0.5f - inset), Mathf.Max(0f, r.height * 0.5f - inset));
            var limit = Mathf.Min(half.x, half.y);
            var c = CornerRadii;
            float tl = Mathf.Clamp(c.x, 0f, limit), tr = Mathf.Clamp(c.y, 0f, limit);
            float br = Mathf.Clamp(c.z, 0f, limit), bl = Mathf.Clamp(c.w, 0f, limit);
            return (r.center, half, new Vector4(tr, br, tl, bl));
        }

        /// <summary>The area of the source texture that holds the mask picture (uv). For a sprite, its place in the atlas.</summary>
        Rect SourceRegion(Texture source)
        {
            if (sprite == null)
                return new Rect(0f, 0f, 1f, 1f);
            if (!sprite.packed || sprite.packingMode == SpritePackingMode.Rectangle)
            {
                var t = sprite.textureRect;
                return new Rect(t.x / source.width, t.y / source.height, t.width / source.width, t.height / source.height);
            }
            // A tightly packed sprite has no rectangle of its own in the atlas, so the bounds of its mesh uvs stand in
            var uvs = sprite.uv;
            Vector2 min = Vector2.one, max = Vector2.zero;
            foreach (var uv in uvs)
            {
                min = Vector2.Min(min, uv);
                max = Vector2.Max(max, uv);
            }
            return uvs.Length > 0 ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : new Rect(0f, 0f, 1f, 1f);
        }

        void Bake(Texture source, Rect region, Vector2 sigma)
        {
            var mat = BlurMaterial;
            if (mat == null)
                return;
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;

            // Take one channel at full resolution (less if that is too large), with room around it for the blur to spread (three standard deviations)
            float padX = Mathf.Ceil(3f * sigma.x) / source.width, padY = Mathf.Ceil(3f * sigma.y) / source.height;
            var area = new Rect(region.x - padX, region.y - padY, region.width + 2f * padX, region.height + 2f * padY);
            _bakedRegion = new Rect(padX / area.width, padY / area.height, region.width / area.width, region.height / area.height);
            int fullW = Mathf.Max(1, Mathf.RoundToInt(area.width * source.width));
            int fullH = Mathf.Max(1, Mathf.RoundToInt(area.height * source.height));
            int w = Mathf.Min(fullW, MaxBakeSize), h = Mathf.Min(fullH, MaxBakeSize);
            sigma = new Vector2(sigma.x * w / fullW, sigma.y * h / fullH);
            var current = Temporary(w, h, format);
            mat.SetVector(SrcRectId, new Vector4(area.x, area.y, area.width, area.height));
            mat.SetVector(BoundsId, new Vector4(region.xMin, region.yMin, region.xMax, region.yMax));
            mat.SetVector(ChannelId, ChannelVector(channel));
            Graphics.Blit(source, current, mat, 0);

            // Halve it while the blur is large (one bilinear sample averages 2x2 evenly). It gets blurred anyway, so nothing is lost
            mat.SetVector(SrcRectId, new Vector4(0f, 0f, 1f, 1f));
            mat.SetVector(BoundsId, new Vector4(-1f, -1f, 2f, 2f));
            mat.SetVector(ChannelId, new Vector4(1f, 0f, 0f, 0f));
            while (Mathf.Max(sigma.x, sigma.y) > BakeSigma && Mathf.Min(w, h) > 8)
            {
                w = (w + 1) / 2;
                h = (h + 1) / 2;
                sigma *= 0.5f;
                var next = Temporary(w, h, format);
                Graphics.Blit(current, next, mat, 0);
                RenderTexture.ReleaseTemporary(current);
                current = next;
            }

            if (_blurred == null || _blurred.width != w || _blurred.height != h || _blurred.format != format)
            {
                ReleaseBlur();
                _blurred = new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear)
                {
                    name = $"SoftMask Blur ({name})",
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    useMipMap = false,
                };
                _blurred.Create();
            }

            var across = Temporary(w, h, format);
            mat.SetVector(DirId, new Vector4(1f / w, 0f));
            mat.SetFloat(SigmaId, sigma.x);
            Graphics.Blit(current, across, mat, 1);
            mat.SetVector(DirId, new Vector4(0f, 1f / h));
            mat.SetFloat(SigmaId, sigma.y);
            Graphics.Blit(across, _blurred, mat, 1);
            RenderTexture.ReleaseTemporary(across);
            RenderTexture.ReleaseTemporary(current);
        }

        static RenderTexture Temporary(int w, int h, RenderTextureFormat format)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, format, RenderTextureReadWrite.Linear);
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.filterMode = FilterMode.Bilinear;
            return rt;
        }

        /// <summary>Lets the blurred picture go. A material that holds it may still be drawn this frame, so it is destroyed only after the materials have changed.</summary>
        void ReleaseBlur()
        {
            if (_blurred == null)
                return;
            SoftMaskSlots.Retire(_blurred);
            _blurred = null;
            _baked = default;
        }

        static Material BlurMaterial
        {
            get
            {
                if (_blurMaterial == null)
                {
                    var shader = Resources.Load<Shader>("ZaffreSoftMaskBlur");
                    if (shader == null)
                    {
                        Debug.LogError("[SoftMask] The shader Hidden/Zaffre/SoftMaskBlur is missing.");
                        return null;
                    }
                    _blurMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                return _blurMaterial;
            }
        }

        static Vector4 ChannelVector(MaskChannel c) => c switch
        {
            MaskChannel.Red => new Vector4(1f, 0f, 0f, 0f),
            MaskChannel.Green => new Vector4(0f, 1f, 0f, 0f),
            MaskChannel.Blue => new Vector4(0f, 0f, 1f, 0f),
            _ => new Vector4(0f, 0f, 0f, 1f),
        };

        /// <summary>Distance to a rounded rectangle (negative inside). r: top right, bottom right, top left, bottom left. Same as SoftMaskRoundBox in the shader.</summary>
        static float RoundBox(Vector2 p, Vector2 b, Vector4 r)
        {
            float rx = p.x > 0f ? r.x : r.z, ry = p.x > 0f ? r.y : r.w;
            var k = p.y > 0f ? rx : ry;
            var q = new Vector2(Mathf.Abs(p.x) - b.x + k, Mathf.Abs(p.y) - b.y + k);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + Vector2.Max(q, Vector2.zero).magnitude - k;
        }

        /// <summary>Distance to an ellipse (approximate). Same as SoftMaskEllipse in the shader.</summary>
        static float Ellipse(Vector2 p, Vector2 ab)
        {
            ab = Vector2.Max(ab, new Vector2(1e-3f, 1e-3f));
            var k1 = new Vector2(p.x / ab.x, p.y / ab.y).magnitude;
            var k2 = new Vector2(p.x / (ab.x * ab.x), p.y / (ab.y * ab.y)).magnitude;
            return k2 > 1e-6f ? k1 * (k1 - 1f) / k2 : -Mathf.Min(ab.x, ab.y);
        }

        /// <summary>What the blurred picture was made from. Blur sizes within 1% count as the same, so that animating the size does not bake every frame.</summary>
        readonly struct BakeKey
        {
            readonly Texture _source;
            readonly Rect _region;
            readonly MaskChannel _channel;
            readonly Vector2 _sigma;

            public BakeKey(Texture source, Rect region, MaskChannel channel, Vector2 sigma)
            {
                _source = source;
                _region = region;
                _channel = channel;
                _sigma = sigma;
            }

            public bool Matches(in BakeKey other) =>
                ReferenceEquals(_source, other._source) && _region == other._region && _channel == other._channel &&
                Close(_sigma.x, other._sigma.x) && Close(_sigma.y, other._sigma.y);

            static bool Close(float a, float b) => Math.Abs(a - b) <= 0.01f * Math.Max(a, b);
        }
    }
}
