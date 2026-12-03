using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class IntoxicationFeature : FullScreenPassRendererFeature
{
    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private Material _runtimeMaterial;

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;
        if (!Application.isPlaying || !passMaterial || camera.cameraType != CameraType.Game ||
            !camera.TryGetComponent(out PlayerDrinking player) || !player.isActiveAndEnabled ||
            player.EffectStrength <= 0f)
            return;

        if (!_runtimeMaterial) _runtimeMaterial = CoreUtils.CreateEngineMaterial(passMaterial.shader);
        _runtimeMaterial.SetFloat(StrengthId, player.EffectStrength);
        Material asset = passMaterial;
        passMaterial = _runtimeMaterial;
        base.AddRenderPasses(renderer, ref renderingData);
        passMaterial = asset;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        CoreUtils.Destroy(_runtimeMaterial);
        _runtimeMaterial = null;
    }
}
