Shader "Bar/Draft Beer"
{
    Properties
    {
        _BaseColor ("Beer tint", Color) = (0.9, 0.46, 0.09, 1)
        _FoamColor ("Foam tint", Color) = (1, 0.94, 0.77, 1)
        _FoamDepth ("Foam thickness", Range(0.05, 0.35)) = 0.19
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "BarSurfaceLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _FoamColor;
                half _FoamDepth;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half top : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionOS = input.positionOS;
                float3 body = input.positionOS;
                float heightMeters = length(TransformObjectToWorldDir(float3(0, body.y, 0), false));
                body.xz *= 1.10 + 1.35 * heightMeters;
                output.positionWS = TransformObjectToWorld(body);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.top = saturate(input.normalOS.y);
                return output;
            }

            float2 CellOffset(float2 cell)
            {
                return frac(sin(float2(dot(cell, float2(127.1, 311.7)),
                    dot(cell, float2(269.5, 183.3)))) * 43758.5453);
            }

            half CellBubbles(float2 coordinates, float columns, half size, half density)
            {
                float2 cell = floor(coordinates);
                cell.x = cell.x - columns * floor(cell.x / columns);
                float2 offset = CellOffset(cell);
                float2 delta = frac(coordinates) - lerp(0.26, 0.74, offset);
                half radius = size * lerp(0.3, 1.0, offset.y);
                half distanceToCenter = length(delta);
                half edge = max(fwidth(distanceToCenter), 0.02);
                half circle = 1.0 - smoothstep(radius - edge, radius + edge, distanceToCenter);
                half hollow = smoothstep(radius * 0.3, radius * 0.8, distanceToCenter);
                return circle * lerp(0.25, 1.0, hollow) * step(offset.x, density);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionOS; // LiquidCylinder spans 0 to 1 from bottom to top.
                float angle = atan2(p.z, p.x + 0.00001) / TWO_PI + 0.5;
                half crest = 0.012 * sin(angle * TWO_PI * 5.0) + 0.007 * sin(angle * TWO_PI * 13.0);
                half foam = smoothstep(1.0 - _FoamDepth + crest - 0.012,
                    1.0 - _FoamDepth + crest + 0.012, p.y);

                half bubbles = CellBubbles(float2(angle * 28.0, p.y * 13.0 - _Time.y * 1.8), 28.0, 0.17, 0.34);
                bubbles += CellBubbles(float2(angle * 41.0 + 0.5, p.y * 22.0 - _Time.y * 3.1), 41.0, 0.10, 0.25);
                float2 foamUV = lerp(float2(angle * 46.0, p.y * 34.0), p.xz * 16.0, input.top);
                half foamCells = CellBubbles(foamUV, 46.0, 0.36, 0.94);
                half grain = CellBubbles(foamUV * 2.0 + 5.3, 92.0, 0.28, 0.85);

                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                BarSurfaceLighting lighting = SampleBarSurfaceLighting(input.positionCS, input.positionWS, normal, view, 0.35, 22.0);
                half rim = pow(1.0 - saturate(dot(normal, view)), 3.0);
                half heightTint = lerp(0.56, 1.0, saturate(p.y * 1.3));
                half3 amber = _BaseColor.rgb * (heightTint * (0.78 + 0.23 * rim) + 0.2 * bubbles);
                amber += half3(1.0, 0.66, 0.26) * bubbles * 0.24;
                half3 head = _FoamColor.rgb * (0.83 + 0.16 * input.top - 0.15 * foamCells - 0.08 * grain);
                half3 color = lerp(amber, head, foam) * lighting.diffuse;
                color += lighting.specular * lerp(0.22, 0.04, foam);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
