// Texture blur of the soft mask (Zaffre.UI.SoftMask). Bakes once into a small render texture, and again only when the mask picture changes.
//  0. Extract: takes one channel (_Channel) from an area (_SrcRect) of the source. Outside the mask picture (_Bounds, a sprite in an atlas) it is 0.
//     The area is larger than the mask picture by the blur, so that the blur has room to spread. Also used for halving.
//  1. Gaussian: blurs along _Dir (one texel) with standard deviation _Sigma (texels). Once across, once down.
//     For a large blur C# halves the picture until _Sigma is about 3 texels, so 12 samples on each side are enough.
Shader "Hidden/Zaffre/SoftMaskBlur"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _MainTex;
        float4 _SrcRect;
        float4 _Bounds;
        float4 _Channel;
        float4 _Dir;
        float _Sigma;
        ENDCG

        Pass
        {
            Name "Extract"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv = _SrcRect.xy + i.uv * _SrcRect.zw;
                float v = dot(tex2D(_MainTex, uv), _Channel);
                v *= all(uv >= _Bounds.xy) && all(uv <= _Bounds.zw) ? 1.0 : 0.0;
                return v.xxxx;
            }
            ENDCG
        }

        Pass
        {
            Name "Gaussian"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag

            float4 frag(v2f_img i) : SV_Target
            {
                float s = max(_Sigma, 0.05);
                float k = -0.5 / (s * s);
                float sum = 0.0, weight = 0.0;
                [unroll]
                for (int n = -12; n <= 12; n++)
                {
                    float w = exp(k * n * n);
                    sum += tex2D(_MainTex, i.uv + _Dir.xy * n).r * w;
                    weight += w;
                }
                return (sum / weight).xxxx;
            }
            ENDCG
        }
    }
}
