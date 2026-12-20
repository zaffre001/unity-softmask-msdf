// Adds soft masks (Zaffre.UI.SoftMask) to a UI shader. Zaffre/UI/SoftMask uses it, and any other UI shader that includes it is masked too.
//
// The shape is a formula (a distance field), not a picture. So the edge stays one screen pixel wide however it is scaled or tilted, and no
// render texture is needed. A texture mask is multiplied on top (with a blur, C# hands over a small picture that is already blurred).
//
// Values come from two places.
//  - The material: slot numbers (_SoftMaskSlots), mask pictures (_SoftMaskTex0/1) and the keyword for two masks (_SOFTMASK_NESTED).
//    Children share one material, so they still batch.
//  - Global arrays: position, size, radii and blur per slot. When a mask moves, only these change and no material is touched.
//    (So the values stay right even when other code copies our material, as the stencil materials of Mask do.)
//
// How to use it in another UI shader:
//   Properties:   [HideInInspector] _SoftMaskSlots ("", Vector) = (0,0,0,0)
//                 [HideInInspector] _SoftMaskTex0 ("", 2D) = "white" {}
//                 [HideInInspector] _SoftMaskTex1 ("", 2D) = "white" {}
//   #pragma multi_compile_local _ _SOFTMASK_NESTED
//   #pragma target 3.5
//   v2f:          float4 softMask : TEXCOORDn;   in vert: o.softMask = SoftMaskVertex(v.vertex);
//   in frag:      color.a *= SoftMaskAlpha(i.softMask);   (with premultiplied alpha, the rgb as well)
#ifndef ZAFFRE_SOFTMASK_INCLUDED
#define ZAFFRE_SOFTMASK_INCLUDED

// Must equal Zaffre.UI.SoftMaskSlots.Max. Slot 0 is always empty and means "no mask" (all values 0, so alpha 1),
// so graphics outside any mask that use this shader (_SoftMaskSlots defaults to 0) are not cut
#define SOFTMASK_MAX 64

// Per slot: root canvas space (the space UI vertices come in) to mask space
float4x4 _SoftMaskMatrices[SOFTMASK_MAX];
// Center xy, half size zw (after the inset)
float4 _SoftMaskRects[SOFTMASK_MAX];
// Corner radii: top right, bottom right, top left, bottom left
float4 _SoftMaskRadii[SOFTMASK_MAX];
// x width of the edge blur (inwards), y shape (0 none, 1 rectangle, 2 ellipse), z invert, w uses a picture
float4 _SoftMaskParams[SOFTMASK_MAX];
// Mask space to the uv of the picture: uv = p * xy + zw
float4 _SoftMaskTexST[SOFTMASK_MAX];
// The uv range of the mask picture (min xy, max zw). Outside it the mask is 0 (with an edge of one screen pixel), and neighbors in the atlas are never read
float4 _SoftMaskTexClamp[SOFTMASK_MAX];
// Channel of the picture to read
float4 _SoftMaskChannels[SOFTMASK_MAX];

// From the material: x slot of the inner mask, y slot of the outer mask
float4 _SoftMaskSlots;
sampler2D _SoftMaskTex0;
sampler2D _SoftMaskTex1;
float4 _SoftMaskTex0_TexelSize;
float4 _SoftMaskTex1_TexelSize;

// Distance to a rounded rectangle (negative inside). r: top right, bottom right, top left, bottom left (Inigo Quilez, sdRoundBox)
float SoftMaskRoundBox(float2 p, float2 b, float4 r)
{
    r.xy = (p.x > 0.0) ? r.xy : r.zw;
    r.x = (p.y > 0.0) ? r.x : r.y;
    float2 q = abs(p) - b + r.x;
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r.x;
}

// Distance to an ellipse (approximate, exact near the edge)
float SoftMaskEllipse(float2 p, float2 ab)
{
    ab = max(ab, 1e-3);
    float k1 = length(p / ab);
    float k2 = length(p / (ab * ab));
    return k2 > 1e-6 ? k1 * (k1 - 1.0) / k2 : -min(ab.x, ab.y);
}

// In the vertex shader: position in the space of both masks (xy inner, zw outer). Takes the vertex in root canvas space as it is
float4 SoftMaskVertex(float4 vertex)
{
    float4 p = float4(vertex.xyz, 1.0);
    float2 inner = mul(_SoftMaskMatrices[(int)_SoftMaskSlots.x], p).xy;
#ifdef _SOFTMASK_NESTED
    float2 outer = mul(_SoftMaskMatrices[(int)_SoftMaskSlots.y], p).xy;
#else
    float2 outer = 0.0;
#endif
    return float4(inner, outer);
}

half SoftMaskLayer(float2 p, int slot, sampler2D tex, float4 texel)
{
    float4 rect = _SoftMaskRects[slot];
    float4 prm = _SoftMaskParams[slot];

    float2 q = p - rect.xy;
    float d = prm.y > 1.5 ? SoftMaskEllipse(q, rect.zw) : SoftMaskRoundBox(q, rect.zw, _SoftMaskRadii[slot]);
    // One screen pixel in mask space. The edge is always this wide
    float aa = max(length(float2(ddx(d), ddy(d))), 1e-4);
    // The blur goes inwards: 0 at the border (d = 0), 1 once inside by the blur width
    float a = saturate((0.5 * aa - d) / (prm.x + aa));
    a = a * a * (3.0 - 2.0 * a);
    a = prm.y > 0.5 ? a : 1.0;

    float4 st = _SoftMaskTexST[slot];
    float4 box = _SoftMaskTexClamp[slot];
    float2 uv = p * st.xy + st.zw;
    float2 edge = min(uv - box.xy, box.zw - uv) / max(fwidth(uv), 1e-6) + 0.5;
    float cover = saturate(edge.x) * saturate(edge.y);
    float2 inside = clamp(uv, box.xy + 0.5 * texel.xy, box.zw - 0.5 * texel.xy);
    half t = dot(tex2D(tex, inside), (half4)_SoftMaskChannels[slot]) * cover;
    a *= lerp(1.0, t, prm.w);

    return (half)lerp(a, 1.0 - a, prm.z);
}

// In the fragment shader: how much of this pixel is left (0 to 1)
half SoftMaskAlpha(float4 coords)
{
    half a = 1.0;
    // The same for the whole draw call, so graphics outside any mask skip all of it
    UNITY_BRANCH
    if (_SoftMaskSlots.x > 0.5)
    {
        a = SoftMaskLayer(coords.xy, (int)_SoftMaskSlots.x, _SoftMaskTex0, _SoftMaskTex0_TexelSize);
#ifdef _SOFTMASK_NESTED
        a *= SoftMaskLayer(coords.zw, (int)_SoftMaskSlots.y, _SoftMaskTex1, _SoftMaskTex1_TexelSize);
#endif
    }
    return a;
}

#endif
