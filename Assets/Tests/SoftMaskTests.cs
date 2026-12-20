using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Zaffre.UI;

namespace Tests
{
    public sealed class SoftMaskTests
    {
        Stage _stage;
        Image _panel;

        [SetUp]
        public void SetUp()
        {
            _stage = new Stage();
            _panel = _stage.Add<Image>(_stage.Root, 160f, 160f);
        }

        [TearDown]
        public void TearDown() => _stage.Dispose();

        SoftMask Mask(Component on, float radius = 0f)
        {
            var mask = on.gameObject.AddComponent<SoftMask>();
            mask.Radius = radius;
            return mask;
        }

        [Test]
        public void AlphaAt_FollowsTheShape()
        {
            var mask = Mask(_panel, SoftMask.Pill);
            Assert.AreEqual(1f, mask.AlphaAt(Vector2.zero));
            Assert.AreEqual(0f, mask.AlphaAt(new Vector2(75f, 75f)), "outside the circle");
            Assert.AreEqual(1f, mask.AlphaAt(new Vector2(75f, 0f)));

            mask.Radius = 0f;
            mask.EdgeBlur = 40f;
            Assert.AreEqual(0.5f, mask.AlphaAt(new Vector2(60f, 0f)), 1e-4f, "half way into the blur");

            mask.EdgeBlur = 0f;
            mask.Inset = 30f;
            mask.Invert = true;
            Assert.AreEqual(0f, mask.AlphaAt(Vector2.zero));
            Assert.AreEqual(1f, mask.AlphaAt(new Vector2(60f, 0f)));
        }

        [Test]
        public void CornerRadii_StartAtTheTopLeftAndGoClockwise()
        {
            var mask = Mask(_panel);
            mask.CornerRadii = new Vector4(80f, 0f, 0f, 0f);
            Assert.AreEqual(0f, mask.AlphaAt(new Vector2(-75f, 75f)));
            Assert.AreEqual(1f, mask.AlphaAt(new Vector2(75f, 75f)));
            Assert.AreEqual(1f, mask.AlphaAt(new Vector2(75f, -75f)));
            Assert.AreEqual(1f, mask.AlphaAt(new Vector2(-75f, -75f)));
        }

        [TestCase(SoftMask.MaskShape.Rectangle, 60f, 0f, 0f, false)]
        [TestCase(SoftMask.MaskShape.Rectangle, 60f, 40f, 0f, false)]
        [TestCase(SoftMask.MaskShape.Ellipse, 0f, 40f, 0f, false)]
        [TestCase(SoftMask.MaskShape.Rectangle, SoftMask.Pill, 0f, 30f, true)]
        public void Picture_MatchesAlphaAt(SoftMask.MaskShape shape, float radius, float blur, float inset, bool invert)
        {
            var mask = Mask(_panel, radius);
            mask.Shape = shape;
            mask.EdgeBlur = blur;
            mask.Inset = inset;
            mask.Invert = invert;
            _stage.Render();
            var compared = 0;
            for (var y = -75.5f; y < 80f; y += 5f)
            for (var x = -75.5f; x < 80f; x += 5f)
            {
                var want = mask.AlphaAt(new Vector2(x, y));
                // AlphaAt has no one-pixel edge: skip points where it changes within two pixels
                if (blur == 0f && (mask.AlphaAt(new Vector2(x - 2f, y)) != want || mask.AlphaAt(new Vector2(x + 2f, y)) != want ||
                                   mask.AlphaAt(new Vector2(x, y - 2f)) != want || mask.AlphaAt(new Vector2(x, y + 2f)) != want))
                    continue;
                compared++;
                Assert.AreEqual(want, _stage.At(x, y), 0.05f, $"at {x}, {y}");
            }
            Assert.Greater(compared, 500);
        }

