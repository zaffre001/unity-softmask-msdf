// A glass panel (Zaffre.UI.LiquidGlass). It reads the picture behind it at a shifted place, so the picture bends at the edges of the glass.
// All settings are in the vertices, so panels in front of the same picture share one material and batch. Takes soft masks, Mask and RectMask2D.
//
// TEXCOORD0 xy place in the panel (from its center), zw half its size
// TEXCOORD1 x corner radius, y width of the curved edge, z refraction, w blur (all in pixels of the panel)
// TEXCOORD2 one pixel of the panel in uv of the picture: xy to the right, zw up
// TEXCOORD3 xy uv of the picture straight behind, z dispersion (whole part / 255) and highlight, w shadow (whole part / 255) and tint
Shader "Zaffre/UI/LiquidGlass"
{
    Properties
    {
        [PerRendererData] _MainTex ("Picture Behind", 2D) = "white" {}

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0

        [HideInInspector] _SoftMaskSlots ("Soft Mask Slots", Vector) = (0,0,0,0)
        [HideInInspector] _SoftMaskTex0 ("Soft Mask Texture (inner)", 2D) = "white" {}
        [HideInInspector] _SoftMaskTex1 ("Soft Mask Texture (outer)", 2D) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
        CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #include "../../Shaders/SoftMask.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #pragma multi_compile_local _ _SOFTMASK_NESTED

            #define TAPS 16

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;
                float4 place  : TEXCOORD0;
                float4 shape  : TEXCOORD1;
                float4 toUv   : TEXCOORD2;
                float4 look   : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color  : COLOR;
                float4 place  : TEXCOORD0;
                float4 shape  : TEXCOORD1;
                float4 toUv   : TEXCOORD2;
                float2 uv     : TEXCOORD3;
                // x dispersion, y highlight, z shadow, w tint
                half4 look    : TEXCOORD4;
                float4 mask   : TEXCOORD5;
                float4 softMask : TEXCOORD6;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;
            int _UIVertexColorAlwaysGammaSpace;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.vertex = UnityObjectToClipPos(v.vertex);
                float2 pixelSize = OUT.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
                OUT.mask = float4(v.vertex.xy * 2 - clampedRect.xy - clampedRect.zw, 0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize.xy)));
                OUT.softMask = SoftMaskVertex(v.vertex);
                OUT.place = v.place;
                OUT.shape = v.shape;
                OUT.toUv = v.toUv;
                OUT.uv = v.look.xy;
                OUT.look = half4(floor(v.look.z) / 255.0, frac(v.look.z) / 0.99, floor(v.look.w) / 255.0, frac(v.look.w) / 0.99);
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                    v.color.rgb = UIGammaToLinear(v.color.rgb);
                OUT.color = v.color;
                return OUT;
            }

            // Direction from the inside of a rounded rectangle to the nearest edge
            float2 Outwards(float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                float2 n = q.x > 0.0 && q.y > 0.0 ? normalize(q) : q.x > q.y ? float2(1.0, 0.0) : float2(0.0, 1.0);
                return p < 0.0 ? -n : n;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 p = IN.place.xy, size = IN.place.zw;
                float radius = IN.shape.x, bevel = max(IN.shape.y, 1e-3);

                // The edge, one screen pixel wide
                float d = SoftMaskRoundBox(p, size, radius.xxxx);
                float pixel = max(length(float2(ddx(d), ddy(d))), 1e-4);
                half cover = (half)saturate(0.5 - d / pixel);

                // The curved part of the glass. Its corners are at least as round as it is wide, or a seam would run through them
                float round = min(max(radius, bevel), min(size.x, size.y));
                float curve = saturate(1.0 + SoftMaskRoundBox(p, size, round.xxxx) / bevel);
                float2 n = Outwards(p, size, round);

                // A quarter circle in cross-section: flat where it meets the middle, steep at the border. It shows what is further inside
                float bend = IN.shape.z * (1.0 - sqrt(saturate(1.0 - curve * curve)));
                float2 shift = -n * bend;

                // One loop for the blur (a disc of samples) and the dispersion (samples bend by different amounts, from red to blue)
                float blur = IN.shape.w;
                float texels = blur * length(IN.toUv.xy * _MainTex_TexelSize.zw);
                float lod = log2(max(texels * 0.6, 1.0));
                // Other samples in each pixel, so that few of them look like fine grain and not like steps (interleaved gradient noise, Jorge Jimenez)
                float noise = frac(52.9829189 * frac(dot(floor(IN.vertex.xy), float2(0.06711056, 0.00583715))));
                // The colors split only where the picture bends
                half split = (half)saturate(bend * IN.look.x * 0.25);
                half3 light = 0.0, total = 0.0;
                for (int i = 0; i < TAPS; i++)
                {
                    float k = (i + noise) / TAPS * 2.0 - 1.0;
                    float angle = (i + noise) * 2.399963, far = sqrt((((uint)i * 7u) % TAPS + noise) / TAPS) * blur;
                    float2 at = shift * (1.0 + 0.4 * k * IN.look.x) + float2(cos(angle), sin(angle)) * far;
                    half3 weight = lerp(1.0, saturate(1.0 - 1.4 * abs(half3(k + 0.7, k, k - 0.7))), split);
                    light += weight * tex2Dlod(_MainTex, float4(IN.uv + at.x * IN.toUv.xy + at.y * IN.toUv.zw, 0.0, lod)).rgb;
                    total += weight;
                }
                light /= total;
                light = lerp(light, IN.color.rgb, IN.look.w);

                // Light from the top left. A thin line at the border, brightest where it faces the light and on the side across,
                // and a soft shine on the curved part
                float facing = dot(n, float2(-0.45, 0.89));
                float lineWidth = max(2.0, 1.5 * pixel);
                half rim = (half)saturate(1.0 + d / lineWidth);
                half shine = (half)(rim * (0.25 + 0.75 * facing * facing) + 0.25 * curve * curve * curve * saturate(facing));
                light = lerp(light, 1.0, saturate(shine * IN.look.y));

                // The shadow falls a little lower than the glass
                float reach = bevel * 1.6;
                float below = SoftMaskRoundBox(p + float2(0.0, bevel * 0.4), size, radius.xxxx);
                half shadow = (half)saturate(0.5 - 0.5 * below / reach);
                shadow = shadow * shadow * IN.look.z;

                half4 color = half4(light * cover, cover + (1.0 - cover) * shadow);
                half alpha = IN.color.a;

                #ifdef UNITY_UI_CLIP_RECT
                half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(IN.mask.xy)) * IN.mask.zw);
                alpha *= m.x * m.y;
                #endif

                alpha *= SoftMaskAlpha(IN.softMask);
                color *= alpha;

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
        ENDCG
        }
    }
}
