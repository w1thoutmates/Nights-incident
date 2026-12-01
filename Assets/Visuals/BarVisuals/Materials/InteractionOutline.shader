Shader "Hidden/NightsIncident/InteractionOutline"
{
    Properties
    {
        _OutlineColor ("Outline color", Color) = (1, 0.94, 0.76, 1)
        _Thickness ("Thickness in pixels", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Silhouette"
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 MaskVertex(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 MaskFragment() : SV_Target
            {
                return 1;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment OutlineFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _Thickness;
            CBUFFER_END

            half Coverage(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).r;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half center = Coverage(uv);
                float2 offset = _Thickness / _ScaledScreenParams.xy;
                float2 diagonal = offset * 0.70710678;

                half edge = max(Coverage(uv + float2(offset.x, 0)), Coverage(uv - float2(offset.x, 0)));
                edge = max(edge, max(Coverage(uv + float2(0, offset.y)), Coverage(uv - float2(0, offset.y))));
                edge = max(edge, max(Coverage(uv + diagonal), Coverage(uv - diagonal)));
                diagonal.y = -diagonal.y;
                edge = max(edge, max(Coverage(uv + diagonal), Coverage(uv - diagonal)));

                return half4(_OutlineColor.rgb, _OutlineColor.a * saturate(edge - center));
            }
            ENDHLSL
        }
    }
}
