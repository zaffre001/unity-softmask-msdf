using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Zaffre.UI;
using Zaffre.UI.EditorTools;

namespace Tests
{
    public sealed class MsdfTextTests
    {
        const string Folder = "Assets/Tests/Temp", FontFile = "Assets/Demo/Fonts/LevelUp-Bold.ttf", KerningFontFile = "Assets/Demo/Fonts/Inter-Regular.otf";

        Stage _stage;
        MsdfFont _font, _sharp, _kerned;

        [OneTimeSetUp]
        public void Bake()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets/Tests", "Temp");
            _font = BakeCopy("Single", true);
            _sharp = BakeCopy("Multi", false);
            _kerned = BakeCopy("Kerned", false, KerningFontFile);
        }

        static MsdfFont BakeCopy(string name, bool compress, string file = FontFile)
        {
            var path = $"{Folder}/{name}{Path.GetExtension(file)}";
            Assert.IsTrue(AssetDatabase.CopyAsset(file, path));
            return MsdfFontBaker.CreateAndBake(path, (_, settings) =>
            {
                settings.charset = MsdfCharset.Ascii;
                settings.extra = "가나다라마바사 ";
                settings.compress = compress;
            });
        }

        [OneTimeTearDown]
        public void CleanUp() => AssetDatabase.DeleteAsset(Folder);

        [SetUp]
        public void SetUp() => _stage = new Stage();

        [TearDown]
        public void TearDown()
        {
            MsdfText.EffectTime = null;
            _stage.Dispose();
        }

        MsdfText Text(Transform parent, string text, float size, float width = 200f, float height = 200f)
        {
            var t = _stage.Add<MsdfText>(parent, width, height);
            t.Font = _font;
            t.Text = text;
            t.FontSize = size;
            t.Alignment = TextAnchor.MiddleCenter;
            return t;
        }

        [Test]
        public void Bake_HoldsTheChosenCharacters()
        {
            Assert.AreEqual(95 + 7, _font.GlyphCount);
            Assert.IsTrue(_font.TryGlyph('A', out var a));
            Assert.IsFalse(a.IsFallback);
            Assert.Greater(a.Plane.height, 0.5f);
            Assert.IsTrue(_font.TryGlyph(' ', out var space));
            Assert.Greater(space.Advance, 0f);
            Assert.AreEqual(0f, space.Plane.width);
        }

