Shader "AlgoVenture/UI/Map Header Progress Fill"
{
    Properties
    {
        [PerRendererData] _MainTex ("Progress track", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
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
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 localPosition : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _ClipRect;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = input.uv;
                output.localPosition = input.vertex.xy;
                return output;
            }

            fixed4 frag(Varyings input) : SV_Target
            {
                // Both images sample the same track. Its lavender interior and purple rim
                // provide the exact coverage of the rounded inner edge at any scale.
                const float rimRed = 94.0 / 255.0;
                const float interiorRed = 216.0 / 255.0;
                float2 endpoints = float2(rimRed, interiorRed);
                #ifndef UNITY_COLORSPACE_GAMMA
                endpoints = float2(GammaToLinearSpaceExact(rimRed), GammaToLinearSpaceExact(interiorRed));
                #endif
                fixed4 track = tex2D(_MainTex, input.uv);
                float coverage = saturate((track.r - endpoints.x) / (endpoints.y - endpoints.x));
                fixed4 fill = input.color;
                fill.a *= coverage * track.a;
                #ifdef UNITY_UI_CLIP_RECT
                fill.a *= UnityGet2DClipping(input.localPosition, _ClipRect);
                #endif
                return fill;
            }
            ENDCG
        }
    }
}
