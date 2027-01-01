using UnityEngine;

public class FootstepAudio : MonoBehaviour
{
    [Header("References")]
    public ProceduralWalkCycle walker;
    public AudioSource audioSource;        // khusus footstep
    public AudioSource boosterAudioSource; // khusus booster (looping)
    public AudioClip[] clips;              // drag 10 file footstep ke sini
    public AudioClip boosterClip;          // drag file suara booster ke sini

    [Header("Variasi")]
    [Range(0f, 1f)] public float volume = 1f;
    [Range(0f, 1f)] public float boosterVolume = 1f;
    public float minPitch = 0.95f;
    public float maxPitch = 1.05f;

    const float ActiveWeightThreshold = 0.99f;
    const float ZeroWeightThreshold = 0.01f;
    int lastIndex = -1;

    void Awake()
    {
        ConfigureBoosterSource();
    }

    void OnEnable()
    {
        ConfigureBoosterSource();
        if (walker != null) walker.FootLanded += PlayFootstep;
    }

    void OnDisable()
    {
        if (walker != null) walker.FootLanded -= PlayFootstep;
        StopBooster();
    }

    void Update()
    {
        bool hasRig = walker != null && walker.legIKRig != null;
        float weight = hasRig ? walker.legIKRig.weight : 0f;

        bool isZeroWeight = !hasRig || weight <= ZeroWeightThreshold;
        bool isFullWeight = hasRig && weight >= ActiveWeightThreshold;

        // Potong ekor suara langkah saat weight IK sudah 0 (atau rig tidak ada)
        if (isZeroWeight && audioSource != null && audioSource.isPlaying)
            audioSource.Stop();

        // Booster looping saat weight 0; mati saat weight kembali penuh (atau rig hilang)
        if (isZeroWeight)
            PlayBoosterLoop();
        else if (isFullWeight)
            StopBooster();
    }

    void PlayFootstep()
    {
        // Footstep hanya bunyi jika legIKRig ada dan weight-nya penuh (~1)
        if (walker == null || walker.legIKRig == null) return;
        if (walker.legIKRig.weight < ActiveWeightThreshold) return;
        if (audioSource == null || clips == null || clips.Length == 0) return;

        int index = Random.Range(0, clips.Length);
        if (clips.Length > 1 && index == lastIndex)
            index = (index + 1) % clips.Length;
        lastIndex = index;

        audioSource.pitch = Random.Range(minPitch, maxPitch);
        audioSource.PlayOneShot(clips[index], volume * Random.Range(0.85f, 1f));
    }

    void ConfigureBoosterSource()
    {
        if (boosterAudioSource == null) return;
        boosterAudioSource.loop = true;
        boosterAudioSource.playOnAwake = false;
        if (boosterClip != null) boosterAudioSource.clip = boosterClip;
        boosterAudioSource.volume = boosterVolume;
    }

    void PlayBoosterLoop()
    {
        if (boosterAudioSource == null) return;

        AudioClip clipToPlay = boosterClip != null ? boosterClip : boosterAudioSource.clip;
        if (clipToPlay == null) return;

        if (boosterAudioSource.clip != clipToPlay)
            boosterAudioSource.clip = clipToPlay;

        boosterAudioSource.loop = true;
        boosterAudioSource.volume = boosterVolume;

        if (!boosterAudioSource.isPlaying)
            boosterAudioSource.Play();
    }

    void StopBooster()
    {
        if (boosterAudioSource != null && boosterAudioSource.isPlaying)
            boosterAudioSource.Stop();
    }
}