        [Test]
        public void CharactersThatWereNotBaked_ComeFromTheFallback()
        {
            Assert.IsTrue(_font.TryGlyph('하', out var glyph));
            Assert.IsTrue(glyph.IsFallback);
            Text(_stage.Root, "하", 120f).color = Color.white;
            _stage.Render();
            Assert.Greater(_stage.Sum(new Rect(-60f, -60f, 120f, 120f)), 500f);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Picture_MatchesTheOutlineOfTheFont(bool compressed)
        {
            var text = Text(_stage.Root, "A", 160f);
            text.Font = compressed ? _font : _sharp;
            _stage.Render();

            // The same glyph filled from the outline: the area must agree
            var font = new SfntFont(File.ReadAllBytes(FontFile));
            var shape = font.Outline(font.GlyphIndex('A'));
            var area = 0.0;
            foreach (var contour in shape.Contours)
            foreach (var edge in contour.Edges)
            {
                const int steps = 32;
                for (var i = 0; i < steps; i++)
                    area += V2.Cross(edge.Point((double)i / steps), edge.Point((i + 1.0) / steps)) * 0.5;
            }
            var pixels = 160.0 / font.UnitsPerEm;
            var want = (float)Math.Abs(area * pixels * pixels);
            Assert.AreEqual(want, _stage.Sum(new Rect(-100f, -100f, 200f, 200f)), want * 0.01f);
        }

        [Test]
        public void Wrap_BreaksAtSpacesOrBetweenCharacters()
        {
            var text = Text(_stage.Root, "가나다 라마바사", 20f);
            var one = text.preferredHeight;
            Assert.IsTrue(_font.TryGlyph('가', out var glyph));
            // Room for five characters: a whole word moves down, or the line fills up. Two lines either way
            text.rectTransform.sizeDelta = new Vector2(glyph.Advance * 20f * 5.5f, 200f);
            var two = text.preferredHeight;
            Assert.Greater(two, one * 1.5f);
            text.LineBreak = MsdfLineBreak.Character;
            Assert.AreEqual(two, text.preferredHeight, 0.01f);
            // Room for two: 가나/다/라마/바사 against 가나/다 라/마바/사 or less
            text.rectTransform.sizeDelta = new Vector2(glyph.Advance * 20f * 2.7f, 200f);
            var characters = text.preferredHeight;
            text.LineBreak = MsdfLineBreak.Word;
            Assert.GreaterOrEqual(text.preferredHeight, characters);
            text.Wrap = false;
            Assert.AreEqual(one, text.preferredHeight, 0.01f);
        }

        [Test]
        public void Styles_ShareOneMaterial_AlsoUnderASoftMask()
        {
            var panel = _stage.Add<Image>(_stage.Root, 200f, 200f);
            for (var i = 0; i < 6; i++)
            {
                var t = Text(panel.transform, "Aa 하" + i, 30f);
                t.color = Color.HSVToRGB(i / 6f, 1f, 1f);
                t.OutlineWidth = i * 0.5f;
                if (i % 2 == 0)
                    t.SetShadow(Color.red, new Vector2(1f, -1f), i);
                t.Effect = (MsdfEffect)(i % 3);
                t.Text += "<b>b</b><i>i</i><u>u</u><s>s</s><color=red>c</color><size=50%>z</size>";
            }
            var texts = panel.GetComponentsInChildren<MsdfText>();
            Assert.AreEqual(1, texts.Select(t => t.materialForRendering).Distinct().Count());
            Assert.AreSame(_font.Material, texts[0].materialForRendering);

            panel.gameObject.AddComponent<SoftMask>();
            Assert.AreEqual(1, texts.Select(t => t.materialForRendering).Distinct().Count());
            Assert.AreNotSame(_font.Material, texts[0].materialForRendering);
        }

        [Test]
        public void SoftMask_CutsTheText()
        {
            var panel = _stage.Add<Image>(_stage.Root, 200f, 200f);
            panel.color = Color.black;
            Text(panel.transform, "MMMM\nMMMM\nMMMM\nMMMM", 60f);
            _stage.Render();
            Rect left = new(-100f, -100f, 100f, 200f), right = new(0f, -100f, 100f, 200f);
            var before = _stage.Sum(left);
            Assert.Greater(before, 2000f);

            var mask = panel.gameObject.AddComponent<SoftMask>();
            mask.Radius = 0f;
            panel.rectTransform.sizeDelta = new Vector2(100f, 200f);
            panel.rectTransform.anchoredPosition = new Vector2(-50f, 0f);
            foreach (RectTransform child in panel.transform)
                child.anchoredPosition = new Vector2(50f, 0f);
            _stage.Render();
            Assert.AreEqual(before, _stage.Sum(left), before * 0.02f);
            Assert.AreEqual(0f, _stage.Sum(right), 1f);
        }

        [Test]
        public void Outline_GrowsByItsWidth_UpToTheRange()
        {
            var text = Text(_stage.Root, "I", 100f);
            float Width()
            {
                _stage.Render();
                var sum = 0f;
                for (var x = -99.5f; x < 100f; x++)
                    sum += _stage.At(x, 0f);
                return sum;
            }
            text.OutlineColor = Color.white;
            var plain = Width();
            text.OutlineWidth = 5f;
            Assert.AreEqual(plain + 10f, Width(), 0.5f);
            text.OutlineWidth = 1000f;
            Assert.That(Width(), Is.InRange(plain + 10f, plain + 2f * text.MaxOutline + 1f));
        }

        [Test]
        public void Quads_AreOnlyAsWideAsTheirLayer()
        {
            var text = Text(_stage.Root, "I", 100f);
            float Width()
            {
                Canvas.ForceUpdateCanvases();
                return text.canvasRenderer.GetMesh().bounds.size.x;
            }
            var plain = Width();
            (text.Effect, text.GlowWidth) = (MsdfEffect.Aurora, 0f);
            Assert.AreEqual(plain, Width(), 0.01f, "a fill needs no more room");
            text.GlowWidth = 2f;
            Assert.AreEqual(plain + 4f, Width(), 0.01f);
            text.GlowWidth = 1000f;
            Assert.That(Width(), Is.InRange(plain + 4f, plain + 2f * text.MaxOutline));
        }

        // ── Kerning ─────────────────────────────────────────────

        // The numbers are from CoreText of macOS, which reads the same table on its own (font units, 2816 to the em)
        [TestCase('A', 'V', -192)]
        [TestCase('T', 'o', -224)]
        [TestCase('L', 'T', -272)]
        [TestCase('H', 'H', 0)]
        public void Kerning_IsTheOneOfTheFont(char first, char second, int units)
        {
            var reader = new SfntFont(File.ReadAllBytes(KerningFontFile));
            Assert.AreEqual(units, reader.Kerning(reader.GlyphIndex(first), reader.GlyphIndex(second)));
            Assert.AreEqual((float)units / reader.UnitsPerEm, _kerned.Kerning(first, second), 1e-6f);

            var text = Text(_stage.Root, $"{first}{second}", 100f);
            text.Font = _kerned;
            var on = text.preferredWidth;
            text.Kerning = false;
            Assert.AreEqual(units * 100f / reader.UnitsPerEm, on - text.preferredWidth, 0.01f);
        }

        [Test]
        public void Kerning_IsReadFromTheOldTableToo()
        {
            // This font has no kerning. A kern table with one pair takes the place of its GSUB table
            var data = File.ReadAllBytes(FontFile).ToList();
            var plain = new SfntFont(data.ToArray());
            int a = plain.GlyphIndex('A'), v = plain.GlyphIndex('V');
            Assert.AreEqual(0, plain.Kerning(a, v));
            Assert.IsFalse(_font.HasKerning);

            var at = Enumerable.Range(0, 20).Select(i => 12 + i * 16).First(i => data[i] == 'G' && data[i + 1] == 'S');
            while (data.Count % 4 != 0)
                data.Add(0);
            var start = data.Count;
            foreach (var value in new[] { 0, 1, 0, 20, 1, 1, 6, 0, 0, a, v, -150 })
            {
                data.Add((byte)(value >> 8));
                data.Add((byte)value);
            }
            var record = new[] { (byte)'k', (byte)'e', (byte)'r', (byte)'n', (byte)0, (byte)0, (byte)0, (byte)0 }
                .Concat(new[] { start, data.Count - start }.SelectMany(n => new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n })).ToArray();
            for (var i = 0; i < record.Length; i++)
                data[at + i] = record[i];

            var kerned = new SfntFont(data.ToArray());
            Assert.AreEqual(-150, kerned.Kerning(a, v));
            Assert.AreEqual(0, kerned.Kerning(v, a));
        }

