using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Zaffre.UI;
using Zaffre.UI.EditorTools;
using Object = UnityEngine.Object;

namespace Demo
{
    /// <summary>
    /// Builds the two demo scenes from code and takes the pictures for the README.
    ///   Unity -batchmode -quit -projectPath . -executeMethod Demo.DemoBuilder.RunFromCommandLine
    /// </summary>
    public static class DemoBuilder
    {
        const int W = 1600, H = 900;
        const string FontFile = "Assets/Demo/Fonts/LevelUp-Bold.ttf", BodyAsset = "Assets/Demo/Fonts/LevelUp-Bold MSDF.asset",
            TitleAsset = "Assets/Demo/Fonts/LevelUp-Bold Title.asset", TitleCharacters = "Sharp at any size SOFT MASK Rag";
        const string StarFile = "Assets/Demo/Star.png", SkyFile = "Assets/Demo/Sky.png";

        static readonly Color Back = Rgb(0x151A2E), Panel = Rgb(0x222A47), White = Color.white, Dim = Rgb(0x9AA6CF), Gold = Rgb(0xFFD23F),
            Coral = Rgb(0xFF5D73), Mint = Rgb(0x3DDBB4), Ink = Rgb(0x0B0E1C);

        static MsdfFont _body, _title;
        static RectTransform _root;
        static Camera _camera;

        [MenuItem("Demo/Rebuild Scenes and Pictures")]
        static void RunMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Run();
        }

        public static void RunFromCommandLine() => Run();

        static void Run()
        {
            _body = AssetDatabase.LoadAssetAtPath<MsdfFont>(BodyAsset);
            if (_body == null || _body.Atlas == null)
                _body = MsdfFontBaker.CreateAndBake(FontFile, null);
            _title = AssetDatabase.LoadAssetAtPath<MsdfFont>(TitleAsset);
            if (_title == null || _title.Atlas == null)
                _title = BakeTitle();
            MakePicture(StarFile, 256, Star);
            MakePicture(SkyFile, 256, Sky);
            Directory.CreateDirectory("docs");

            NewScene();
            SoftMasks();
            Finish("SoftMask", "docs/softmask.png");
            NewScene();
            Texts();
            Finish("MsdfText", "docs/msdf-text.png");
        }

        /// <summary>A second asset from the same font file: not compressed, only the characters of the large titles.</summary>
        static MsdfFont BakeTitle()
        {
            var font = ScriptableObject.CreateInstance<MsdfFont>();
            font.Bake.fontGuid = AssetDatabase.AssetPathToGUID(FontFile);
            font.Bake.charset = 0;
            font.Bake.extra = TitleCharacters;
            font.Bake.compress = false;
            font.Fallback = AssetDatabase.LoadAssetAtPath<Font>(FontFile);
            AssetDatabase.CreateAsset(font, TitleAsset);
            MsdfFontBaker.Bake(font);
            return font;
        }

        // ── Soft masks ──────────────────────────────────────────

        static void SoftMasks()
        {
            var sky = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyFile);
            var star = AssetDatabase.LoadAssetAtPath<Texture2D>(StarFile);
            var at = 0;

            RectTransform Cell(string name, Action<SoftMask> set, bool text = true)
            {
                var center = new Vector2(-585f + at % 4 * 390f, 215f - at / 4 * 420f);
                at++;
                var card = Picture(_root, name, sky, center, new Vector2(340f, 300f));
                if (text)
                    Word(card);
                set?.Invoke(card.gameObject.AddComponent<SoftMask>());
                Label(_root, name, 26f, center + new Vector2(0f, -182f), new Vector2(380f, 36f), TextAnchor.MiddleCenter, Dim);
                return card;
            }

            Cell("Radius per corner", m => m.CornerRadii = new Vector4(110f, 20f, 110f, 20f));
            Cell("Edge blur", m => { m.Radius = 60f; m.EdgeBlur = 80f; });
            Cell("Ellipse", m => m.Shape = SoftMask.MaskShape.Ellipse);
            Cell("Invert", m => { m.Radius = SoftMask.Pill; m.Inset = 70f; m.Invert = true; });
            Cell("Texture", m => { m.Shape = SoftMask.MaskShape.None; m.Texture = star; });
            Cell("Texture blur", m => { m.Shape = SoftMask.MaskShape.None; m.Texture = star; m.UvRect = new Rect(-0.2f, -0.2f, 1.4f, 1.4f); m.TextureBlur = 24f; });

