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
        const string Folder = "Assets/Tests/Temp", FontFile = "Assets/Demo/Fonts/LevelUp-Bold.ttf";

        Stage _stage;
        MsdfFont _font, _sharp;

        [OneTimeSetUp]
        public void Bake()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets/Tests", "Temp");
            _font = BakeCopy("Single", true);
            _sharp = BakeCopy("Multi", false);
        }

        static MsdfFont BakeCopy(string name, bool compress)
        {
            var path = $"{Folder}/{name}.ttf";
            Assert.IsTrue(AssetDatabase.CopyAsset(FontFile, path));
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
        public void TearDown() => _stage.Dispose();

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
            var font = new SfntFont(System.IO.File.ReadAllBytes(FontFile));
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
            var want = (float)System.Math.Abs(area * pixels * pixels);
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
    }
}
