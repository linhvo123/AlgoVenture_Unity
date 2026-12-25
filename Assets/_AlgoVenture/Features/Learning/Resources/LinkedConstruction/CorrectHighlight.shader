Shader "AlgoVenture/UI/Linked Construction Correct Highlight"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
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
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 localPosition : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _ClipRect;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.localPosition = input.vertex.xy;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            float3 SuccessPalette(float green)
            {
                const float3 ink = float3(32, 35, 38);
                const float3 shadow = float3(39, 136, 92);
                const float3 fill = float3(72, 199, 142);
                const float3 light = float3(145, 228, 181);
                const float3 shine = float3(216, 249, 231);
                // Giá trị 211 là màu vàng nền của cả hai sprite nút. Ánh xạ nó sang màu xanh theo mẫu.
                if (green <= 160) return lerp(ink, shadow, saturate((green - 35) / 125));
                if (green <= 211) return lerp(shadow, fill, (green - 160) / 51);
                if (green <= 231) return lerp(fill, light, (green - 211) / 20);
                return lerp(light, shine, saturate((green - 231) / 16));
            }

            float4 frag(Varyings input) : SV_Target
            {
                float4 texel = tex2D(_MainTex, input.uv);
                float green = IsGammaSpace() ? texel.g : LinearToGammaSpaceExact(texel.g);
                if (green > 35.0 / 255.0)
                {
                    float3 palette = SuccessPalette(green * 255) / 255;
                    texel.rgb = IsGammaSpace() ? palette : float3(GammaToLinearSpaceExact(palette.r),
                        GammaToLinearSpaceExact(palette.g), GammaToLinearSpaceExact(palette.b));
                }
                texel *= input.color;
                #ifdef UNITY_UI_CLIP_RECT
                texel.a *= UnityGet2DClipping(input.localPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(texel.a - .001);
                #endif
                return texel;
            }
            ENDCG
        }
    }
}
