using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zaffre.UI;
using Zaffre.UI.EditorTools;
using Object = UnityEngine.Object;

namespace Tests
{
    /// <summary>Shaping, right to left text, line breaks of other scripts, sprites, links and style sheets.</summary>
    public sealed class MsdfShapingTests
    {
        const string Folder = "Assets/Tests/TempShaping", Fonts = "Assets/Demo/Fonts/";
        const string ArabicFile = Fonts + "NotoSansArabic-Regular.ttf", ThaiFile = Fonts + "NotoSansThai-Regular.ttf", InterFile = Fonts + "Inter-Regular.otf";
        const string LevelUpFile = Fonts + "LevelUp-Bold.ttf";

        Stage _stage;
        MsdfFont _arabic, _thai, _inter, _levelUp;

        [OneTimeSetUp]
        public void Bake()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets/Tests", "TempShaping");
            _arabic = BakeCopy(ArabicFile, MsdfCharset.Ascii | MsdfCharset.Arabic);
            _thai = BakeCopy(ThaiFile, MsdfCharset.Ascii | MsdfCharset.Thai);
            _inter = BakeCopy(InterFile, MsdfCharset.Ascii | MsdfCharset.Latin | MsdfCharset.Cyrillic);
            _levelUp = BakeCopy(LevelUpFile, MsdfCharset.Ascii);
        }

        static MsdfFont BakeCopy(string file, MsdfCharset charset)
        {
            var path = $"{Folder}/{Path.GetFileName(file)}";
            Assert.IsTrue(AssetDatabase.CopyAsset(file, path));
            return MsdfFontBaker.CreateAndBake(path, (_, settings) =>
            {
                settings.charset = charset;
                settings.compress = true;
            });
        }

        [OneTimeTearDown]
        public void CleanUp() => AssetDatabase.DeleteAsset(Folder);

        [SetUp]
        public void SetUp() => _stage = new Stage();

        [TearDown]
        public void TearDown()
        {
            MsdfStyleSheet.Default = null;
            _stage.Dispose();
        }

        MsdfText Text(MsdfFont font, string text, float size = 20f, float width = 200f)
        {
            var t = _stage.Add<MsdfText>(_stage.Root, width, 200f);
            t.Font = font;
            t.Text = text;
            t.FontSize = size;
            t.Alignment = TextAnchor.MiddleCenter;
            return t;
        }

        static int UnitsPerEm(string file) => new SfntFont(File.ReadAllBytes(file)).UnitsPerEm;

        /// <summary>The first character of each line.</summary>
        static List<int> LineStarts(MsdfText text)
        {
            var placed = text.PlacedGlyphs();
            return placed.GroupBy(p => p.Line).Select(line => line.Min(p => p.Char)).ToList();
        }

        // ── Shaping, against CoreText ───────────────────────────

