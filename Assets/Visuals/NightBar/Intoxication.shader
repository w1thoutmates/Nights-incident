Shader "Hidden/NightBar/Intoxication"
{
    Properties
    {
        _Strength("Strength", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Intoxication"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
            CBUFFER_END

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 center = uv - 0.5;
                float2 aspect = float2(_ScreenParams.x / _ScreenParams.y, 1.0);
                float radius = length(center * aspect);
                float time = _Time.y;
                float ripple = sin(radius * 19.0 - time * 2.4);
                float wave = sin(uv.y * 12.0 + uv.x * 4.0 - time * 1.6);
                float2 bend = center * ripple * 0.023 + float2(wave, cos(uv.x * 11.0 + time * 1.3)) * 0.009;
                float2 split = (center * (0.023 + ripple * 0.009) + float2(wave * 0.004, 0.0)) * _Strength;
                float2 warped = uv + bend * _Strength;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, warped);
                color.r = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, warped + split).r;
                color.b = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, warped - split).b;

                float3 hsv = RgbToHsv(max(color.rgb, 0.0));
                hsv.x = frac(hsv.x + (wave * 0.14 + ripple * 0.13) * _Strength);
                color.rgb = HsvToRgb(hsv);
                return color;
            }
            ENDHLSL
        }
    }
}
