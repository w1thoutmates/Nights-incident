using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class BarSoundscape : MonoBehaviour
{
    [Serializable]
    private struct FootstepSurface
    {
        public AudioClip[] clips;
        public Collider[] colliders;
        public Transform colliderGroup;
        public bool overlaysGround;
        public bool indoorOnly;
    }

    [Serializable]
    private struct PropSounds
    {
        public AudioClip lift;
        public AudioClip[] contact;
    }

    [Header("Listening area")]
    [SerializeField] private Transform listener;
    [SerializeField] private Bounds interior;

    [Header("Footsteps")]
    [SerializeField] private AudioClip[] defaultSteps;
    [SerializeField] private FootstepSurface[] surfaces = Array.Empty<FootstepSurface>();
    [SerializeField] private Transform[] rugs = Array.Empty<Transform>();
    [SerializeField] private AudioClip[] rugSteps;
    [SerializeField, Min(.1f)] private float playerStride = 2.6f;
    [SerializeField, Min(.1f)] private float guestStride = .76f;
    [SerializeField, Range(0f, 1f)] private float stepVolume = .15f;

    [Header("Guests and traffic")]
    [SerializeField] private AudioClip guestMurmur;
    [SerializeField, Range(0f, 1f)] private float murmurVolume = .1f;
    [SerializeField] private AudioClip carEngine;
    [SerializeField, Range(0f, 1f)] private float carVolume = .31f;
    [SerializeField, Range(0f, 1f)] private float indoorCarGain = .43f;
    [SerializeField, Min(1f)] private float carRange = 56f;

    [Header("Bar work")]
    [SerializeField] private PropSounds glass;
    [SerializeField] private PropSounds bottle;
    [SerializeField] private PropSounds shaker;
    [SerializeField] private PropSounds otherProp;
    [SerializeField] private AudioClip pourIntoGlass;
    [SerializeField] private AudioClip pourIntoShaker;
    [SerializeField] private AudioClip mixInShaker;
    [SerializeField] private AudioClip emptyIntoSink;
    [SerializeField] private AudioClip glassWashLoop;
    [SerializeField, Range(0f, 1f)] private float propVolume = .44f;
    [SerializeField, Range(0f, 1f)] private float pourVolume = .42f;
    [SerializeField, Range(0f, 1f)] private float shakeVolume = .35f;

    private static BarSoundscape active;
    private readonly System.Random variation = new System.Random();
    private const float SurfaceOverlap = .055f;
    private readonly RaycastHit[] groundHits = new RaycastHit[32];
    private readonly Dictionary<Collider, int> surfaceByCollider = new Dictionary<Collider, int>();
    private readonly List<MeshRenderer> rugMeshes = new List<MeshRenderer>();
    private readonly AudioSource[] propSources = new AudioSource[4];
    private int nextPropSource;

    internal static BarSoundscape For(Component owner) =>
        active && active.gameObject.scene == owner.gameObject.scene ? active : null;

    private void OnEnable()
    {
        active = this;
        surfaceByCollider.Clear();
        for (int i = 0; i < surfaces.Length; i++)
        {
            FootstepSurface surface = surfaces[i];
            foreach (Collider collider in surface.colliders ?? Array.Empty<Collider>())
                if (collider) surfaceByCollider.TryAdd(collider, i);
            if (surface.colliderGroup)
            {
                foreach (Collider collider in surface.colliderGroup.GetComponentsInChildren<Collider>(true))
                    surfaceByCollider.TryAdd(collider, i);
            }
        }
        rugMeshes.Clear();
        foreach (Transform rug in rugs)
        {
            if (rug) rugMeshes.AddRange(rug.GetComponentsInChildren<MeshRenderer>(true));
        }
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        foreach (AudioSource source in propSources)
            if (source) source.Stop();
    }

    private bool IsOnRug(Vector3 groundPoint)
    {
        foreach (MeshRenderer rug in rugMeshes)
        {
            if (!rug || !rug.gameObject.activeInHierarchy) continue;
            Bounds bounds = rug.bounds;
            bounds.Expand(new Vector3(0f, .32f, 0f));
            if (bounds.Contains(groundPoint)) return true;
        }
        return false;
    }

    internal void Step(Transform actor, Vector3 feet, Vector3 delta, bool player, float strideScale,
        float volumeScale, ref float travelled, ref AudioSource source)
    {
        delta.y = 0f;
        float distance = delta.magnitude;
        if (distance <= .0001f) return;
        float stride = (player ? playerStride : guestStride) * strideScale;
        travelled += distance;
        if (travelled < stride) return;
        travelled %= stride;

        PlayStep(actor, feet, player, volumeScale, ref source);
    }

    internal void GuestStep(Transform guest, Vector3 contact, ref AudioSource source) =>
        PlayStep(guest, contact, false, .72f, ref source);

    internal static bool IsGroundContact(RaycastHit hit) =>
        hit.normal.y >= .45f && !hit.rigidbody && !(hit.collider is CharacterController) &&
        !hit.collider.GetComponentInParent<Customer>();

    private void PlayStep(Transform actor, Vector3 feet, bool player, float volumeScale, ref AudioSource source)
    {
        int count = Physics.RaycastNonAlloc(feet + Vector3.up * .32f, Vector3.down, groundHits,
            player ? .74f : 2.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        int nearest = -1;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if ((nearest >= 0 && hit.distance >= groundHits[nearest].distance) || !IsGroundContact(hit)) continue;
            nearest = i;
        }
        if (nearest < 0) return;
        RaycastHit ground = groundHits[nearest];

        // Painted grass and planter meshes can overlap the underlying street collider.
        int surfaceIndex = surfaces.Length;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.normal.y < .45f || hit.rigidbody || hit.distance > ground.distance + SurfaceOverlap ||
                !surfaceByCollider.TryGetValue(hit.collider, out int index) || index >= surfaceIndex) continue;
            FootstepSurface surface = surfaces[index];
            if (i != nearest && !surface.overlaysGround) continue;
            if (surface.indoorOnly && !interior.Contains(hit.point)) continue;
            surfaceIndex = index;
        }

        bool onRug = IsOnRug(feet);
        AudioClip[] clips = onRug ? rugSteps :
            surfaceIndex < surfaces.Length ? surfaces[surfaceIndex].clips : defaultSteps;
        AudioClip clip = Pick(clips, source ? source.clip : null);
        if (!clip) return;
        if (!source)
        {
            source = CreateSource(actor, "Footsteps", 10f);
            source.minDistance = 1.8f;
        }
        source.transform.position = feet;
        source.Stop();
        source.pitch = .98f + (float)variation.NextDouble() * .04f;
        source.clip = clip;
        source.volume = stepVolume * volumeScale * (onRug ? .78f : 1f);
        source.Play();
    }

    internal void GuestVoice(Transform guest, Vector3 position, bool speaking, ref AudioSource source)
    {
        if (!source && (!speaking || !guestMurmur)) return;
        if (!source)
        {
            source = CreateSource(guest, "Conversation", 10f);
            source.volume = 0f;
            source.pitch = .92f + (float)variation.NextDouble() * .16f;
        }

        source.transform.position = position;
        float target = speaking ? murmurVolume : 0f;
        float volume = Mathf.MoveTowards(source.volume, target, Time.deltaTime * 1.2f);
        if (speaking && !source.isPlaying && guestMurmur)
        {
            source.clip = guestMurmur;
            source.loop = true;
            source.time = (float)variation.NextDouble() * guestMurmur.length;
            source.Play();
        }
        source.volume = volume;
        if (volume <= 0f && !speaking) source.Stop();
    }

    internal void UpdateCarEngine(Transform vehicle, Vector3 position, bool moving, bool heavy,
        ref AudioSource source, ref AudioLowPassFilter filter)
    {
        if (!listener || !carEngine || !moving)
        {
            if (source && source.isPlaying) source.Stop();
            return;
        }
        bool muffled = interior.Contains(listener.position);
        if (!source)
        {
            source = CreateSource(vehicle, "Engine and tyres", carRange);
            source.minDistance = 2.5f;
            source.dopplerLevel = .45f;
            source.pitch = heavy ? .76f : .91f + (float)variation.NextDouble() * .13f;
            source.volume = 0f;
            filter = source.gameObject.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = muffled ? 1100f : 18000f;
        }
        source.transform.position = position;
        float blend = 1f - Mathf.Exp(-8f * Time.deltaTime);
        filter.cutoffFrequency = Mathf.Lerp(filter.cutoffFrequency, muffled ? 1100f : 18000f, blend);
        float volume = Mathf.Lerp(source.volume, carVolume * (muffled ? indoorCarGain : 1f), blend);
        SetLoop(source, carEngine, volume);
    }

    internal bool PlayProp(Usable vessel, Vector3 position, bool lifting, float gain = 1f)
    {
        PropSounds sounds = vessel is Bottle ? bottle :
            vessel is Container container ? (container.isShaker ? shaker : glass) : otherProp;
        AudioClip clip = lifting ? sounds.lift : Pick(sounds.contact);
        if (!clip) return false;
        PlayAt(clip, position, propVolume * gain);
        return true;
    }

    internal void PlayDrain(Vector3 position, float fill) =>
        PlayAt(emptyIntoSink, position, pourVolume * Mathf.Lerp(.4f, 1f, fill));

    internal void PlayGlassWash(Transform owner, Vector3 position, ref AudioSource source)
    {
        if (!glassWashLoop) return;
        if (!source) source = CreateSource(owner, "Washing glasses", 7f);
        source.transform.position = position;
        SetLoop(source, glassWashLoop, pourVolume);
    }

    internal void UpdateBarWork(Transform owner, Vector3 position, Container receiver, float flow, bool mixing,
        ref AudioSource source)
    {
        AudioClip clip = mixing ? mixInShaker :
            flow > 0f ? (receiver && receiver.isShaker ? pourIntoShaker : pourIntoGlass) : null;
        if (!source && !clip) return;
        if (!source) source = CreateSource(owner, "Pouring and mixing", 7f);
        source.transform.position = position;
        SetLoop(source, clip, mixing ? shakeVolume : pourVolume * Mathf.Sqrt(flow));
    }

    private void PlayAt(AudioClip clip, Vector3 position, float volume)
    {
        if (!clip) return;
        ref AudioSource source = ref propSources[nextPropSource];
        nextPropSource = (nextPropSource + 1) % propSources.Length;
        if (!source) source = CreateSource(transform, "Bar props", 10f);
        source.Stop();
        source.transform.position = position;
        OneShot(source, clip, volume);
    }

    private AudioClip Pick(AudioClip[] clips, AudioClip previous = null)
    {
        if (clips == null || clips.Length == 0) return null;
        int previousIndex = previous && clips.Length > 1 ? Array.IndexOf(clips, previous) : -1;
        int index = variation.Next(previousIndex < 0 ? clips.Length : clips.Length - 1);
        if (previousIndex >= 0 && index >= previousIndex) index++;
        return clips[index];
    }

    private void OneShot(AudioSource source, AudioClip clip, float volume)
    {
        source.pitch = .93f + (float)variation.NextDouble() * .14f;
        source.PlayOneShot(clip, volume);
    }

    private static void SetLoop(AudioSource source, AudioClip clip, float volume)
    {
        if (!clip || volume <= 0f)
        {
            if (source.isPlaying) source.Stop();
            return;
        }
        source.volume = volume;
        if (source.clip == clip && source.isPlaying) return;
        source.clip = clip;
        source.loop = true;
        source.Play();
    }

    private static AudioSource CreateSource(Transform parent, string label, float range)
    {
        GameObject emitter = new GameObject(label);
        emitter.transform.SetParent(parent, false);
        AudioSource source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.volume = 1f;
        source.spatialBlend = range > 0f ? 1f : 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.dopplerLevel = 0f;
        source.minDistance = 1f;
        source.maxDistance = Mathf.Max(1f, range);
        return source;
    }
}
