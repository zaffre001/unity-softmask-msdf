// Shader of distance field text (Zaffre.UI.MsdfText). The code is in MsdfText.cginc.
// Works with the stencil (Mask) and rectangle clipping (RectMask2D), and with soft masks when com.zaffre001.softmask is installed:
// Unity skips the first SubShader when that package is missing.
Shader "Zaffre/UI/MsdfText"
{
    Properties
    {
        [PerRendererData] _MainTex ("MSDF Atlas", 2D) = "black" {}
        [HideInInspector] _MsdfInfo ("Atlas Width, Height, Distance Range (texels), Single Channel", Vector) = (1,1,1,0)
        [HideInInspector] _MsdfSpriteTex ("Sprites in the text", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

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

    // With the soft mask package
    SubShader
    {
        PackageRequirements { "com.zaffre001.softmask" }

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

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #pragma multi_compile_local _ MSDF_SPRITES
            #pragma multi_compile_local _ _SOFTMASK_NESTED

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #include "Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc"
            #define MSDF_SOFTMASK
            #include "MsdfText.cginc"
        ENDCG
        }
    }

    // Without the soft mask package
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

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #pragma multi_compile_local _ MSDF_SPRITES

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #include "MsdfText.cginc"
        ENDCG
        }
    }
}
