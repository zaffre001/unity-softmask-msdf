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
    /// Builds the demo scenes from code and takes the pictures for the README.
    ///   Unity -batchmode -quit -projectPath . -executeMethod Demo.DemoBuilder.RunFromCommandLine
    /// </summary>
    public static class DemoBuilder
    {
        const int W = 1600, H = 900;
        const string FontFile = "Assets/Demo/Fonts/LevelUp-Bold.ttf", BodyAsset = "Assets/Demo/Fonts/LevelUp-Bold MSDF.asset",
            TitleAsset = "Assets/Demo/Fonts/LevelUp-Bold Title.asset", TitleCharacters = "Sharp at any size SOFT MASK Rag",
            GlowAsset = "Assets/Demo/Fonts/LevelUp-Bold Glow.asset", GlowCharacters = "AURORA HOLOGRAM 오로라홀로그램";
        // The demo font has no kerning, this one has
        const string KerningFontFile = "Assets/Demo/Fonts/Inter-Regular.otf", KerningAsset = "Assets/Demo/Fonts/Kerning Sample.asset";
        const string StarFile = "Assets/Demo/Star.png", SkyFile = "Assets/Demo/Sky.png",
            BackdropAsset = "Assets/Demo/Backdrop.renderTexture";

        static readonly Color Back = Rgb(0x151A2E), Panel = Rgb(0x222A47), White = Color.white, Dim = Rgb(0x9AA6CF), Gold = Rgb(0xFFD23F),
            Coral = Rgb(0xFF5D73), Mint = Rgb(0x3DDBB4), Ink = Rgb(0x0B0E1C);

        static MsdfFont _body, _title, _glow, _kerned;
        static RectTransform _root;
        static Camera _camera, _back;

        [MenuItem("Demo/Rebuild Scenes and Pictures")]
        static void RunMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Run();
        }

        /// <summary>With -effectFrames folder, also draws one round of the effects at 20 pictures a second (for an animation).</summary>
        public static void RunFromCommandLine()
        {
            Run();
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, "-effectFrames");
            if (at < 0)
                return;
            foreach (var (name, build) in new (string, Action)[] { ("glow", Glows), ("fill", Fills) })
            {
                var folder = Directory.CreateDirectory($"{args[at + 1]}/{name}").FullName;
                NewScene();
                build();
                const int count = (int)(MsdfText.EffectPeriod * 20f);
                for (var i = 0; i < count; i++)
                {
                    MsdfText.EffectTime = i / 20f;
                    Capture($"{folder}/{i:000}.png");
                }
            }
            MsdfText.EffectTime = null;
        }

        static void Run()
        {
            _body = AssetDatabase.LoadAssetAtPath<MsdfFont>(BodyAsset);
            if (_body == null || _body.Atlas == null)
                _body = MsdfFontBaker.CreateAndBake(FontFile, null);
            // Separate assets for the large titles: not compressed, only the characters they need. Glows need a wider distance range
            _title = Load(TitleAsset, FontFile, 0, TitleCharacters, 10);
            _glow = Load(GlowAsset, FontFile, 0, GlowCharacters, 40);
            _kerned = Load(KerningAsset, KerningFontFile, MsdfCharset.Ascii, "", 10);
            MakePicture(StarFile, 256, Star);
            MakePicture(SkyFile, 256, Sky);
            Directory.CreateDirectory("docs");

            NewScene();
            SoftMasks();
            Finish("SoftMask", "docs/softmask.png");
            NewScene();
            Texts();
            Finish("MsdfText", "docs/msdf-text.png");
            NewScene();
            RichTexts();
            Finish("RichText", "docs/rich-text.png");
            NewScene();
            Glows();
            Finish("Glow", "docs/glow.png");
            NewScene();
            Fills();
            Finish("Fill", "docs/fill.png");
            NewScene();
            Glass();
            Finish("LiquidGlass", "docs/liquid-glass.png");
        }

        /// <summary>The asset, baked first if it is not there.</summary>
        static MsdfFont Load(string path, string fontFile, MsdfCharset charset, string characters, int range)
        {
            var font = AssetDatabase.LoadAssetAtPath<MsdfFont>(path);
            if (font != null && font.Atlas != null)
                return font;
            font = ScriptableObject.CreateInstance<MsdfFont>();
            font.Bake.fontGuid = AssetDatabase.AssetPathToGUID(fontFile);
            font.Bake.charset = charset;
            font.Bake.extra = characters;
            font.Bake.range = range;
            font.Bake.compress = false;
            font.Fallback = AssetDatabase.LoadAssetAtPath<Font>(fontFile);
            AssetDatabase.CreateAsset(font, path);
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

        // ── Rich text and kerning ───────────────────────────────

        static void RichTexts()
        {
            (string tags, string text)[] rows =
            {
                ("<b>  <i>  <u>  <s>", "Plain <b>Bold</b> <i>Italic</i> <u>Under</u> <s>Strike</s>"),
                ("<color=#3ddbb4>  <#ffd23f>  <alpha=#60>", "<color=#3ddbb4>Mint</color> <#ffd23f>Gold</color> <color=orange>Orange</color> <alpha=#60>Faint"),
                ("<size=150%>  <size=-16>  <size=72>", "Base <size=150%>150%</size> <size=-16>-16</size> <size=72>72</size>"),
                ("Tags inside tags, over line breaks", "공격력 <b><#ff5d73>+250</color></b> 증가, <u>3턴 동안 <#ffd23f>치명타</color> 확률</u> 두 배"),
            };
            var y = 365f;
            foreach (var (tags, text) in rows)
            {
                var name = Label(_root, tags, 24f, new Vector2(-380f, y), new Vector2(720f, 32f), TextAnchor.MiddleLeft, Dim);
                name.RichText = false;
                var two = text == rows[^1].text;
                Label(_root, text, 48f, new Vector2(-380f, y - (two ? 88f : 66f)), new Vector2(720f, 140f), TextAnchor.MiddleLeft, White);
                y -= two ? 0f : 160f;
            }
            var styled = Label(_root, "One <i>material</i> for <#3ddbb4><u>all of it</u></color>", 56f, new Vector2(-380f, -330f), new Vector2(720f, 100f), TextAnchor.MiddleLeft, White);
            styled.OutlineWidth = 5f;
            styled.OutlineColor = Coral;
            styled.SetShadow(Ink, new Vector2(0f, -6f), 4f);

            y = 250f;
            foreach (var on in new[] { false, true })
            {
                var box = Image(_root, on ? "Kerning on" : "Kerning off", Panel, new Vector2(400f, y), new Vector2(720f, 300f));
                box.gameObject.AddComponent<SoftMask>().Radius = 24f;
                var t = Label(box, "AVATAR\nTo Yo. LT", 120f, Vector2.zero, new Vector2(680f, 280f), TextAnchor.MiddleLeft, on ? White : Dim);
                t.rectTransform.anchoredPosition = new Vector2(20f, 0f);
                t.Font = _kerned;
                t.Kerning = on;
                t.LineSpacing = 0.95f;
                Label(_root, box.name, 24f, new Vector2(400f, y - 175f), new Vector2(720f, 32f), TextAnchor.MiddleCenter, Dim);
                y -= 400f;
            }
        }

        // ── Effects ─────────────────────────────────────────────

        static void Glows()
        {
            MsdfText.EffectTime = 1.5f;
            Light("AURORA", "오로라", MsdfEffect.Aurora, 222f, true);
            Light("HOLOGRAM", "홀로그램", MsdfEffect.Hologram, -222f, true);
        }

        /// <summary>The same lights inside the letters only. The small text also has an outline and a shadow.</summary>
        static void Fills()
        {
            MsdfText.EffectTime = 1.5f;
            Light("AURORA", "오로라", MsdfEffect.Aurora, 222f, false);
            Light("HOLOGRAM", "홀로그램", MsdfEffect.Hologram, -222f, false);
        }

        static void Light(string title, string korean, MsdfEffect effect, float y, bool glow)
        {
            var box = Image(_root, title, Rgb(0x0A0F20), new Vector2(0f, y), new Vector2(1520f, 420f));
            box.gameObject.AddComponent<SoftMask>().Radius = 40f;
            MsdfText Text(string text, float size, float at, float spacing)
            {
                var t = Label(box, text, size, new Vector2(0f, at), new Vector2(1500f, size * 1.3f), TextAnchor.MiddleCenter, White);
                t.Font = _glow;
                t.LetterSpacing = spacing;
                t.Effect = effect;
                t.GlowWidth = glow ? size * 0.36f : 0f;
                return t;
            }
            Text(title, 220f, 48f, 0.04f);
            var small = Text(korean, 84f, -130f, 0.2f);
            if (glow)
                return;
            small.OutlineWidth = 6f;
            // The face of the hologram lets some of the outline through
            small.OutlineColor = effect == MsdfEffect.Hologram ? Rgb(0x1A2A66) : White;
            small.SetShadow(Rgb(0x3A4A8C), new Vector2(0f, -9f));
        }

        // ── Liquid glass ────────────────────────────────────────

        static void Glass()
        {
            var front = (_root, _camera);

            // A camera of its own draws the background into a texture, so anything can move in it
            var backdrop = AssetDatabase.LoadAssetAtPath<RenderTexture>(BackdropAsset);
            if (backdrop == null)
            {
                backdrop = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                    { useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
                AssetDatabase.CreateAsset(backdrop, BackdropAsset);
            }
            MakeCanvas("Backdrop ", new Vector3(0f, 100f, 0f));
            _back = _camera;
            _back.tag = "Untagged";
            _back.depth = -10f;
            _back.targetTexture = backdrop;
            MsdfText.EffectTime = 1.5f;
            Backdrop();
            (_root, _camera) = front;

            var picture = Picture(_root, "Background", backdrop, Vector2.zero, new Vector2(W, H)).GetComponent<RawImage>();

            LiquidGlass Panel(string name, Vector2 at, Vector2 size, float radius, float bevel)
            {
                var glass = new GameObject(name, typeof(RectTransform)).AddComponent<LiquidGlass>();
                Place(glass.rectTransform, _root, at, size);
                (glass.Background, glass.Radius, glass.Bevel, glass.Refraction) = (picture, radius, bevel, bevel * 1.9f);
                return glass;
            }

            var card = Panel("Card", new Vector2(-400f, 60f), new Vector2(560f, 440f), 72f, 48f);
            (card.Blur, card.Tint, card.color) = (5f, 0.12f, Rgb(0x1B2A6B));
            var name = Label(card.transform, "Liquid Glass", 64f, new Vector2(0f, 110f), new Vector2(460f, 80f), TextAnchor.MiddleLeft, White);
            name.SetShadow(new Color(0f, 0f, 0f, 0.35f), new Vector2(0f, -2f), 6f);
            var about = Label(card.transform, "가장자리에서 뒤 배경이 휘고, 빛이 테두리에 맺힙니다.", 34f, new Vector2(0f, -20f), new Vector2(460f, 130f), TextAnchor.UpperLeft, White);
            about.SetShadow(new Color(0f, 0f, 0f, 0.35f), new Vector2(0f, -2f), 5f);

            // Round buttons, a lens without blur, and a pill
            var symbols = new[] { "★", "♥", "♪" };
            for (var i = 0; i < symbols.Length; i++)
            {
                var button = Panel("Button", new Vector2(40f + i * 190f, -300f), new Vector2(150f, 150f), SoftMask.Pill, 44f);
                Label(button.transform, symbols[i], 64f, new Vector2(0f, 2f), new Vector2(150f, 90f), TextAnchor.MiddleCenter, White);
            }
            var lens = Panel("Lens", new Vector2(360f, 110f), new Vector2(440f, 440f), SoftMask.Pill, 150f);
            (lens.Blur, lens.Refraction, lens.Dispersion, lens.Tint) = (0f, 230f, 1f, 0f);
            var pill = Panel("Pill", new Vector2(-400f, -300f), new Vector2(560f, 130f), SoftMask.Pill, 44f);
            (pill.Blur, pill.Tint) = (14f, 0.2f);
            Label(pill.transform, "Frosted", 48f, Vector2.zero, new Vector2(500f, 70f), TextAnchor.MiddleCenter, White);
        }

        /// <summary>Something colorful with edges, so that the bends show.</summary>
        static void Backdrop()
        {
            var sky = AssetDatabase.LoadAssetAtPath<Texture2D>(SkyFile);
            Picture(_root, "Sky", sky, Vector2.zero, new Vector2(W, H));
            void Dot(Color color, float x, float y, float size)
            {
                var dot = Image(_root, "Dot", color, new Vector2(x, y), new Vector2(size, size));
                dot.gameObject.AddComponent<SoftMask>().Radius = SoftMask.Pill;
            }
            Dot(Coral, -640f, 260f, 420f);
            Dot(Gold, -130f, -60f, 300f);
            Dot(Mint, 690f, -300f, 460f);
            Dot(Rgb(0x2B1C8F), 560f, 330f, 420f);
            // Behind the lens, and behind the pill and the buttons
            foreach (var (text, size, at, color) in new[] { ("at any size", 210f, new Vector2(380f, 110f), White), ("SOFT MASK SOFT MASK", 190f, new Vector2(0f, -300f), Ink) })
                Label(_root, text, size, at, new Vector2(2600f, 260f), TextAnchor.MiddleCenter, color).Font = _title;
        }

        // ── Building blocks ─────────────────────────────────────

        static void NewScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _back = null;
            MakeCanvas("", Vector3.zero);
        }

        static void MakeCanvas(string name, Vector3 at)
        {
            _camera = new GameObject(name + "Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            _camera.transform.position = at;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Back;
            _camera.fieldOfView = 40f;
            var go = new GameObject(name + "Canvas", typeof(RectTransform));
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
            Capture(picture);
            MsdfText.EffectTime = null;
            var texts = Object.FindObjectsByType<MsdfText>(FindObjectsSortMode.None);
            var materials = new HashSet<Material>(texts.Select(t => t.materialForRendering));
            Debug.Log($"[Demo] {picture}: {texts.Length} texts, {materials.Count} text materials");
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), $"Assets/Demo/{scene}.unity");
        }

        static void Capture(string picture)
        {
            var target = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _camera.targetTexture = target;
            // The first pass sets the size of the canvas, the second draws with the masks in place
            for (var i = 0; i < 2; i++)
            {
                Canvas.ForceUpdateCanvases();
                if (_back != null)
                    _back.Render();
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
