using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class ShiftInteriorLighting
{
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    private readonly Light[] _switchedLights;
    private readonly Transform[] _interiors;
    private readonly Transform _sparksLightRoot;
    private readonly Dictionary<Light, bool> _lights = new Dictionary<Light, bool>();
    private readonly List<SurfaceLighting> _surfaces = new List<SurfaceLighting>();
    private readonly List<EmissionOverride> _emissions = new List<EmissionOverride>();

    internal ShiftInteriorLighting(Light[] switchedLights, Transform[] interiors, Transform sparksLightRoot)
    {
        _switchedLights = switchedLights ?? Array.Empty<Light>();
        _interiors = interiors ?? Array.Empty<Transform>();
        _sparksLightRoot = sparksLightRoot;
    }

    internal void SetPower(bool on)
    {
        if (on)
        {
            foreach (var light in _lights)
                if (light.Key) light.Key.enabled = light.Value;
            foreach (var surface in _surfaces) surface.Restore();
            foreach (var emission in _emissions) emission.Restore();
            _lights.Clear();
            _surfaces.Clear();
            _emissions.Clear();
            return;
        }

        foreach (Light light in _switchedLights) SwitchOff(light);
        var visited = new HashSet<Renderer>();
        foreach (Transform interior in _interiors)
        {
            if (!interior) continue;
            foreach (Light light in interior.GetComponentsInChildren<Light>(true)) SwitchOff(light);
            foreach (MeshRenderer surface in interior.GetComponentsInChildren<MeshRenderer>(true))
                if (visited.Add(surface)) SwitchOff(surface);
        }
    }

    private void SwitchOff(Light light)
    {
        if (!light || (_sparksLightRoot && light.transform.IsChildOf(_sparksLightRoot))) return;
        if (_lights.TryAdd(light, light.enabled))
            light.enabled = false;
    }

    private void SwitchOff(Renderer renderer)
    {
        // A baked light keeps illuminating mapped surfaces after its Light component is disabled.
        _surfaces.Add(new SurfaceLighting(renderer));
        renderer.lightmapIndex = -1;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        Material[] materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            Material material = materials[i];
            if (!material || !material.IsKeywordEnabled("_EMISSION") || !material.HasColor(EmissionColor))
                continue;

            var original = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(original, i);
            var dark = new MaterialPropertyBlock();
            if (original.isEmpty) renderer.GetPropertyBlock(dark);
            else renderer.GetPropertyBlock(dark, i);
            dark.SetColor(EmissionColor, Color.black);
            renderer.SetPropertyBlock(dark, i);
            _emissions.Add(new EmissionOverride(renderer, i, original));
        }
    }

    private readonly struct SurfaceLighting
    {
        private readonly Renderer _renderer;
        private readonly int _lightmapIndex;
        private readonly LightProbeUsage _lightProbes;
        private readonly ReflectionProbeUsage _reflectionProbes;

        internal SurfaceLighting(Renderer renderer)
        {
            _renderer = renderer;
            _lightmapIndex = renderer.lightmapIndex;
            _lightProbes = renderer.lightProbeUsage;
            _reflectionProbes = renderer.reflectionProbeUsage;
        }

        internal void Restore()
        {
            if (!_renderer) return;
            _renderer.lightmapIndex = _lightmapIndex;
            _renderer.lightProbeUsage = _lightProbes;
            _renderer.reflectionProbeUsage = _reflectionProbes;
        }
    }

    private readonly struct EmissionOverride
    {
        private readonly Renderer _renderer;
        private readonly int _slot;
        private readonly MaterialPropertyBlock _original;

        internal EmissionOverride(Renderer renderer, int slot, MaterialPropertyBlock original)
        {
            _renderer = renderer;
            _slot = slot;
            _original = original;
        }

        internal void Restore()
        {
            if (_renderer) _renderer.SetPropertyBlock(_original.isEmpty ? null : _original, _slot);
        }
    }
}