        // ── Rich text ───────────────────────────────────────────

        float Width(string text)
        {
            var t = Text(_stage.Root, text, 40f);
            var width = t.preferredWidth;
            UnityEngine.Object.DestroyImmediate(t.gameObject);
            return width;
        }

        [TestCase("<i>A</i>B", "AB")]
        [TestCase("<color=#f00>A</color>B", "AB")]
        [TestCase("<#ff0000>A</color>B", "AB")]
        [TestCase("<COLOR=\"red\">A</COLOR>B", "AB")]
        [TestCase("<alpha=#80>A</alpha>B", "AB")]
        [TestCase("<u><s>A</u></s>B</i></size>", "AB")]
        [TestCase("A<size=20></size>B", "AB")]
        [TestCase("<noparse><i></noparse>", "<i >", TestName = "Noparse keeps tags")]
        public void Tags_AreNotDrawn(string tagged, string plain)
        {
            // "<i >" is not a tag, and a space is as wide as the font says
            var space = plain.Contains(' ') ? Width("i >") - Width("i>") : 0f;
            Assert.AreEqual(Width(plain) - space, Width(tagged), 0.01f);
        }

        [TestCase("a < b > c")]
        [TestCase("<>")]
        [TestCase("<")]
        [TestCase("<b=1>")]
        [TestCase("<size=big>")]
        [TestCase("<size>")]
        [TestCase("<color=#12>")]
        [TestCase("<color=ff0000>")]
        [TestCase("<sprite=1>")]
        [TestCase("<alpha=80>")]
        public void EverythingElse_IsPlainText(string text)
        {
            var t = Text(_stage.Root, text, 40f);
            var width = t.preferredWidth;
            t.RichText = false;
            Assert.AreEqual(t.preferredWidth, width, 0.01f);
        }

