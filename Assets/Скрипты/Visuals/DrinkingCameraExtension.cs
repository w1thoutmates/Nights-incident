using Unity.Cinemachine;

internal sealed class DrinkingCameraExtension : CinemachineExtension
{
    internal PlayerDrinking Drinking { get; set; }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage == CinemachineCore.Stage.Finalize && Drinking && Drinking.isActiveAndEnabled)
            state.OrientationCorrection *= Drinking.CameraOffset;
    }
}