        // From CoreText of macOS, which shapes with the same tables on its own: glyph, x and y in font units, from the left
        [TestCase(ArabicFile, "السلام عليكم", "77 0 0;60 562 0;318 1109 -5;18 1070 0;70 1443 0;49 1743 0;3 2246 0;74 2506 0;11 2990 0;71 3369 0;36 3589 0;72 4439 0;8 4699 0")]
        [TestCase(ArabicFile, "مرحبا بالعالم", "77 0 0;72 562 0;9 822 0;48 1113 0;72 1634 0;9 1894 0;316 2216 -3;19 2185 0;3 2454 0;9 2714 0;316 3099 -3;16 3005 0;27 3348 0;31 3897 0;79 4293 0")]
        [TestCase(ArabicFile, "كَتَبَ", "370 325 -160;316 387 -23;15 0 0;370 1122 27;287 1147 -180;18 1093 0;370 1506 158;61 1466 0")]
        [TestCase(ArabicFile, "لأ", "297 -6 50;10 0 0;73 363 0")]
        [TestCase(ThaiFile, "น้ำ ที่", "71 0 0;59 613 0;49 584 0;86 613 0;111 1019 0;117 1279 0;94 1885 0;44 1885 0")]
        [TestCase(ThaiFile, "ภาษาไทย", "79 0 0;86 603 0;107 1009 0;86 1649 0;88 2055 0;117 2359 0;136 2968 0")]
        [TestCase(ThaiFile, "ปู่ ญู่", "80 0 0;103 591 0;43 606 0;111 605 0;138 865 0;103 1746 0;42 1764 0")]
        [TestCase(ThaiFile, "ป้ำ", "80 0 0;60 606 0;49 401 0;86 605 0")]
        [TestCase(InterFile, "AVATAR Tokyo", "2 0 0;453 1712 0;2 3440 0;409 5104 0;2 6672 0;382 8576 0;1682 10376 0;409 11168 0;775 12752 0;715 14432 0;951 15964 0;775 17476 0")]
        [TestCase(InterFile, "Привет, мир", "1989 0 0;832 2032 0;1216 3748 0;1208 5428 0;639 7008 0;1234 8592 0;1404 9840 0;1682 10628 0;1226 11420 0;1216 13532 0;832 15212 0")]
        public void Shaping_MatchesCoreText(string file, string sample, string coreText)
        {
            var font = file == ArabicFile ? _arabic : file == ThaiFile ? _thai : _inter;
            Assert.IsTrue(font.CanShape);
            var text = Text(font, sample, UnitsPerEm(file));
            text.Wrap = false;
            var ours = string.Join(";", text.PlacedGlyphs().Select(p => $"{p.Id} {Mathf.RoundToInt(p.X)} {Mathf.RoundToInt(p.Y)}"));
            var want = coreText.Split(';').Select(g => g.Split(' ').Select(int.Parse).ToArray()).ToArray();
            var got = ours.Split(';').Select(g => g.Split(' ').Select(int.Parse).ToArray()).ToArray();
            Assert.AreEqual(want.Length, got.Length, $"CoreText {coreText}\nours     {ours}");
            for (var i = 0; i < want.Length; i++)
            {
                Assert.AreEqual(want[i][0], got[i][0], $"glyph {i}\nCoreText {coreText}\nours     {ours}");
                Assert.AreEqual(want[i][1], got[i][1], 1f, $"x of glyph {i}\nCoreText {coreText}\nours     {ours}");
                Assert.AreEqual(want[i][2], got[i][2], 1f, $"y of glyph {i}\nCoreText {coreText}\nours     {ours}");
            }
        }

        [Test]
        public void Bake_AddsTheGlyphsThatTheFontMakes()
        {
            // Arabic letters have up to four forms, and the font breaks some into a body and dots
            Assert.Greater(_arabic.GlyphCount, _arabic.CharacterCount);
            Assert.IsTrue(_arabic.HasCharacter(0x0628));
            Assert.IsFalse(_arabic.HasCharacter('A'), "Noto Sans Arabic has no Latin letters");
        }

        [Test]
        public void Ligatures_ThatTheScriptNeeds_StayWhenLigaturesAreOff()
        {
            var text = Text(_arabic, "لا", UnitsPerEm(ArabicFile));
            var on = text.PlacedGlyphs().Select(p => p.Id).ToArray();
            text.Ligatures = false;
            CollectionAssert.AreEqual(on, text.PlacedGlyphs().Select(p => p.Id).ToArray());
        }

        // ── Right to left ───────────────────────────────────────

        static string Visual(string text, int direction = -1)
        {
            var codes = text.Select(c => (int)c).ToArray();
            var levels = new byte[codes.Length];
            var order = new int[codes.Length];
            MsdfBidi.Resolve(codes, codes.Length, direction, levels);
            MsdfBidi.Reorder(levels, order, codes.Length);
            return new string(order.Select(i => text[i]).ToArray());
        }

        // Hebrew letters stand for any right to left text
        [TestCase("abc אבג def", "abc גבא def")]
        [TestCase("אבג abc דהו", "והד abc גבא")]
        [TestCase("אבג 123 דהו", "והד 123 גבא")]
        [TestCase("abc (אבג) def", "abc (גבא) def")]
        [TestCase("א(ב)ג", "ג)ב(א")]
        // After Arabic letters, numbers are Arabic numbers, and the percent sign goes to their left
        [TestCase("عدد 12.5%", "%12.5 ددع")]
        [TestCase("he said \"שלום!\"", "he said \"םולש!\"")]
        public void Bidi_OrdersTheLine(string logical, string visual) => Assert.AreEqual(visual, Visual(logical));

