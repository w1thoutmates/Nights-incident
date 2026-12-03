Shader "Bar/Lit Label"
{
    Properties
    {
        _MainTex ("Font atlas", 2D) = "white" {}
        _FaceColor ("Face color", Color) = (1, 1, 1, 1)
        _FaceDilate ("Face dilation", Range(-1, 1)) = 0
        _OutlineColor ("Outline color", Color) = (0, 0, 0, 1)
        _OutlineWidth ("Outline width", Range(0, 1)) = 0
        _OutlineSoftness ("Outline softness", Range(0, 1)) = 0
        _UnderlayColor ("Underlay color", Color) = (0, 0, 0, 0.5)
        _UnderlayOffsetX ("Underlay offset X", Range(-1, 1)) = 0
        _UnderlayOffsetY ("Underlay offset Y", Range(-1, 1)) = 0
        _UnderlayDilate ("Underlay dilation", Range(-1, 1)) = 0
        _UnderlaySoftness ("Underlay softness", Range(0, 1)) = 0
        _WeightNormal ("Normal weight", Float) = 0
        _WeightBold ("Bold weight", Float) = 0.75
        [HideInInspector] _GradientScale ("Gradient scale", Float) = 5
        [HideInInspector] _ScaleRatioA ("Face scale ratio", Float) = 1
        [HideInInspector] _ScaleRatioC ("Underlay scale ratio", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _ UNDERLAY_ON
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include_with_pragmas "BarSurfaceLighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                half4 _FaceColor;
                half4 _OutlineColor;
                half4 _UnderlayColor;
                half _FaceDilate, _OutlineWidth, _OutlineSoftness;
                half _UnderlayOffsetX, _UnderlayOffsetY, _UnderlayDilate, _UnderlaySoftness;
                half _WeightNormal, _WeightBold, _GradientScale, _ScaleRatioA, _ScaleRatioC;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 atlasUV : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 atlasUV : TEXCOORD2;
                half threshold : TEXCOORD3;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.atlasUV = input.atlasUV.xy;
                half weight = input.atlasUV.w < 0.0 ? _WeightBold : _WeightNormal;
                output.threshold = 0.5 - (weight * 0.25 + _FaceDilate) * _ScaleRatioA * 0.5;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half sdf = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.atlasUV).a;
                half antialias = max(fwidth(sdf), 0.001);
                half width = antialias + _OutlineSoftness * _ScaleRatioA;
                half outline = _OutlineWidth * _ScaleRatioA * 0.5;
                half face = saturate((sdf - input.threshold - outline) / width + 0.5);
                half border = saturate((sdf - input.threshold + outline) / width + 0.5) - face;
                half alpha = face * _FaceColor.a + border * _OutlineColor.a;
                half3 ink = face * _FaceColor.rgb * _FaceColor.a * input.color.rgb;
                ink += border * _OutlineColor.rgb * _OutlineColor.a;

                #if defined(UNDERLAY_ON)
                float2 offset = float2(_UnderlayOffsetX, _UnderlayOffsetY) *
                    (_GradientScale * _ScaleRatioC) * _MainTex_TexelSize.xy;
                half shadow = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.atlasUV - offset).a;
                half dilate = _UnderlayDilate * _ScaleRatioC * 0.5;
                half underlay = saturate((shadow - input.threshold + dilate) /
                    (antialias + _UnderlaySoftness * _ScaleRatioC) + 0.5) * _UnderlayColor.a * (1.0 - alpha);
                ink += underlay * _UnderlayColor.rgb;
                alpha += underlay;
                #endif

                clip(alpha - 0.001);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 normal = normalize(input.normalWS);
                normal *= dot(normal, view) < 0.0 ? -1.0 : 1.0;
                BarSurfaceLighting lighting = SampleBarSurfaceLighting(input.positionCS, input.positionWS, normal, view, 0.25, 16.0);
                return half4(ink * lighting.diffuse, alpha) * input.color.a;
            }
            ENDHLSL
        }
    }
}