        [Test]
        public void Size_ChangesTheWidthAndTheHeightOfItsLine()
        {
            Assert.AreEqual(Width("A") * 1.5f, Width("<size=150%>A</size>"), 0.01f);
            Assert.AreEqual(Width("A") * 1.5f, Width("<size=60>A</size>"), 0.01f);
            Assert.AreEqual(Width("A") * 1.5f, Width("<size=+20>A</size>"), 0.01f);
            var text = Text(_stage.Root, "A<br>A\nA", 40f);
            var same = text.preferredHeight;
            text.Text = "A<br><size=200%>A</size>\nA";
            Assert.AreEqual(same + _font.LineHeight * 40f, text.preferredHeight, 0.01f);
        }

        static Color32[] Colors(MsdfText text)
        {
            Canvas.ForceUpdateCanvases();
            // Four corners each
            return text.canvasRenderer.GetMesh().colors32.Where((_, i) => i % 4 == 0).ToArray();
        }

        [Test]
        public void Colors_GoToTheFace_AndOutlinesOnlyFade()
        {
            var text = Text(_stage.Root, "A<#ff0000>B<#00ff0080>C</color>D</color><alpha=#40>E", 30f);
            text.color = new Color(0f, 0f, 1f);
            Color32 blue = new(0, 0, 255, 255), red = new(255, 0, 0, 255), green = new(0, 255, 0, 128);
            CollectionAssert.AreEqual(new[] { blue, red, green, red, new Color32(0, 0, 255, 64) }, Colors(text));

            text.OutlineWidth = 1f;
            text.OutlineColor = Color.black;
            CollectionAssert.AreEqual(new byte[] { 255, 255, 128, 255, 64 }, Colors(text).Take(5).Select(c => c.a));
            Assert.IsTrue(Colors(text).Take(5).All(c => c.r == 0 && c.g == 0 && c.b == 0));
        }

        [Test]
        public void BoldAndItalic_ChangeThePicture()
        {
            float Ink(string text)
            {
                var t = Text(_stage.Root, text, 150f);
                _stage.Render();
                UnityEngine.Object.DestroyImmediate(t.gameObject);
                return _stage.Sum(new Rect(-100f, -100f, 200f, 200f));
            }
            var plain = Ink("I");
            Assert.Greater(Ink("<b>I</b>"), plain * 1.1f);
            Assert.AreEqual(plain, Ink("<i>I</i>"), plain * 0.02f, "leaning keeps the area");
        }

        [Test]
        public void Underline_RunsUnderTheWordsAndTheSpaces()
        {
            var text = Text(_stage.Root, "I I", 80f);
            text.Alignment = TextAnchor.MiddleCenter;
            _stage.Render();
            var width = text.preferredWidth;
            // The middle of the line is 0.13 below the baseline
            var height = (_font.Ascender - _font.Descender) * 80f;
            var y = height * 0.5f - _font.Ascender * 80f - 0.13f * 80f;
            Assert.AreEqual(0f, _stage.At(0f, y), 0.01f);
            text.Text = "<u>I I</u>";
            Assert.AreEqual(width, text.preferredWidth, 0.01f);
            _stage.Render();
            for (var x = -width * 0.5f + 2f; x < width * 0.5f - 2f; x += 4f)
                Assert.AreEqual(1f, _stage.At(x, y), 0.02f, $"x = {x}");
            Assert.AreEqual(0f, _stage.At(-width * 0.5f - 3f, y), 0.02f);
            text.Text = "<s>I I</s>";
            _stage.Render();
            Assert.AreEqual(0f, _stage.At(0f, y), 0.01f);
            Assert.AreEqual(1f, _stage.At(0f, y + (0.13f + 0.3f) * 80f), 0.02f);
        }