        [Test]
        public void Bidi_DirectionCanBeSet()
        {
            Assert.AreEqual("abc גבא", Visual("abc אבג", 0));
            Assert.AreEqual("גבא abc", Visual("abc אבג", 1));
            // Isolates: the name stays whole, in its own direction
            Assert.AreEqual("abc \u2067גבא\u2069 def", Visual("abc \u2067אבג\u2069 def"));
            // The isolate marks themselves go the way of the paragraph
            Assert.AreEqual("והד \u2069abc def\u2066 גבא", Visual("אבג \u2066abc def\u2069 דהו"));
        }

        [Test]
        public void RightToLeft_StartsAtTheRight_AndMirrorsBrackets()
        {
            // The first letter is Hebrew, so the paragraph is right to left: it ends at the left. The brackets take the direction around them
            var text = Text(_levelUp, "שלום (abc)", 20f);
            text.Wrap = false;
            var chars = text.ReadCharacters();
            string Order() => new(text.PlacedGlyphs().Where(p => !char.IsWhiteSpace(chars[p.Char])).Select(p => chars[p.Char]).ToArray());
            Assert.AreEqual(")abc(םולש", Order());
            text.Direction = MsdfDirection.LeftToRight;
            Assert.AreEqual("םולש(abc)", Order());

            // In right to left runs brackets are mirrored: the bracket that closes is drawn as one that opens, at the left
            text.Direction = MsdfDirection.Auto;
            var placed = text.PlacedGlyphs();
            Assert.IsTrue(_levelUp.TryCharacter('(', out var open));
            Assert.AreEqual(')', chars[placed.First(p => "()".Contains(chars[p.Char])).Char]);
            Assert.AreEqual(open, placed.First(p => "()".Contains(chars[p.Char])).Id, "drawn as (");
            Assert.AreEqual(1, placed.Count(p => p.Id == open));
        }

        [Test]
        public void Arabic_FromTheFallback_TakesThePresentationForms()
        {
            // LevelUp has no Arabic: the fallback draws it, with the forms of the letters and LAM ALEF as one character
            var text = Text(_levelUp, "سلام", 20f);
            CollectionAssert.AreEqual(new[] { 0xFEE1, 0xFEFC, 0xFEB3 }, text.PlacedGlyphs().Select(p => p.Id).ToArray());
        }

        [Test]
        public void Arabic_IsNotSpacedOut()
        {
            var text = Text(_arabic, "سلام", 40f);
            text.Wrap = false;
            var width = text.preferredWidth;
            text.LetterSpacing = 0.5f;
            Assert.AreEqual(width, text.preferredWidth, 0.01f);
        }

        // ── Line breaks ─────────────────────────────────────────

        [Test]
        public void Thai_BreaksAtZeroWidthSpaces()
        {
            const string words = "สวัสดีครับ\u200Bขอบคุณมาก";
            var text = Text(_thai, words, 20f);
            text.Wrap = false;
            var whole = text.preferredWidth;
            text.Wrap = true;
            text.rectTransform.sizeDelta = new Vector2(whole * 0.7f, 200f);
            CollectionAssert.AreEqual(new[] { 0, words.IndexOf('\u200B') + 1 }, LineStarts(text));
        }

        [Test]
        public void Thai_WithoutSpaces_NeverBreaksInsideACharacter()
        {
            const string words = "สวัสดีครับขอบคุณมากที่สุด";
            var text = Text(_thai, words, 20f);
            text.rectTransform.sizeDelta = new Vector2(55f, 200f);
            var starts = LineStarts(text);
            Assert.Greater(starts.Count, 3);
            foreach (var start in starts.Skip(1))
                Assert.IsFalse(MsdfScripts.IsGlued(words[start], words[start - 1]), $"line starts with {words[start]}");
        }

        [Test]
        public void Japanese_BreaksBetweenCharacters_ButNotBeforePunctuation()
        {
            const string sentence = "あいうえお。かきくけこ「さしすせそ」";
            var text = Text(_levelUp, sentence, 20f);
            Assert.IsTrue(_levelUp.TryGlyph('あ', out var kana));
            for (var room = 3; room <= 8; room++)
            {
                text.rectTransform.sizeDelta = new Vector2(kana.Advance * 20f * (room + 0.5f), 200f);
                var starts = LineStarts(text);
                Assert.Greater(starts.Count, 1);
                foreach (var start in starts.Skip(1))
                {
                    Assert.AreNotEqual('。', sentence[start]);
                    Assert.AreNotEqual('」', sentence[start]);
                    Assert.AreNotEqual('「', sentence[start - 1]);
                }
            }
        }

