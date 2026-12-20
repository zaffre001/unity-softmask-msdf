// The body of Zaffre/UI/MsdfText. Both SubShaders of MsdfText.shader include it. MSDF_SOFTMASK is defined in the one that takes soft masks.
//
// R, G and B of the atlas (MsdfFont) are distances to different edges, and their median keeps corners sharp, as in msdfgen
// (github.com/chlumsky/msdfgen). Outlines and shadows cut the same value further out.
// Compressed atlases and the fallback hold a single distance, so only R is read (_MsdfInfo.w = 1).
//
// TEXCOORD0 of a vertex: xy atlas uv, z how far to go out from the edge of the character (texels), w width of the blur (texels).
// Characters that were not baked come with 2 added to u and are read from the fallback atlas (Zaffre.UI.MsdfFallback, one global texture).
// Style and fallback are both in the vertices, so each font needs one material, and one per soft mask.
#ifndef ZAFFRE_MSDFTEXT_INCLUDED
#define ZAFFRE_MSDFTEXT_INCLUDED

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
    float fallback : TEXCOORD3;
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
    OUT.fallback = v.texcoord.x >= 2.0 ? 1.0 : 0.0;
    OUT.texcoord = float4(v.texcoord.x - 2.0 * OUT.fallback, v.texcoord.yzw);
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

fixed4 frag(v2f IN) : SV_Target
{
    const half alphaPrecision = half(0xff);
    const half invAlphaPrecision = half(1.0 / alphaPrecision);
    IN.color.a = round(IN.color.a * alphaPrecision) * invAlphaPrecision;

    bool fallback = IN.fallback > 0.5;
    float4 info = fallback ? _MsdfFallbackInfo : _MsdfInfo;

    // One screen pixel in atlas texels. The edge is always this wide, on tilted text too
    float2 texel = IN.texcoord.xy * info.xy;
    float2 dx = ddx(texel), dy = ddy(texel);
    float pixel = max(sqrt(0.5 * (dot(dx, dx) + dot(dy, dy))), 1e-5);

    // Texels to the edge of the character (positive inside)
    float range = info.z;
    float3 field;
    UNITY_BRANCH
    if (fallback)
        field = tex2Dlod(_MsdfFallbackTex, float4(IN.texcoord.xy, 0, 0)).rgb;
    else
        field = tex2Dlod(_MainTex, float4(IN.texcoord.xy, 0, 0)).rgb;
    float edge = info.w > 0.5 ? field.r : max(min(field.r, field.g), min(max(field.r, field.g), field.b));
    float d = (edge - 0.5) * range;

    // Nothing can go past the distance field: the outline shrinks so that the farthest point is 0 (or the quad would show as a box)
    float blur = IN.texcoord.w;
    float w = pixel + blur;
    float grow = min(IN.texcoord.z, 0.5 * (range - w));
    half cover = (half)saturate((d + grow) / w + 0.5);
    cover = blur > 0.0 ? cover * cover * (3.0 - 2.0 * cover) : cover;

    half4 color = IN.color;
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

    return color;
}

#endif
