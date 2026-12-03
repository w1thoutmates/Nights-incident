Shader "Bar/Draft Beer Glass"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            Cull Back
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include_with_pragmas "BarSurfaceLighting.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half edge = pow(1.0 - saturate(dot(normal, view)), 3.8);
                BarSurfaceLighting lighting = SampleBarSurfaceLighting(input.positionCS, input.positionWS, normal, view, 0.35, 32.0);
                half3 reflection = lighting.diffuse * (0.02 + 0.32 * edge) + lighting.specular * 0.22;
                half opacity = saturate(dot(reflection, half3(0.2126, 0.7152, 0.0722)));
                return half4(reflection * half3(0.65, 0.78, 0.88), opacity);
            }
            ENDHLSL
        }
    }
}
