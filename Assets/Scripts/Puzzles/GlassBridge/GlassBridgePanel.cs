using TMPro;
using UnityEngine;

// Keep this component on the fixed panel root; only hide its visual/collider.
public class GlassBridgePanel : MonoBehaviour
{
    [SerializeField] private Collider surface;
    [SerializeField] private GameObject visual;
    [SerializeField] private TMP_Text answerLabel;
    [SerializeField] private ParticleSystem breakEffect;
    private bool broken;
    [Header("Glass break SFX (optional)")]
    [SerializeField] private AudioClip[] breakSounds;
    [SerializeField, Range(0f, 1f)] private float breakVolume = 0.8f;
    private AudioSource breakSource;

    [Header("Player detection")]
    [SerializeField, Min(0f)] private float footCheckRadius = 0.3f;
    [SerializeField, Min(0.01f)] private float footCheckDepth = 0.65f;

    public bool IsUnder(Vector3 foot, float maxFootGap = float.PositiveInfinity)
    {
        if (broken || surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy)
            return false;

        const float originHeight = 0.25f;
        Vector3 origin = foot + Vector3.up * originHeight;
        float distance = originHeight + Mathf.Min(footCheckDepth, maxFootGap);
        if (surface.Raycast(new Ray(origin, Vector3.down), out _, distance)) return true;

        // Sample the player's footprint as well as its centre: the capsule can
        // still stand on an edge while the centre ray misses the glass.
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI * 0.25f;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * footCheckRadius;
            if (surface.Raycast(new Ray(origin + offset, Vector3.down), out _, distance)) return true;
        }
        return false;
    }

    public void ShowAnswer(string answer)
    {
        if (answerLabel != null) answerLabel.text = answer;
    }
    public void SetAnswerFont(TMP_FontAsset font)
    { GlassBridgePuzzleManager.ApplyVietnameseFont(answerLabel, font); }

    public void SetBroken(bool value, bool playSound = true, bool supportsPlayers = true)
    {
        if (value && !broken && playSound && breakSounds != null && breakSounds.Length > 0)
        {
            var clip = breakSounds[Random.Range(0, breakSounds.Length)];
            if (clip != null)
            {
                if (breakSource == null)
                {
                    var emitter = new GameObject("Glass break SFX");
                    emitter.transform.SetParent(transform, false);
                    breakSource = emitter.AddComponent<AudioSource>();
                    breakSource.playOnAwake = false;
                    breakSource.spatialBlend = 1f;
                    breakSource.minDistance = 3f;
                    breakSource.maxDistance = 35f;
                    breakSource.rolloffMode = AudioRolloffMode.Linear;
                    breakSource.dopplerLevel = 0f;
                }
                if (surface != null) breakSource.transform.position = surface.bounds.center;
                breakSource.PlayOneShot(clip, breakVolume * (SettingsManager.Instance != null ? SettingsManager.Instance.SfxVolume : 1f));
            }
        }
        if (value && !broken && breakEffect != null) breakEffect.Play();
        if (!value && breakEffect != null) breakEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        broken = value;
        if (surface != null) surface.enabled = !value && supportsPlayers;
        if (visual != null) visual.SetActive(!value);
        if (answerLabel != null) answerLabel.gameObject.SetActive(!value);
    }
}
