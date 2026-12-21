# Soft Mask and Liquid Glass

Package `com.zaffre001.softmask`, assembly `Zaffre.SoftMask`, namespace `Zaffre.UI`.

## Contents
- SoftMask properties
- How it works, and what that means for you
- Recipes: rounded panel, avatar circle, faded scroll edges, sprite-shaped mask, spotlight hole, nested masks
- LiquidGlass properties and setup
- Custom UI shaders
- Limits

## SoftMask

`SoftMask : UIBehaviour, ICanvasRaycastFilter`. Menu: **UI > Effects > Soft Mask**. Lengths are in canvas pixels.

| Property | Default | Meaning |
|---|---|---|
| `Shape` | `MaskShape.Rectangle` | `Rectangle`, `Ellipse`, or `None` (only the texture cuts) |
| `Radius` | 24 | Same radius for all corners. Setting it turns per-corner radii off. `SoftMask.Pill` (1e5) shrinks to half the shorter side: a pill, or a circle on a square |
| `CornerRadii` | (24, 24, 24, 24) | x top left, y top right, z bottom right, w bottom left (CSS order). Setting it turns per-corner radii on |
| `Inset` | 0 | Moves the shape inwards on every side. Negative makes it larger |
| `EdgeBlur` | 0 | Fades in over this width, from the border inwards, on every side |
| `Texture` | null | Texture mask, stretched over the mask's rectangle |
| `Sprite` | null | Sprite mask, also from an atlas. Used instead of `Texture` when set |
| `UvRect` | (0, 0, 1, 1) | Which part of the picture fills the rectangle. Outside the picture nothing is left |
| `Channel` | `MaskChannel.Alpha` | `Alpha`, `Red`, `Green` or `Blue` |
| `TextureBlur` | 0 | Blurs the edge of the picture over about this width |
| `Invert` | false | Keeps only what is outside the shape |
| `MaskSelf` | true | Also cuts the graphic on this object, such as a panel background |
| `RaycastFilter` | true | Cut parts take no clicks. A point counts as cut where less than half is left |
| `IsMasking` | (read only) | False when no slot was free (too many masks on) |

Methods:
- `RefreshTexture()`: reads the picture again. Call it only when the picture is a render texture whose content changed. A new texture, sprite, rect, channel, blur or size is noticed by itself.
- `AlphaAt(Vector2 local)`: how much is left at a point in the mask's local space, 0 to 1. The texture counts only if it is a readable Texture2D.

## How it works, and what that means for you

- **The shape is a formula, not a picture.** Its edge stays one screen pixel wide however it is scaled, rotated or tilted. So animate the mask's RectTransform freely: scale, rotate, move.
- **No render texture per mask.** Only a texture mask with `TextureBlur` gets one small blurred copy, made again when the picture or its size changes.
- **Batches survive.** Graphics under one mask share one material. Moving or reshaping the mask changes global shader arrays, not materials.
- **Children are found by themselves,** including ones added later. Each gets a hidden `SoftMaskable` that swaps its material. Do not add, remove or serialize `SoftMaskable`.
- **What gets cut:** graphics with the default UI material (`Image`, `RawImage`, legacy `Text`, custom `Graphic` subclasses), `MsdfText` (when both packages are installed), and any UI shader that includes `SoftMask.cginc`. TextMeshPro is not cut.

## Recipes

**Rounded card with its background cut too**
```csharp
var mask = card.AddComponent<SoftMask>();
mask.Radius = 32f;              // MaskSelf is on, so the card's own Image is rounded as well
```

**Circle avatar:** a square RectTransform, then `mask.Radius = SoftMask.Pill;`. Or use `mask.Shape = SoftMask.MaskShape.Ellipse` for any aspect ratio.

**Top corners only:** `mask.CornerRadii = new Vector4(24f, 24f, 0f, 0f);`

**Scroll view with soft edges:** put the SoftMask on the Viewport. Leaving its RectMask2D on still helps uGUI skip rows that are out of view.
```csharp
var mask = scrollRect.viewport.gameObject.AddComponent<SoftMask>();
mask.Radius = 0f;
mask.EdgeBlur = 48f;            // all four sides fade
```
`EdgeBlur` fades every side. To fade only the top and bottom, use a gradient texture instead: `mask.Shape = SoftMask.MaskShape.None; mask.Texture = verticalGradient;` (white where content shows, transparent at the ends).

