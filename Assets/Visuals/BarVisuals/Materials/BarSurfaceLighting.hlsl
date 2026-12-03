#ifndef BAR_SURFACE_LIGHTING_INCLUDED
#define BAR_SURFACE_LIGHTING_INCLUDED

#pragma target 3.5
#pragma multi_compile _ _FORWARD_PLUS
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
#pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
#pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
#pragma multi_compile_fragment _ _LIGHT_COOKIES

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct BarSurfaceLighting
{
    half3 diffuse;
    half3 specular;
};

void AddBarLight(Light light, half3 normal, half3 view, half wrap, half gloss, inout BarSurfaceLighting result)
{
    half3 radiance = light.color * (light.distanceAttenuation * light.shadowAttenuation);
    half facing = dot(normal, light.direction);
    result.diffuse += radiance * saturate((facing + wrap) / (1.0 + wrap));
    half3 halfway = SafeNormalize(light.direction + view);
    result.specular += radiance * pow(saturate(dot(normal, halfway)), gloss) * saturate(facing);
}

BarSurfaceLighting SampleBarSurfaceLighting(float4 positionCS, float3 positionWS, half3 normal,
    half3 view, half wrap, half gloss)
{
    BarSurfaceLighting result;
    result.diffuse = 0.0;
    result.specular = 0.0;

    half4 shadowMask = half4(1, 1, 1, 1);
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, shadowMask);
    AddBarLight(mainLight, normal, view, wrap, gloss, result);

#if USE_FORWARD_PLUS || defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);

    #if USE_FORWARD_PLUS
    for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
    {
        Light light = GetAdditionalLight(lightIndex, positionWS, shadowMask);
        AddBarLight(light, normal, view, wrap, gloss, result);
    }
    #endif

    uint lightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(lightCount)
        Light light = GetAdditionalLight(lightIndex, positionWS, shadowMask);
        AddBarLight(light, normal, view, wrap, gloss, result);
    LIGHT_LOOP_END
#endif

    return result;
}

#endif
