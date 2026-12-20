using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Zaffre.UI;

namespace Tests
{
    public sealed class LiquidGlassTests
    {
        Stage _stage;
        RawImage _background;
        Texture2D _ramp;

        [SetUp]
        public void SetUp()
        {
            _stage = new Stage();
            // Brightness rises from 0.1 on the left to 0.9 on the right
            _ramp = new Texture2D(Stage.Size, 1, TextureFormat.RGBAFloat, false, true) { wrapMode = TextureWrapMode.Clamp };
            for (var x = 0; x < Stage.Size; x++)
            {
                var value = Ramp(x + 0.5f - Stage.Size * 0.5f);
                _ramp.SetPixel(x, 0, new Color(value, value, value));
            }
            _ramp.Apply();
            _background = _stage.Add<RawImage>(_stage.Root, Stage.Size, Stage.Size);
            _background.texture = _ramp;
        }

        [TearDown]
        public void TearDown()
        {
            _stage.Dispose();
            Object.DestroyImmediate(_ramp);
        }

        static float Ramp(float x) => 0.5f + 0.8f * x / Stage.Size;

        /// <summary>Glass that only bends: no blur, colors, rim or shadow.</summary>
        LiquidGlass Glass(Transform parent, float width, float height)
        {
            var glass = _stage.Add<LiquidGlass>(parent, width, height);
            (glass.Background, glass.Radius, glass.Bevel, glass.Refraction) = (_background, 20f, 20f, 40f);
            (glass.Blur, glass.Dispersion, glass.Highlight, glass.Tint, glass.Shadow) = (0f, 0f, 0f, 0f, 0f);
            return glass;
        }

        [Test]
        public void TheMiddleIsClear_AndTheEdgesShowWhatIsFurtherIn()
        {
            Glass(_stage.Root, 120f, 100f);
            _stage.Render();
            for (var x = -35.5f; x < 36f; x += 5f)
                Assert.AreEqual(Ramp(x), _stage.At(x, 0.5f), 0.01f, $"x = {x}");
            // One pixel from the border, a quarter circle has come down by 0.78 of its radius
            Assert.AreEqual(Ramp(-59.5f + 40f * (1f - Mathf.Sqrt(1f - 0.975f * 0.975f))), _stage.At(-59.5f, 0.5f), 0.02f);
            Assert.AreEqual(Ramp(59.5f - 40f * (1f - Mathf.Sqrt(1f - 0.975f * 0.975f))), _stage.At(59.5f, 0.5f), 0.02f);
            Assert.AreEqual(Ramp(-70.5f), _stage.At(-70.5f, 0.5f), 0.01f, "outside");
            Assert.AreEqual(Ramp(-58.5f), _stage.At(-58.5f, 48.5f), 0.01f, "outside the round corner");
        }

        [Test]
        public void ItFollowsThePanelAndTheBackground()
        {
            var glass = Glass(_stage.Root, 80f, 80f);
            _stage.Render();
            glass.rectTransform.anchoredPosition = new Vector2(40f, 10f);
            _stage.Render();
            Assert.AreEqual(Ramp(40.5f), _stage.At(40.5f, 10.5f), 0.01f);

            _background.rectTransform.anchoredPosition = new Vector2(30f, 0f);
            _stage.Render();
            Assert.AreEqual(Ramp(10.5f), _stage.At(40.5f, 10.5f), 0.01f);

            glass.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            glass.transform.localScale = Vector3.one * 1.5f;
            _stage.Render();
            Assert.AreEqual(Ramp(20.5f), _stage.At(50.5f, 10.5f), 0.01f, "turned and scaled");

            _background.texture = Texture2D.whiteTexture;
            _stage.Render();
            Assert.AreEqual(1f, _stage.At(50.5f, 10.5f), 0.01f, "another texture");
        }

        [Test]
        public void Panels_ShareOneMaterial()
        {
            var a = Glass(_stage.Root, 80f, 80f);
            var b = Glass(_stage.Root, 40f, 60f);
            (b.Blur, b.Dispersion, b.Highlight, b.Tint, b.Shadow, b.color) = (9f, 1f, 1f, 0.5f, 1f, Color.red);
            Assert.AreSame(a.materialForRendering, b.materialForRendering);
        }

        [Test]
        public void Shadow_FadesOutInsideTheQuad()
        {
            var glass = Glass(_stage.Root, 80f, 80f);
            glass.Shadow = 1f;
            _background.texture = Texture2D.whiteTexture;
            _stage.Render();
            Assert.Less(_stage.At(0.5f, -44.5f), 0.9f, "under the panel");
            // The quad ends 40 pixels past the panel
            foreach (var (x, y) in new[] { (0.5f, -79.5f), (0.5f, 79.5f), (-79.5f, 0.5f), (79.5f, 0.5f) })
                Assert.AreEqual(1f, _stage.At(x, y), 0.01f, $"{x}, {y}");
        }

        [Test]
        public void SoftMask_CutsTheGlass()
        {
            var panel = _stage.Add<Image>(_stage.Root, 60f, 200f);
            panel.color = Color.clear;
            panel.rectTransform.anchoredPosition = new Vector2(-30f, 0f);
            var glass = Glass(panel.transform, 120f, 100f);
            glass.rectTransform.anchoredPosition = new Vector2(30f, 0f);
            glass.color = Color.red;
            glass.Tint = 1f;
            panel.gameObject.AddComponent<SoftMask>().Radius = 0f;
            _stage.Render();
            Assert.AreEqual(1f, _stage.At(-20.5f, 0.5f), 0.01f);
            Assert.AreEqual(Ramp(20.5f), _stage.At(20.5f, 0.5f), 0.01f);
        }
    }
}