**Shaped by a sprite:** `mask.Sprite = star; mask.TextureBlur = 8f;`. With `Shape` left at `Rectangle`, the radius also applies. Set `Shape = None` to cut by the sprite alone.

**Spotlight hole (tutorial focus).** The hole is the mask's own rectangle, so give the mask the size and place of the hole. Put the dimming Image under it, large enough to cover the screen wherever the hole is:
```csharp
var hole = new GameObject("Hole", typeof(RectTransform)).GetComponent<RectTransform>();
hole.SetParent(overlayRoot, false);
hole.sizeDelta = new Vector2(240f, 240f);                // move it with anchoredPosition
var mask = hole.gameObject.AddComponent<SoftMask>();
mask.Shape = SoftMask.MaskShape.Ellipse;
mask.EdgeBlur = 24f;
mask.Invert = true;

var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
dim.rectTransform.SetParent(hole, false);
dim.rectTransform.sizeDelta = new Vector2(8000f, 8000f); // covers the screen around the hole
dim.color = new Color(0f, 0f, 0f, 0.7f);
```
Clicks inside the hole reach the UI below, because `RaycastFilter` makes the cut part of `Dim` take no clicks.

**Nested masks:** a SoftMask under another SoftMask cuts by both. Only the innermost two count.

## LiquidGlass

`LiquidGlass : MaskableGraphic`. Menu: **UI > Effects > Liquid Glass**. It is a panel that bends the picture behind it at its edges, with color fringes, a bright rim and a soft shadow.

| Property | Default | Meaning |
|---|---|---|
| `Background` | null | The `RawImage` behind the glass. The glass bends this one picture |
| `Radius` | 40 | Corner radius. `SoftMask.Pill` makes a pill or a circle |
| `Bevel` | 36 | Width of the curved edge (at least 1) |
| `Refraction` | 60 | How far the picture shifts at the border |
| `Blur` | 2 | Blur of the picture (canvas pixels) |
| `Dispersion` | 0.4 | Color split in the bends, 0 to 1 |
| `Highlight` | 0.8 | Rim and shine, 0 to 1 |
| `Tint` | 0.08 | How much of `color` is mixed in, 0 to 1. The alpha of `color` fades the whole panel |
| `Shadow` | 0.35 | Soft shadow, 0 to 1 |

Setup:
1. The background must be a `RawImage` behind the glass. For a moving background, render a camera into a RenderTexture and show it in that RawImage (the demo scene in the package's repository does this).
2. Add LiquidGlass to a RectTransform in front of it and set `Background`.
3. To cut the panel's content to the same rounded shape, add a SoftMask with the same `Radius` and `MaskSelf = false`, so the mask does not cut the glass itself.

Notes:
- It does not read the screen, so there is no grab pass and it works the same in every render pipeline. The other side of that: other UI between the glass and the RawImage does not appear in the glass.
- Panels in front of the same background share one material and batch.
- Above a `Blur` of about 8, the background texture needs mipmaps to stay smooth.
- A glass panel that fills a 1920 x 1080 screen took about 0.3 ms of GPU time on an M5 Max. Prefer a few panels to many large ones.

## Custom UI shaders

Graphics with the default UI material are cut automatically. A custom UI shader needs these lines. They are also at the top of `Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc`:

```hlsl
Properties
{
    [HideInInspector] _SoftMaskSlots ("", Vector) = (0,0,0,0)
    [HideInInspector] _SoftMaskTex0 ("", 2D) = "white" {}
    [HideInInspector] _SoftMaskTex1 ("", 2D) = "white" {}
}
// in the pass:
#pragma multi_compile_local _ _SOFTMASK_NESTED
#pragma target 3.5
#include "Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc"
// v2f:   float4 softMask : TEXCOORDn;
// vert:  o.softMask = SoftMaskVertex(v.vertex);
// frag:  color.a *= SoftMaskAlpha(i.softMask);   // with premultiplied alpha, multiply rgb too
```

Outside any mask `_SoftMaskSlots` stays 0, which means "no mask", so the same shader works unmasked. If the shader must also compile without the package installed, wrap the include in a SubShader with `PackageRequirements { "com.zaffre001.softmask" }` and keep a fallback SubShader. That is what MSDF Text does.

## Limits

- Two levels of nesting, and 63 masks on at once. More warns in the console, and those masks stay off.
- Each graphic is cut on its own. Where an edge is half transparent, overlapping graphics show through each other.
- TextMeshPro is not cut.
