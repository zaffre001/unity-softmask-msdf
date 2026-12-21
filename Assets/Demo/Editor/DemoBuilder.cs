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
        // Scripts of the world: Noto for Arabic and Thai, Inter for Latin, Cyrillic and Greek. Hebrew, Chinese and Japanese come from the fallback
        const string ArabicFile = "Assets/Demo/Fonts/NotoSansArabic-Regular.ttf", ArabicAsset = "Assets/Demo/Fonts/Noto Sans Arabic.asset",
            ThaiFile = "Assets/Demo/Fonts/NotoSansThai-Regular.ttf", ThaiAsset = "Assets/Demo/Fonts/Noto Sans Thai.asset",
            WorldAsset = "Assets/Demo/Fonts/Inter World.asset";
        const string IconsFile = "Assets/Demo/Icons.png", IconsAsset = "Assets/Demo/Icons.asset", StylesAsset = "Assets/Demo/Styles.asset";
        // The social preview of the repository: the size GitHub asks for
        const int BannerW = 1280, BannerH = 640;
        const string BannerGlowAsset = "Assets/Demo/Fonts/LevelUp-Bold Banner Glow.asset", BannerGlowCharacters = "Aa가",
            BannerBackdropAsset = "Assets/Demo/Banner Backdrop.renderTexture", BannerPicture = "docs/social-preview.png";

        static readonly Color Back = Rgb(0x151A2E), Panel = Rgb(0x222A47), White = Color.white, Dim = Rgb(0x9AA6CF), Gold = Rgb(0xFFD23F),
            Coral = Rgb(0xFF5D73), Mint = Rgb(0x3DDBB4), Ink = Rgb(0x0B0E1C);

        static MsdfFont _body, _title, _glow, _kerned, _arabic, _thai, _world, _bannerGlow;
        static MsdfSpriteSheet _icons;
        static MsdfStyleSheet _styles;
        static RectTransform _root;
        static Camera _camera, _back;
        // Size of the scene being built, and of its picture
        static int _w = W, _h = H;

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

        /// <summary>Only the social preview, for trying changes to it.</summary>
        public static void BannerFromCommandLine()
        {
            LoadAssets();
            MakeBanner();
        }

        static void Run()
        {
            LoadAssets();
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
            NewScene();
            World();
            Finish("World", "docs/world.png");
            NewScene();
            Inline();
            Finish("Inline", "docs/inline.png");
            MakeBanner();
        }

        static void LoadAssets()
        {
            _body = AssetDatabase.LoadAssetAtPath<MsdfFont>(BodyAsset);
            if (_body == null || _body.Atlas == null)
                _body = MsdfFontBaker.CreateAndBake(FontFile, null);
            // Separate assets for the large titles: not compressed, only the characters they need. Glows need a wider distance range
            _title = Load(TitleAsset, FontFile, 0, TitleCharacters, 10);
            _glow = Load(GlowAsset, FontFile, 0, GlowCharacters, 40);
            _kerned = Load(KerningAsset, KerningFontFile, MsdfCharset.Ascii, "", 10);
            _world = Load(WorldAsset, KerningFontFile, MsdfCharset.Ascii | MsdfCharset.Latin | MsdfCharset.Cyrillic | MsdfCharset.Greek | MsdfCharset.Punctuation, "", 10, true);
            // Noto Sans Arabic and Thai have no Latin letters: Inter draws them
            _arabic = Load(ArabicAsset, ArabicFile, MsdfCharset.Ascii | MsdfCharset.Arabic, "", 10, true, KerningFontFile);
            _thai = Load(ThaiAsset, ThaiFile, MsdfCharset.Ascii | MsdfCharset.Thai, "", 10, true, KerningFontFile);
            _bannerGlow = Load(BannerGlowAsset, FontFile, 0, BannerGlowCharacters, 40);
            _icons = Icons();
            _styles = Styles();
            MakePicture(StarFile, 256, Star);
            MakePicture(SkyFile, 256, Sky);
            Directory.CreateDirectory("docs");
        }

        /// <summary>The asset, baked first if it is not there.</summary>
        static MsdfFont Load(string path, string fontFile, MsdfCharset charset, string characters, int range, bool compress = false, string fallbackFile = null)
        {
            var font = AssetDatabase.LoadAssetAtPath<MsdfFont>(path);
            if (font != null && font.Atlas != null)
                return font;
            font = ScriptableObject.CreateInstance<MsdfFont>();
            font.Bake.fontGuid = AssetDatabase.AssetPathToGUID(fontFile);
            font.Bake.charset = charset;
            font.Bake.extra = characters;
            font.Bake.range = range;
            font.Bake.compress = compress;
            font.Fallback = AssetDatabase.LoadAssetAtPath<Font>(fallbackFile ?? fontFile);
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

        // ── Scripts of the world ────────────────────────────────

        static void World()
        {
            Label(_root, "One text for every script", 64f, new Vector2(0f, 380f), new Vector2(1500f, 90f), TextAnchor.MiddleCenter, Gold);

            // Left: right to left
            Sample(new Vector2(-390f, 255f), "Arabic: letters join, marks sit on them, right to left",
                "كَتَبَ الطَّالِبُ الدَّرْسَ", _arabic, 54f, TextAnchor.MiddleRight);
            Sample(new Vector2(-390f, 105f), "Numbers and brackets inside Arabic",
                "السعر 250 ريال (خصم 20%)", _arabic, 50f, TextAnchor.MiddleRight);
            Sample(new Vector2(-390f, -45f), "Hebrew from the fallback, in a left to right line",
                "The word שָׁלוֹם means peace.", _body, 46f, TextAnchor.MiddleLeft);
            Sample(new Vector2(-390f, -195f), "Thai: marks stack, lines break at U+200B",
                "น้ำใจ\u200Bภาษาไทย\u200Bที่สุด", _thai, 52f, TextAnchor.MiddleLeft);
            Sample(new Vector2(-390f, -345f), "Cyrillic and Greek, kerned",
                "Съешь же ещё этих булок · Γειά σου", _world, 40f, TextAnchor.MiddleLeft);

            // Right: lines of Japanese break between characters, never before 。 or after 「
            var box = Image(_root, "Japanese", Panel, new Vector2(400f, 40f), new Vector2(560f, 520f));
            box.gameObject.AddComponent<SoftMask>().Radius = 24f;
            // Inter has no kana: all of it comes from the fallback, in one weight
            var japanese = Label(box, "吾輩は猫である。名前はまだ無い。どこで生れたかとんと見当がつかぬ。何でも薄暗いじめじめした所で「ニャーニャー」泣いていた事だけは記憶している。",
                38f, Vector2.zero, new Vector2(500f, 470f), TextAnchor.MiddleLeft, White);
            japanese.Font = _world;
            japanese.LineSpacing = 1.1f;
            Label(_root, "Japanese: no line starts with 。 or 」", 24f, new Vector2(400f, -250f), new Vector2(560f, 32f), TextAnchor.MiddleCenter, Dim);
            var mixed = Label(_root, "Korean words stay whole · 한국어 어절은 통째로", 34f, new Vector2(400f, -330f), new Vector2(560f, 60f), TextAnchor.MiddleCenter, Mint);
            mixed.Font = _body;
        }

        static void Sample(Vector2 at, string name, string text, MsdfFont font, float size, TextAnchor anchor)
        {
            Label(_root, name, 22f, at + new Vector2(0f, 48f), new Vector2(760f, 30f), TextAnchor.MiddleLeft, Dim);
            var sample = Label(_root, text, size, at - new Vector2(0f, 12f), new Vector2(760f, size * 1.6f), anchor, White);
            sample.Font = font;
        }

        // ── Pictures, links and styles in the text ──────────────

        static void Inline()
        {
            Style(Label(_root, "Pictures, links and styles", 64f, new Vector2(0f, 380f), new Vector2(1500f, 90f), TextAnchor.MiddleCenter, Gold));

            Row(-390f, 250f, "<sprite=name>: in the line, in the batch of the text", "<sprite=coin> 1,250   <sprite=gem> 30   <sprite=heart><sprite=heart><sprite=heart>", 56f);
            Row(-390f, 90f, "tint=1 takes the color of the text",
                "<#ffd23f><sprite=star tint=1> Gold</color>  <#3ddbb4><sprite=star tint=1> Mint</color>  <#ff5d73><sprite=star tint=1> Coral</color>", 48f);
            var links = Row(-390f, -70f, "<link=id>: MsdfLinks calls you with the id",
                "Read the <style=Link><link=guide>guide</link></style> or the <style=Link><link=faq>FAQ</link></style>.", 44f);
            links.gameObject.AddComponent<MsdfLinks>();
            Row(-390f, -230f, "<style=name>: tags from a style sheet",
                "<style=Damage>-250</style>   <style=Heal>+80</style>   <style=Crit>CRITICAL</style>", 52f);

            // Right: a card with all of it
            var card = Image(_root, "Card", Panel, new Vector2(400f, -20f), new Vector2(560f, 560f));
            card.gameObject.AddComponent<SoftMask>().Radius = 28f;
            var name = Label(card, "<style=Title>Fire Blade</style>", 60f, new Vector2(0f, 150f), new Vector2(500f, 90f), TextAnchor.MiddleCenter, White);
            Style(name);
            var body = Label(card,
                "Deals <style=Damage>120</style> fire damage <sprite=gem> and heals you for <style=Heal>30</style> <sprite=heart>.\n" +
                "Costs <sprite=coin> 400. See <style=Link><link=burn>Burn</link></style>.",
                38f, new Vector2(0f, -40f), new Vector2(500f, 240f), TextAnchor.MiddleLeft, White);
            Style(body);
            body.gameObject.AddComponent<MsdfLinks>();
            Style(Label(_root, "One material for each font, sprite sheet and soft mask", 24f, new Vector2(400f, -335f), new Vector2(560f, 32f), TextAnchor.MiddleCenter, Dim));
        }

        static MsdfText Row(float x, float y, string name, string text, float size)
        {
            var label = Label(_root, name, 22f, new Vector2(x, y + 50f), new Vector2(760f, 30f), TextAnchor.MiddleLeft, Dim);
            label.RichText = false;
            Style(label);
            var row = Label(_root, text, size, new Vector2(x, y - 12f), new Vector2(760f, size * 1.6f), TextAnchor.MiddleLeft, White);
            Style(row);
            return row;
        }

        static void Style(MsdfText text)
        {
            text.Sprites = _icons;
            text.StyleSheet = _styles;
        }

        static MsdfStyleSheet Styles()
        {
            var sheet = AssetDatabase.LoadAssetAtPath<MsdfStyleSheet>(StylesAsset);
            if (sheet != null)
                return sheet;
            sheet = ScriptableObject.CreateInstance<MsdfStyleSheet>();
            sheet.Set("Title", "<b><#ffd23f><size=110%>");
            sheet.Set("Damage", "<b><#ff5d73>");
            sheet.Set("Heal", "<b><#3ddbb4>");
            sheet.Set("Crit", "<b><i><#ffd23f><size=120%>");
            sheet.Set("Link", "<u><#7fb2ff>");
            AssetDatabase.CreateAsset(sheet, StylesAsset);
            return sheet;
        }

        /// <summary>Four icons drawn from code in one texture, and a sprite sheet of them.</summary>
        static MsdfSpriteSheet Icons()
        {
            var sheet = AssetDatabase.LoadAssetAtPath<MsdfSpriteSheet>(IconsAsset);
            if (sheet != null && sheet.Count > 0)
                return sheet;
            const int cell = 64;
            Func<Vector2, Color>[] icons = { Coin, Gem, Heart, p => Star(p * 1.1f) };
            string[] names = { "coin", "gem", "heart", "star" };
            var t = new Texture2D(cell * icons.Length, cell, TextureFormat.RGBA32, false);
            for (var i = 0; i < icons.Length; i++)
                for (var y = 0; y < cell; y++)
                for (var x = 0; x < cell; x++)
                    t.SetPixel(i * cell + x, y, icons[i](new Vector2((x + 0.5f) / cell * 2f - 1f, (y + 0.5f) / cell * 2f - 1f)));
            File.WriteAllBytes(IconsFile, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(IconsFile);
            var importer = (TextureImporter)AssetImporter.GetAtPath(IconsFile);
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(IconsFile);

            sheet = ScriptableObject.CreateInstance<MsdfSpriteSheet>();
            AssetDatabase.CreateAsset(sheet, IconsAsset);
            var sprites = new Sprite[icons.Length];
            for (var i = 0; i < icons.Length; i++)
            {
                sprites[i] = Sprite.Create(texture, new Rect(i * cell, 0, cell, cell), new Vector2(0.5f, 0.5f), cell);
                sprites[i].name = names[i];
                AssetDatabase.AddObjectToAsset(sprites[i], sheet);
            }
            sheet.SetSprites(sprites);
            EditorUtility.SetDirty(sheet);
            AssetDatabase.SaveAssets();
            return sheet;
        }

        static Color Coin(Vector2 p)
        {
            var r = p.magnitude;
            var edge = Mathf.Clamp01((0.92f - r) * 32f);
            var ring = Mathf.Abs(r - 0.66f) < 0.07f ? 0.75f : 1f;
            var c = Color.Lerp(Rgb(0xE0A100), Rgb(0xFFE27A), 0.5f + 0.5f * (p.y - p.x) * 0.7f) * ring;
            return new Color(c.r, c.g, c.b, edge);
        }

        static Color Gem(Vector2 p)
        {
            var d = Mathf.Abs(p.x) / 0.8f + (p.y > 0.25f ? (p.y - 0.25f) / 0.6f * 0.8f : (0.25f - p.y) / 1.1f);
            var edge = Mathf.Clamp01((1f - Mathf.Max(d, Mathf.Abs(p.y - 0.05f) / 0.9f)) * 24f);
            var c = Color.Lerp(Rgb(0x1F7BFF), Rgb(0x9CF6FF), p.y > 0.25f ? 0.8f : 0.3f + 0.4f * Mathf.Abs(p.x));
            return new Color(c.r, c.g, c.b, edge);
        }

        /// <summary>The heart of Inigo Quilez (iquilezles.org/articles/distfunctions2d), as a distance.</summary>
        static Color Heart(Vector2 p)
        {
            const float scale = 0.66f;
            var q = new Vector2(Mathf.Abs(p.x) * scale, p.y * scale + 0.52f);
            float d;
            if (q.x + q.y > 1f)
                d = (q - new Vector2(0.25f, 0.75f)).magnitude - Mathf.Sqrt(2f) / 4f;
            else
                d = Mathf.Sqrt(Mathf.Min((q - new Vector2(0f, 1f)).sqrMagnitude, (q - 0.5f * Mathf.Max(q.x + q.y, 0f) * Vector2.one).sqrMagnitude)) * Mathf.Sign(q.x - q.y);
            var pixel = 2f / 64f * scale;
            var c = Color.Lerp(Rgb(0xD81B3C), Rgb(0xFF7A8F), Mathf.Clamp01(0.5f + 0.6f * p.y - 0.3f * p.x));
            return new Color(c.r, c.g, c.b, Mathf.Clamp01(0.5f - d / pixel));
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

        // ── Social preview ──────────────────────────────────────

        static void MakeBanner()
        {
            NewScene(BannerW, BannerH);
            Banner();
            Finish("Banner", BannerPicture);
        }

        /// <summary>
        /// The picture that GitHub shows when a link to the repository is shared. All of it is drawn by the two packages: soft orbs (soft masks
        /// with a wide edge blur), a card of liquid glass over them, hello in four scripts, and a glowing title.
        /// </summary>
        static void Banner()
        {
            var front = (_root, _camera);
            var backdrop = AssetDatabase.LoadAssetAtPath<RenderTexture>(BannerBackdropAsset);
            if (backdrop == null)
            {
                backdrop = new RenderTexture(BannerW, BannerH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                    { useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
                AssetDatabase.CreateAsset(backdrop, BannerBackdropAsset);
            }
            MakeCanvas("Backdrop ", new Vector3(0f, 100f, 0f));
            _back = _camera;
            _back.tag = "Untagged";
            _back.depth = -10f;
            _back.targetTexture = backdrop;
            _back.backgroundColor = Rgb(0x0E1328);
            void Orb(Color color, float x, float y, float size)
            {
                var orb = Image(_root, "Orb", color, new Vector2(x, y), new Vector2(size, size));
                var mask = orb.gameObject.AddComponent<SoftMask>();
                (mask.Radius, mask.EdgeBlur) = (SoftMask.Pill, size * 0.3f);
            }
            Orb(Coral, -470f, 190f, 520f);
            Orb(Rgb(0x6A4BFF), 330f, 250f, 520f);
            Orb(Mint, 560f, -230f, 520f);
            Orb(Gold, -80f, -300f, 360f);
            (_root, _camera) = front;

            var picture = Picture(_root, "Background", backdrop, Vector2.zero, new Vector2(BannerW, BannerH)).GetComponent<RawImage>();
            var card = new GameObject("Card", typeof(RectTransform)).AddComponent<LiquidGlass>();
            Place(card.rectTransform, _root, new Vector2(-250f, 0f), new Vector2(660f, 480f));
            (card.Background, card.Radius, card.Bevel, card.Refraction, card.Blur, card.Tint, card.color) =
                (picture, 56f, 40f, 76f, 10f, 0.1f, Rgb(0x1B2A6B));

            var shade = new Color(0f, 0f, 0f, 0.35f);
            var title = Label(card.transform, "Soft Mask\n+ MSDF Text", 80f, new Vector2(0f, 80f), new Vector2(560f, 200f), TextAnchor.MiddleLeft, White);
            title.LineSpacing = 0.95f;
            title.SetShadow(shade, new Vector2(0f, -3f), 8f);
            var about = Label(card.transform, "for Unity UI (uGUI)", 36f, new Vector2(0f, -60f), new Vector2(560f, 50f), TextAnchor.MiddleLeft, Dim);
            about.SetShadow(shade, new Vector2(0f, -2f), 6f);

            // Hello in four scripts, each in a font that shapes it. Korean and Japanese come from the fallback, in the same weight as the others
            var x = -280f;
            foreach (var (text, font) in new[] { ("مرحبا", _arabic), ("สวัสดี", _thai), ("안녕하세요", _world), ("こんにちは", _world) })
            {
                var hello = Label(card.transform, text, 34f, Vector2.zero, new Vector2(400f, 60f), TextAnchor.MiddleLeft, Mint);
                hello.Font = font;
                hello.SetShadow(shade, new Vector2(0f, -2f), 6f);
                var width = hello.preferredWidth;
                Place(hello.rectTransform, card.transform, new Vector2(x + width * 0.5f, -150f), new Vector2(width + 2f, 60f));
                x += width + 28f;
            }

            MsdfText.EffectTime = 1.5f;
            // Kept 60 px inside the right edge: X crops the sides of the picture a little
            var glow = Label(_root, BannerGlowCharacters, 200f, new Vector2(345f, 10f), new Vector2(520f, 280f), TextAnchor.MiddleCenter, White);
            glow.Font = _bannerGlow;
            glow.Effect = MsdfEffect.Aurora;
            glow.GlowWidth = 56f;
        }

        // ── Building blocks ─────────────────────────────────────

        static void NewScene(int w = W, int h = H)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            (_w, _h) = (w, h);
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
            scaler.referenceResolution = new Vector2(_w, _h);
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
            var target = new RenderTexture(_w, _h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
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
            var image = new Texture2D(_w, _h, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, _w, _h), 0, 0);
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