        // ── Effects ─────────────────────────────────────────────

        float[] Row(float y) => Enumerable.Range(0, Stage.Size).Select(i => _stage.At(i + 0.5f - Stage.Size * 0.5f, y)).ToArray();

        [TestCase(MsdfEffect.Aurora)]
        [TestCase(MsdfEffect.Hologram)]
        public void Glow_SurroundsTheText_AndFadesOutInsideItsQuad(MsdfEffect effect)
        {
            MsdfText.EffectTime = 1f;
            var text = Text(_stage.Root, "I", 120f);
            text.GlowWidth = 1000f;
            _stage.Render();
            var plain = Row(0f).Sum();
            text.Effect = effect;
            _stage.Render();
            Assert.Greater(Row(0f).Sum(), plain * (effect == MsdfEffect.Aurora ? 1.05f : 0.5f));

            Canvas.ForceUpdateCanvases();
            var quad = text.canvasRenderer.GetMesh().bounds;
            foreach (var x in new[] { quad.min.x + 0.5f, quad.max.x - 0.5f })
                Assert.AreEqual(0f, _stage.At(x, 0f), 0.02f, "no box around the glow");
        }

        [TestCase(MsdfEffect.Aurora)]
        [TestCase(MsdfEffect.Hologram)]
        public void WithoutAGlow_OnlyTheLettersAreFilled(MsdfEffect effect)
        {
            MsdfText.EffectTime = 1f;
            var text = Text(_stage.Root, "I", 120f);
            _stage.Render();
            var plain = Row(0f);
            text.Effect = effect;
            var paleOrGlowing = Colors(text).Length;
            text.GlowWidth = 0f;
            Assert.AreEqual(paleOrGlowing / 2, Colors(text).Length, "one layer less");
            _stage.Render();
            var filled = Row(0f);
            // The hologram moves red and blue one or two pixels aside
            for (var i = 3; i < plain.Length - 3; i++)
                if (plain.Skip(i - 3).Take(7).All(v => v == 0f))
                    Assert.AreEqual(0f, filled[i], 0.01f);
            Assert.AreNotEqual(plain.Sum(), filled.Sum());
        }

        [TestCase(MsdfEffect.Aurora)]
        [TestCase(MsdfEffect.Hologram)]
        public void Effects_MoveAndRepeat(MsdfEffect effect)
        {
            Text(_stage.Root, "MMM", 70f).Effect = effect;
            float[] At(float time)
            {
                MsdfText.EffectTime = time;
                _stage.Render();
                return Enumerable.Range(-30, 60).SelectMany(y => Row(y + 0.5f)).ToArray();
            }
            float Difference(float[] a, float[] b) => a.Zip(b, (x, y) => Mathf.Abs(x - y)).Sum();
            var start = At(0f);
            Assert.Greater(Difference(start, At(2f)), 100f);
            Assert.Less(Difference(start, At(MsdfText.EffectPeriod)), 1f);
        }

        [Test]
        public void SoftMask_CutsTheGlow()
        {
            MsdfText.EffectTime = 1f;
            var panel = _stage.Add<Image>(_stage.Root, 100f, 200f);
            panel.color = Color.black;
            panel.rectTransform.anchoredPosition = new Vector2(-50f, 0f);
            var text = Text(panel.transform, "MMM", 70f);
            text.rectTransform.anchoredPosition = new Vector2(50f, 0f);
            text.Effect = MsdfEffect.Aurora;
            Rect right = new(0f, -100f, 100f, 200f);
            _stage.Render();
            Assert.Greater(_stage.Sum(right), 500f);
            panel.gameObject.AddComponent<SoftMask>().Radius = 0f;
            _stage.Render();
            Assert.AreEqual(0f, _stage.Sum(right), 1f);
        }
    }
}