        // ── Sprites ─────────────────────────────────────────────

        MsdfSpriteSheet Sheet()
        {
            var texture = new Texture2D(64, 32, TextureFormat.RGBA32, false) { name = "Sprites" };
            texture.SetPixels(Enumerable.Range(0, 64 * 32).Select(i => i % 64 < 32 ? Color.red : Color.green).ToArray());
            texture.Apply();
            var red = Sprite.Create(texture, new Rect(0, 0, 32, 32), Vector2.zero);
            red.name = "red";
            var green = Sprite.Create(texture, new Rect(32, 0, 32, 32), Vector2.zero);
            green.name = "green";
            var sheet = ScriptableObject.CreateInstance<MsdfSpriteSheet>();
            sheet.SetSprites(new[] { red, green });
            return sheet;
        }

        static int SpriteQuads(MsdfText text)
        {
            Canvas.ForceUpdateCanvases();
            var uv = new List<Vector4>();
            text.canvasRenderer.GetMesh().GetUVs(0, uv);
            return uv.Count(v => v.y >= 2f) / 4;
        }

        [Test]
        public void Sprites_AreDrawnInTheLine_WithTheTextInOneMaterial()
        {
            var sheet = Sheet();
            try
            {
                var text = Text(_levelUp, "A<sprite=red>B<sprite name=\"green\" tint=1><sprite=1><sprite=nope>", 40f);
                text.Wrap = false;
                Assert.AreEqual(0, SpriteQuads(text), "without a sheet they are plain text");
                text.Sprites = sheet;
                Assert.AreEqual(3, SpriteQuads(text));
                StringAssert.EndsWith("<sprite=nope>", text.ReadCharacters());

                var other = Text(_levelUp, "<sprite=green>", 40f);
                other.Sprites = sheet;
                Canvas.ForceUpdateCanvases();
                Assert.AreSame(text.materialForRendering, other.materialForRendering, "texts with the same font and sheet batch together");
                Assert.AreSame(sheet.Texture, text.materialForRendering.GetTexture("_MsdfSpriteTex"));

                // A sprite is as tall as the text, with its middle where the middle of capitals is, and keeps its colors
                text.Text = "<sprite=red>";
                other.gameObject.SetActive(false);
                Canvas.ForceUpdateCanvases();
                var mesh = text.canvasRenderer.GetMesh();
                Assert.AreEqual(40f, mesh.bounds.size.y, 0.01f);
                Assert.AreEqual(40f, mesh.bounds.size.x, 0.01f);
                var baseline = mesh.bounds.center.y - 40f * 0.35f;
                _stage.Render();
                var red = _stage.Pixel(0f, mesh.bounds.center.y);
                Assert.Greater(red.r, 0.9f);
                Assert.Less(Mathf.Max(red.g, red.b), 0.1f);
                Assert.AreEqual(0f, _stage.At(0f, mesh.bounds.max.y + 2f), 0.01f);
                Assert.AreEqual(0f, _stage.At(-22f, mesh.bounds.center.y), 0.01f);
                Assert.Less(baseline, mesh.bounds.center.y);
            }
            finally
            {
                Object.DestroyImmediate(sheet);
            }
        }

        // ── Links ───────────────────────────────────────────────