            var outer = Cell("Nested", m => { m.Radius = 40f; m.EdgeBlur = 50f; }, false);
            var inner = Image(outer, "Inner", Coral, new Vector2(70f, -30f), new Vector2(300f, 260f));
            inner.gameObject.AddComponent<SoftMask>().Shape = SoftMask.MaskShape.Ellipse;
            Word(inner);

            var tilted = Cell("Tilted", m => m.Radius = 70f);
            tilted.localRotation = Quaternion.Euler(35f, 40f, 8f);
            tilted.localScale = Vector3.one * 0.9f;
        }

        static void Word(RectTransform parent)
        {
            var t = Label(parent, "SOFT\nMASK", 120f, Vector2.zero, new Vector2(420f, 320f), TextAnchor.MiddleCenter, White);
            t.Font = _title;
            t.LineSpacing = 0.85f;
            t.OutlineWidth = 8f;
            t.OutlineColor = Ink;
        }

        // ── Text ────────────────────────────────────────────────

        static void Texts()
        {
            var title = Label(_root, "Sharp at any size", 170f, new Vector2(0f, 315f), new Vector2(1500f, 200f), TextAnchor.MiddleCenter, Gold);
            title.Font = _title;
            title.OutlineWidth = 12f;
            title.OutlineColor = Ink;
            title.SetShadow(Coral, new Vector2(0f, -12f));

            // Left: sizes, and characters that are not in the baked atlas
            var y = 165f;
            foreach (var size in new[] { 16f, 22f, 32f, 48f })
            {
                Label(_root, $"{size:0} px  Quick fox 다람쥐 0123", size, new Vector2(-380f, y - size * 0.6f), new Vector2(760f, size * 1.4f),
                    TextAnchor.MiddleLeft, White);
                y -= size * 1.5f + 8f;
            }
            Label(_root, "Not baked, made at run time", 24f, new Vector2(-380f, -70f), new Vector2(760f, 32f), TextAnchor.MiddleLeft, Dim);
            Label(_root, "★ → ① é ß Ж Ω 漢字 カナ", 48f, new Vector2(-380f, -120f), new Vector2(760f, 64f), TextAnchor.MiddleLeft, Mint);

            // Right: the legacy Text and MSDF, both 40 px and scaled four times
            Compare(new Vector2(215f, 40f), "UI Text, scaled 4x", parent =>
            {
                var old = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
                old.transform.SetParent(parent, false);
                old.font = AssetDatabase.LoadAssetAtPath<Font>(FontFile);
                old.fontSize = 40;
                old.text = "Rag";
                old.alignment = TextAnchor.MiddleCenter;
                old.rectTransform.sizeDelta = new Vector2(120f, 60f);
                return old.rectTransform;
            });
            Compare(new Vector2(590f, 40f), "MSDF Text, scaled 4x", parent =>
            {
                var now = Label(parent, "Rag", 40f, Vector2.zero, new Vector2(120f, 60f), TextAnchor.MiddleCenter, White);
                now.Font = _title;
                return now.rectTransform;
            });

            // Bottom: styles, a blurred shadow, a tilt and the two kinds of line breaks
            var styles = Label(_root, "Outline", 84f, new Vector2(-590f, -215f), new Vector2(340f, 110f), TextAnchor.MiddleCenter, White);
            styles.OutlineWidth = 8f;
            styles.OutlineColor = Coral;
            var shadow = Label(_root, "Shadow", 84f, new Vector2(-200f, -215f), new Vector2(340f, 110f), TextAnchor.MiddleCenter, White);
            shadow.SetShadow(Mint, new Vector2(0f, -7f), 10f);
            var tilt = Label(_root, "Tilted text stays sharp", 68f, new Vector2(-410f, -330f), new Vector2(900f, 120f), TextAnchor.MiddleCenter, Gold);
            tilt.rectTransform.localRotation = Quaternion.Euler(45f, 30f, 0f);

            Wrapped(new Vector2(215f, -290f), "Line break: Word", MsdfLineBreak.Word);
            Wrapped(new Vector2(590f, -290f), "Line break: Character", MsdfLineBreak.Character);
        }

        static void Compare(Vector2 center, string name, Func<RectTransform, RectTransform> make)
        {
            var box = Image(_root, name, Panel, center, new Vector2(350f, 230f));
            box.gameObject.AddComponent<SoftMask>().Radius = 24f;
            make(box).localScale = Vector3.one * 4f;
            Label(_root, name, 24f, center + new Vector2(0f, -140f), new Vector2(370f, 32f), TextAnchor.MiddleCenter, Dim);
        }

        static void Wrapped(Vector2 center, string name, MsdfLineBreak mode)
        {
            var box = Image(_root, name, Panel, center, new Vector2(350f, 190f));
            box.gameObject.AddComponent<SoftMask>().Radius = 24f;
            Label(box, "한국어 문장은 어절에서도 글자 사이에서도 줄을 바꿀 수 있습니다.", 34f, Vector2.zero, new Vector2(300f, 170f), TextAnchor.MiddleLeft, White)
                .LineBreak = mode;
            Label(_root, name, 24f, center + new Vector2(0f, -120f), new Vector2(370f, 32f), TextAnchor.MiddleCenter, Dim);
        }

        // ── Building blocks ─────────────────────────────────────

        static void NewScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _camera = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Back;
            _camera.fieldOfView = 40f;
            var go = new GameObject("Canvas", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 10f;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(W, H);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _root = (RectTransform)go.transform;
        }

        static RectTransform Image(Transform parent, string name, Color color, Vector2 at, Vector2 size)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.color = color;
            return Place(image.rectTransform, parent, at, size);
        }

        static RectTransform Picture(Transform parent, string name, Texture texture, Vector2 at, Vector2 size)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<RawImage>();
            image.texture = texture;
            return Place(image.rectTransform, parent, at, size);
        }

        static MsdfText Label(Transform parent, string text, float size, Vector2 at, Vector2 box, TextAnchor anchor, Color color)
        {
            var t = new GameObject("Text", typeof(RectTransform)).AddComponent<MsdfText>();
            t.Font = _body;
            t.Text = text;
            t.FontSize = size;
            t.Alignment = anchor;
            t.color = color;
            Place(t.rectTransform, parent, at, box);
            return t;
        }

        static RectTransform Place(RectTransform rt, Transform parent, Vector2 at, Vector2 size)
        {
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = at;
            return rt;
        }

        static void Finish(string scene, string picture)
        {
            var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _camera.targetTexture = target;
            // The first pass sets the size of the canvas, the second draws with the masks in place
            for (var i = 0; i < 2; i++)
            {
                Canvas.ForceUpdateCanvases();
                _camera.Render();
            }
            var active = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(W, H, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            RenderTexture.active = active;
            File.WriteAllBytes(picture, image.EncodeToPNG());
            _camera.targetTexture = null;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);

            var texts = Object.FindObjectsByType<MsdfText>(FindObjectsSortMode.None);
            var materials = new HashSet<Material>(texts.Select(t => t.materialForRendering));
            Debug.Log($"[Demo] {picture}: {texts.Length} texts, {materials.Count} text materials");
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), $"Assets/Demo/{scene}.unity");
        }

        // ── Pictures ────────────────────────────────────────────

        static void MakePicture(string path, int size, Func<Vector2, Color> color)
        {
            if (File.Exists(path))
                return;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                t.SetPixel(x, y, color(new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f)));
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        /// <summary>A five-pointed star in the alpha channel.</summary>
        static Color Star(Vector2 p)
        {
            var sector = 2f * Mathf.PI / 5f;
            var angle = Mathf.Abs(Mathf.Repeat(Mathf.Atan2(p.x, p.y) + sector * 0.5f, sector) - sector * 0.5f);
            var q = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * p.magnitude;
            Vector2 tip = new(0f, 0.95f), notch = new Vector2(Mathf.Sin(sector * 0.5f), Mathf.Cos(sector * 0.5f)) * 0.45f;
            var edge = (notch - tip).normalized;
            var inside = (q.x - tip.x) * edge.y - (q.y - tip.y) * edge.x;
            return new Color(1f, 1f, 1f, Mathf.Clamp01(inside * 128f + 0.5f));
        }

        /// <summary>A gradient with diagonal stripes.</summary>
        static Color Sky(Vector2 p)
        {
            var c = Color.Lerp(Rgb(0x5B3DF5), Rgb(0x20C5E8), (p.x + p.y) * 0.25f + 0.5f);
            return Color.Lerp(c, White, Mathf.Repeat((p.x - p.y) * 4f, 1f) < 0.5f ? 0.1f : 0f);
        }

        static Color Rgb(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
    }
}
