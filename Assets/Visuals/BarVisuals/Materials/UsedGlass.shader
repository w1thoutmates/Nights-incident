Shader "Bar/Used Glass"
{
    Properties
    {
        _SmudgeColor ("Cloudy Film", Color) = (0.82, 0.77, 0.68, 0.76)
        _ResidueColor ("Drink Residue", Color) = (0.66, 0.40, 0.19, 0.78)
    }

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

            CBUFFER_START(UnityPerMaterial)
                half4 _SmudgeColor;
                half4 _ResidueColor;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            float Drip(float2 uv, float column, float end, float width)
            {
                float bend = 0.009 * sin(uv.y * 22.0 + column * TWO_PI);
                float distance = abs(frac(uv.x - column + bend + 0.5) - 0.5);
                float tail = smoothstep(end, end + 0.045, uv.y);
                float head = 1.0 - smoothstep(0.44, 0.51, uv.y);
                return (1.0 - smoothstep(width * 0.38, width, distance)) * tail * head;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // The tumbler's V runs up the outside wall, across the lip and down into the bowl.
                float u = input.uv.x * TWO_PI;
                float v = input.uv.y;
                float mottling = 0.5 + 0.25 * sin(7.0 * u + 36.0 * v) + 0.25 * sin(13.0 * u - 53.0 * v);
                float rimWidth = 0.049 + 0.014 * sin(3.0 * u) + 0.008 * sin(7.0 * u + 1.4);
                float rim = (1.0 - smoothstep(0.009, rimWidth, abs(v - 0.526))) * (0.48 + 0.52 * mottling);

                float drips = max(Drip(input.uv, 0.18, 0.26, 0.018), Drip(input.uv, 0.24, 0.34, 0.008));
                drips = max(drips, Drip(input.uv, 0.65, 0.31, 0.022));
                float bottomEdge = 0.864 + 0.013 * sin(3.0 * u) + 0.007 * sin(9.0 * u);
                float residue = max(0.7 * drips, smoothstep(bottomEdge, 0.92, v) * (0.68 + 0.32 * mottling));

                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                BarSurfaceLighting lighting = SampleBarSurfaceLighting(input.positionCS, input.positionWS, normal, view, 0.35, 28.0);
                half edge = pow(1.0 - saturate(dot(normal, view)), 3.8);
                half3 reflection = (lighting.diffuse * (0.03 + 0.24 * edge) + lighting.specular * 0.18)
                    * half3(0.65, 0.78, 0.88);
                half glassOpacity = saturate(0.13 + dot(reflection, half3(0.2126, 0.7152, 0.0722)));

                half filmOpacity = rim * _SmudgeColor.a;
                half residueOpacity = residue * _ResidueColor.a;
                half3 surfaceLight = 0.12 + EvaluateAmbientProbeSRGB(normal) + lighting.diffuse;
                half3 color = reflection * (1.0 - filmOpacity) + _SmudgeColor.rgb * surfaceLight * filmOpacity;
                color = color * (1.0 - residueOpacity) + _ResidueColor.rgb * surfaceLight * residueOpacity;
                half opacity = 1.0 - (1.0 - glassOpacity) * (1.0 - filmOpacity) * (1.0 - residueOpacity);
                return half4(color, opacity);
            }
            ENDHLSL
        }
    }
}