        [Test]
        public void Children_ShareOneMaterial_AndGetTheirOwnBackWhenTheMaskIsOff()
        {
            var mask = Mask(_panel);
            var a = _stage.Add<Image>(_panel.transform, 50f, 50f);
            var b = _stage.Add<RawImage>(a.transform, 20f, 20f);
            Assert.AreEqual("Zaffre/UI/SoftMask", a.materialForRendering.shader.name, "a child added after the mask");
            Assert.AreSame(a.materialForRendering, b.materialForRendering);
            Assert.AreSame(a.materialForRendering, _panel.materialForRendering);

            mask.MaskSelf = false;
            Assert.AreEqual("UI/Default", _panel.materialForRendering.shader.name);
            Assert.AreEqual("Zaffre/UI/SoftMask", a.materialForRendering.shader.name);

            mask.enabled = false;
            Assert.AreEqual("UI/Default", a.materialForRendering.shader.name);
        }

        [Test]
        public void Nested_MasksBothCut()
        {
            Mask(_panel).Inset = 40f;
            var child = _stage.Add<Image>(_panel.transform, 160f, 160f);
            child.rectTransform.anchoredPosition = new Vector2(60f, 0f);
            Mask(child);
            _panel.color = Color.black;
            _stage.Render();
            Assert.AreEqual(1f, _stage.At(20f, 0f), 0.01f, "inside both");
            Assert.AreEqual(0f, _stage.At(60f, 0f), 0.01f, "outside the outer mask");
            Assert.AreEqual(0f, _stage.At(-30f, 0f), 0.01f, "outside the inner mask");
        }

        [Test]
        public void Works_InsideAStencilMask()
        {
            _panel.gameObject.AddComponent<Mask>();
            var child = _stage.Add<Image>(_panel.transform, 200f, 100f);
            Mask(child, SoftMask.Pill);
            _panel.color = new Color(0f, 0f, 0f, 1f);
            _stage.Render();
            Assert.AreEqual(1f, _stage.At(70f, 0f), 0.01f);
            Assert.AreEqual(0f, _stage.At(90f, 0f), 0.01f, "cut by the stencil");
            Assert.AreEqual(0f, _stage.At(-78f, 45f), 0.01f, "cut by the soft mask");
        }

        [Test]
        public void Works_InsideARectMask2D()
        {
            var clip = new GameObject("Clip", typeof(RectTransform)).AddComponent<RectMask2D>();
            clip.transform.SetParent(_stage.Root, false);
            ((RectTransform)clip.transform).sizeDelta = new Vector2(100f, 200f);
            _panel.transform.SetParent(clip.transform, false);
            Mask(_panel, SoftMask.Pill);
            _stage.Render();
            Assert.AreEqual(1f, _stage.At(40f, 0f), 0.01f);
            Assert.AreEqual(0f, _stage.At(60f, 0f), 0.01f, "cut by the rectangle");
            Assert.AreEqual(0f, _stage.At(47f, 77f), 0.01f, "cut by the soft mask");
        }

        [Test]
        public void TextureMask_IsCutAndBlurred()
        {
            // The left half is solid, the right half is empty
            var half = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++)
                half.SetPixel(x, y, x < 16 ? Color.white : Color.clear);
            half.Apply();
            var mask = Mask(_panel);
            mask.Shape = SoftMask.MaskShape.None;
            mask.Texture = half;
            _stage.Render();
            Assert.AreEqual(1f, _stage.At(-20f, 0f), 0.01f);
            Assert.AreEqual(0f, _stage.At(20f, 0f), 0.01f);

            mask.TextureBlur = 60f;
            _stage.Render();
            Assert.AreEqual(0.5f, _stage.At(0f, 0f), 0.05f);
            Assert.That(_stage.At(-15f, 0f), Is.InRange(0.6f, 0.95f));
            Assert.That(_stage.At(15f, 0f), Is.InRange(0.05f, 0.4f));
            Object.DestroyImmediate(half);
        }

        [Test]
        public void SixtyThreeMasks_WorkAtOnce_AndTheNextWarns()
        {
            SoftMask last = null;
            for (var i = 0; i < 63; i++)
                last = Mask(_stage.Add<Image>(_stage.Root, 10f, 10f));
            Assert.IsTrue(last.IsMasking);
            LogAssert.Expect(LogType.Warning, new Regex("More than 63"));
            Assert.IsFalse(Mask(_panel).IsMasking);
        }
    }
}
