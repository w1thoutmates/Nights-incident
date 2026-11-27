Shader "Bar/Pour Stream"
{
    Properties
    {
        _LiquidColor ("Liquid Color", Color) = (1, 1, 1, 1)
        _FlowScroll ("Flow Scroll", Float) = 0
    }

    SubShader
    {
        // Draw before other transparents. The depth written by the stream keeps
        // transparent signs, windows and particles behind it from drawing over it.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-499" "RenderType"="Transparent" }

        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LiquidColor;
                float _FlowScroll;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                bool droplet = input.uv.x > 1.5;
                half facet = min(floor(input.uv.x * 6.0), 5.0);
                half shade = 0.76 + 0.34 * abs(facet - 2.5) / 2.5;
                float wave = frac(input.uv.y * 22.0 - _FlowScroll);
                half band = step(0.66, wave) * (1.0 - step(0.85, wave));
                half highlight = droplet ? step(0.45, input.uv.y) * 0.18
                                         : band * (0.04 + 0.16 * step(3.5, facet));
                half3 color = _LiquidColor.rgb * (droplet ? 0.88 : shade);
                color = lerp(color, half3(1.0, 1.0, 1.0), highlight);
                return half4(color, _LiquidColor.a);
            }
            ENDHLSL
        }
    }
}