        [Test]
        public void Links_AreFoundUnderThePointer()
        {
            // A text in a button: clicks on links go to the links, the others to the button
            var panel = _stage.Add<Image>(_stage.Root, 200f, 200f);
            var button = panel.gameObject.AddComponent<Button>();
            var pressed = 0;
            button.onClick.AddListener(() => pressed++);
            var text = Text(_levelUp, "<link=one>AAAA</link> BBBBBB <link=\"two\">CCCC</link>", 20f);
            text.transform.SetParent(panel.transform, false);
            text.Wrap = false;
            CollectionAssert.AreEqual(new[] { "one", "two" }, text.Links);
            var found = new List<string>();
            var first = float.NaN;
            for (var x = -100f; x < 100f; x += 1f)
                if (text.TryGetLinkAt(new Vector2(x, 0f), out var link))
                {
                    if (found.Count == 0 || found[^1] != link)
                        found.Add(link);
                    if (float.IsNaN(first))
                        first = x;
                }
            CollectionAssert.AreEqual(new[] { "one", "two" }, found);
            Assert.IsFalse(text.TryGetLinkAt(new Vector2(0f, 0f), out _), "BBBBBB in the middle is no link");
            Assert.IsFalse(text.TryGetLinkAt(new Vector2(first + 2f, 60f), out _), "above the line");

            var links = text.gameObject.AddComponent<MsdfLinks>();
            var clicked = new List<string>();
            links.Clicked.AddListener(clicked.Add);
            var raycaster = _stage.Root.gameObject.AddComponent<GraphicRaycaster>();
            var camera = Object.FindFirstObjectByType<Camera>();
            void Click(float x)
            {
                var point = (Vector2)camera.WorldToScreenPoint(text.rectTransform.TransformPoint(new Vector3(x, 0f)));
                links.OnPointerClick(new PointerEventData(null) { position = point, pressPosition = point, pointerPressRaycast = new RaycastResult { module = raycaster } });
            }
            Click(first + 2f);
            CollectionAssert.AreEqual(new[] { "one" }, clicked);
            Assert.AreEqual(0, pressed);
            Click(0f);
            CollectionAssert.AreEqual(new[] { "one" }, clicked);
            Assert.AreEqual(1, pressed);
        }

        // ── Style sheets ────────────────────────────────────────

        static (Vector3[] vertices, Color32[] colors) Mesh(MsdfText text)
        {
            Canvas.ForceUpdateCanvases();
            var mesh = text.canvasRenderer.GetMesh();
            return (mesh.vertices, mesh.colors32);
        }

        [Test]
        public void StyleSheets_StandForTheirTags()
        {
            var sheet = ScriptableObject.CreateInstance<MsdfStyleSheet>();
            try
            {
                sheet.Set("Title", "<b><color=#ff0000><size=150%>");
                sheet.Set("Quote", "<i><style=Title>", "</style></i>");
                var styled = Text(_levelUp, "<style=Title>Hi</style> there <style=quote>you</style>", 20f);
                var plain = Text(_levelUp, "<b><color=#ff0000><size=150%>Hi</size></color></b> there <i><b><color=#ff0000><size=150%>you</size></color></b></i>", 20f);
                styled.StyleSheet = sheet;
                var (vertices, colors) = Mesh(plain);
                var (styledVertices, styledColors) = Mesh(styled);
                CollectionAssert.AreEqual(vertices, styledVertices);
                CollectionAssert.AreEqual(colors, styledColors);

                // Without a sheet of its own, a text takes the default one. Unknown names are plain text
                styled.StyleSheet = null;
                Assert.AreEqual("Hi there you", styled.ReadCharacters().Replace("<style=Title>", "").Replace("</style>", "").Replace("<style=quote>", ""));
                MsdfStyleSheet.Default = sheet;
                styled.SetAllDirty();
                Assert.AreEqual("Hi there you", styled.ReadCharacters());
                styled.Text = "<style=Nope>Hi</style>";
                Assert.AreEqual("<style=Nope>Hi</style>", styled.ReadCharacters());
                styled.Text = "<noparse><style=Title></noparse>Hi";
                Assert.AreEqual("<style=Title>Hi", styled.ReadCharacters());
            }
            finally
            {
                Object.DestroyImmediate(sheet);
            }
        }

        // ── Fonts baked before 0.3 ──────────────────────────────

        [Test]
        public void OldFonts_StillDrawText_WithoutShaping()
        {
            var old = AssetDatabase.LoadAssetAtPath<MsdfFont>(Fonts + "LevelUp-Bold MSDF.asset");
            Assert.IsFalse(old.CanShape, "baked before glyph indices: no layout tables");
            var text = Text(old, "Hello", 20f);
            var placed = text.PlacedGlyphs();
            CollectionAssert.AreEqual("Hello".Select(c => (int)c).ToArray(), placed.Select(p => p.Id).ToArray());
            Assert.IsTrue(placed.Zip(placed.Skip(1), (a, b) => b.X > a.X).All(x => x));
        }
    }
}
