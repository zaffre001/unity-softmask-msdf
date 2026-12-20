// The body of Zaffre/UI/MsdfText. Both SubShaders of MsdfText.shader include it. MSDF_SOFTMASK is defined in the one that takes soft masks.
//
// R, G and B of the atlas (MsdfFont) are distances to different edges, and their median keeps corners sharp, as in msdfgen
// (github.com/chlumsky/msdfgen). Outlines and shadows cut the same value further out.
// Compressed atlases and the fallback hold a single distance, so only R is read (_MsdfInfo.w = 1).
//
// TEXCOORD0 of a vertex: xy atlas uv, z how far to go out from the edge of the character (texels), w width of the blur (texels).
// On a face with an effect w can be negative. Hologram: the width of the bright edge. Aurora: there is no glow, so fill it with the full color.
// Characters that were not baked come with 2 added to u and are read from the fallback atlas (Zaffre.UI.MsdfFallback, one global texture).
// For a moving light, 4 times the number of the effect is added to u as well (Zaffre.UI.MsdfEffect, the colors are in MsdfEffects.cginc).
// Style, fallback and effect are all in the vertices, so each font needs one material, and one per soft mask.
#ifndef ZAFFRE_MSDFTEXT_INCLUDED
#define ZAFFRE_MSDFTEXT_INCLUDED

#include "MsdfEffects.cginc"

struct appdata_t
{
    float4 vertex    : POSITION;
    float4 color     : COLOR;
    float4 texcoord  : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct v2f
{
    float4 vertex   : SV_POSITION;
    fixed4 color    : COLOR;
    float4 texcoord : TEXCOORD0;
    float4 worldPosition : TEXCOORD1;
    float4 mask : TEXCOORD2;
    // x fallback atlas, y number of the effect
    float2 kind : TEXCOORD3;
#ifdef MSDF_SOFTMASK
    float4 softMask : TEXCOORD4;
#endif
    UNITY_VERTEX_OUTPUT_STEREO
};

sampler2D _MainTex;
float4 _MsdfInfo;
sampler2D _MsdfFallbackTex;
float4 _MsdfFallbackInfo;
fixed4 _Color;
float4 _ClipRect;
float _UIMaskSoftnessX;
float _UIMaskSoftnessY;
int _UIVertexColorAlwaysGammaSpace;

v2f vert(appdata_t v)
{
    v2f OUT;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
    float4 vPosition = UnityObjectToClipPos(v.vertex);
    OUT.worldPosition = v.vertex;
    OUT.vertex = vPosition;

    float2 pixelSize = vPosition.w;
    pixelSize /= float2(1, 1) * abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));

    float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
    float code = floor(v.texcoord.x * 0.5);
    OUT.kind = float2(fmod(code, 2.0), floor(code * 0.5));
    OUT.texcoord = float4(v.texcoord.x - 2.0 * code, v.texcoord.yzw);
    OUT.mask = float4(v.vertex.xy * 2 - clampedRect.xy - clampedRect.zw, 0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize.xy)));
#ifdef MSDF_SOFTMASK
    OUT.softMask = SoftMaskVertex(v.vertex);
#endif

    if (_UIVertexColorAlwaysGammaSpace)
    {
        if (!IsGammaSpace())
        {
            v.color.rgb = UIGammaToLinear(v.color.rgb);
        }
    }

    OUT.color = v.color * _Color;
    return OUT;
}

// Texels to the edge of the character (positive inside)
float MsdfDistance(float2 uv, bool fallback, float4 info)
{
    float3 field;
    UNITY_BRANCH
    if (fallback)
        field = tex2Dlod(_MsdfFallbackTex, float4(uv, 0, 0)).rgb;
    else
        field = tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb;
    float edge = info.w > 0.5 ? field.r : max(min(field.r, field.g), min(max(field.r, field.g), field.b));
    return (edge - 0.5) * info.z;
}

fixed4 frag(v2f IN) : SV_Target
{
    const half alphaPrecision = half(0xff);
    const half invAlphaPrecision = half(1.0 / alphaPrecision);
    IN.color.a = round(IN.color.a * alphaPrecision) * invAlphaPrecision;

    bool fallback = IN.kind.x > 0.5;
    float4 info = fallback ? _MsdfFallbackInfo : _MsdfInfo;

    // One screen pixel in atlas texels. The edge is always this wide, on tilted text too
    float2 texel = IN.texcoord.xy * info.xy;
    float2 dx = ddx(texel), dy = ddy(texel);
    float pixel = max(sqrt(0.5 * (dot(dx, dx) + dot(dy, dy))), 1e-5);

    float range = info.z;
    float d = MsdfDistance(IN.texcoord.xy, fallback, info);

    // Nothing can go past the distance field: the outline shrinks so that the farthest point is 0 (or the quad would show as a box)
    float blur = max(IN.texcoord.w, 0.0);
    float w = pixel + blur;
    float grow = min(IN.texcoord.z, 0.5 * (range - w));
    half cover = (half)saturate((d + grow) / w + 0.5);
    cover = blur > 0.0 ? cover * cover * (3.0 - 2.0 * cover) : cover;

    half4 color = IN.color;
    // How much of the light is added to what is behind instead of covering it
    half add = 0.0;
    float2 p = IN.worldPosition.xy;
    float pixelOnCanvas = fwidth(p.y);

    UNITY_BRANCH
    if (IN.kind.y > 0.5)
    {
        bool hologram = IN.kind.y > 1.5;
        if (blur > 0.0)
        {
            // The glow: 1 at the edge, 0 at its full width or where the distance field ends
            float reach = max(min(blur, 0.5 * range - 0.5 - IN.texcoord.z), 1e-3);
            half near = (half)saturate(1.0 + (d + IN.texcoord.z) / reach);
            half4 light = hologram ? HologramGlow(p, near, pixelOnCanvas) : AuroraGlow(p, near);
            color.rgb *= light.rgb;
            cover = light.a;
            add = 0.6;
        }
        else if (hologram)
        {
            // Red and blue are read a little to the side
            float2 side = dx * (1.25 * 0.5 / max(pixel, 1e-5)) / info.xy;
            half red = (half)saturate((MsdfDistance(IN.texcoord.xy - side, fallback, info) + grow) / w + 0.5);
            half blue = (half)saturate((MsdfDistance(IN.texcoord.xy + side, fallback, info) + grow) / w + 0.5);
            half3 split = half3(red, cover, blue);
            half4 light = HologramFace(p, (half)saturate(1.0 - (d + grow) / max(-IN.texcoord.w, 1e-3)), pixelOnCanvas);
            cover = max(split.r, max(split.g, split.b));
            color.rgb *= light.rgb * split / max(cover, 1e-3);
            color.a *= light.a;
        }
        else
        {
            color.rgb *= AuroraFace(p, IN.texcoord.w < 0.0);
        }
    }
    color.a *= cover;

    #ifdef UNITY_UI_CLIP_RECT
    half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(IN.mask.xy)) * IN.mask.zw);
    color.a *= m.x * m.y;
    #endif

    #ifdef MSDF_SOFTMASK
    color.a *= SoftMaskAlpha(IN.softMask);
    #endif

    #ifdef UNITY_UI_ALPHACLIP
    clip(color.a - 0.001);
    #endif

    color.rgb *= color.a;
    color.a *= 1.0 - add;

    return color;
}

#endif
