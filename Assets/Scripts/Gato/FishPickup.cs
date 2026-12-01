using System.Collections;
using CuatroPatasVR.Comun;
using UnityEngine;
using UnityEngine.Rendering;

public class FishPickup : MonoBehaviour
{
    public float hungerAmount = 18f;
    public float pickupDistance = 1.5f;
    public float floatAmplitude = 0.15f;
    public float floatFrequency = 1.5f;
    public float rotationSpeed = 25f;
    public float consumeDuration = 0.18f;

    SphereCollider pickupTrigger;
    Renderer[] fishRenderers;
    bool[] rendererDefaults;
    bool pickupTriggerDefault;
    Vector3 startPosition;
    float floatPhase;
    bool consumed;
    bool visibleForCatRole;
    bool visibilityInitialized;

    static AudioClip sharedPickupClip;
    static Texture2D sharedSparkleTex;
    static Material sharedSparkleMat;

    void Awake()
    {
        pickupTrigger = GetComponent<SphereCollider>();
        if (pickupTrigger == null)
            pickupTrigger = gameObject.AddComponent<SphereCollider>();
        pickupTrigger.isTrigger = true;
        pickupTriggerDefault = pickupTrigger.enabled;

        fishRenderers = GetComponentsInChildren<Renderer>(true);
        rendererDefaults = new bool[fishRenderers.Length];
        for (int i = 0; i < fishRenderers.Length; i++)
            rendererDefaults[i] = fishRenderers[i] != null && fishRenderers[i].enabled;
    }

    void Start()
    {
        startPosition = transform.position;
        floatPhase = Random.Range(0f, Mathf.PI * 2f);
    }

    void Update()
    {
        bool showForCat = GameManager.Instance != null &&
                          GameManager.Instance.data != null &&
                          GameManager.Instance.data.role == PlayerRole.CatPlayer;
        if (!visibilityInitialized || showForCat != visibleForCatRole)
            SetVisibleForCatRole(showForCat);

        if (consumed) return;
        if (!showForCat) return;

        transform.position = startPosition +
            Vector3.up * (Mathf.Sin(Time.time * floatFrequency + floatPhase) * floatAmplitude);
        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);
    }

    void SetVisibleForCatRole(bool visible)
    {
        for (int i = 0; i < fishRenderers.Length; i++)
        {
            if (fishRenderers[i] != null)
                fishRenderers[i].enabled = visible && rendererDefaults[i];
        }

        if (pickupTrigger != null)
            pickupTrigger.enabled = visible && !consumed && pickupTriggerDefault;

        visibleForCatRole = visible;
        visibilityInitialized = true;
    }

    void OnTriggerEnter(Collider other) => TryPickup(other);

    void OnTriggerStay(Collider other) => TryPickup(other);

    void TryPickup(Collider other)
    {
        if (consumed) return;

        var cat = other.GetComponentInParent<CatModeController>();
        if (cat == null || !cat.IsPlayerControlled ||
            Vector3.Distance(cat.transform.position, transform.position) > pickupDistance)
            return;

        consumed = true;
        if (HouseManager.Instance != null)
        {
            HouseManager.Instance.FeedCat(hungerAmount);
            HouseManager.Instance.Notify($"+{Mathf.RoundToInt(hungerAmount)}% Hambre · ¡Pez delicioso!");
        }
        else
        {
            var gm = GameManager.Get();
            gm.data.hunger = Mathf.Min(100f, gm.data.hunger + hungerAmount);
            gm.Save();
        }

        SpawnPickupFeedback(transform.position);

        if (pickupTrigger != null) pickupTrigger.enabled = false;
        StartCoroutine(Consume());
    }

    static void SpawnPickupFeedback(Vector3 worldPos)
    {
        if (sharedPickupClip == null)
            sharedPickupClip = GeneratePickupChime();
        AudioSource.PlayClipAtPoint(sharedPickupClip, worldPos, 0.45f);

        if (sharedSparkleTex == null)
            sharedSparkleTex = GenerateSparkleTex();
        if (sharedSparkleMat == null)
            sharedSparkleMat = CreateSparkleMat(sharedSparkleTex);

        var fxGo = new GameObject("DestellosPezRuntime");
        fxGo.transform.position = worldPos + Vector3.up * 0.15f;

        var ps = fxGo.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.6f;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 24;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.88f, 0.35f, 0.95f),
            new Color(0.45f, 0.95f, 1f, 0.95f));
        main.gravityModifier = 0.35f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.25f;

        var em = ps.emission;
        em.enabled = false;

        var rend = ps.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = sharedSparkleMat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;

        ps.Emit(18);
        Destroy(fxGo, 0.8f);
    }

    static AudioClip GeneratePickupChime()
    {
        const int sampleRate = 44100;
        const int length = (int)(sampleRate * 0.28f);
        float[] data = new float[length];

        for (int i = 0; i < length; i++)
        {
            float t = (float)i / sampleRate;
            float freq = t < 0.12f ? 659.25f : 880f;
            float localT = t < 0.12f ? t : (t - 0.12f);
            float env = Mathf.Exp(-14f * localT) * Mathf.Clamp01(localT / 0.01f);
            float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f +
                         Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.2f;
            data[i] = Mathf.Clamp(wave * env * 0.45f, -0.8f, 0.8f);
        }

        var clip = AudioClip.Create("Audio_PezPickupRuntime", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static Texture2D GenerateSparkleTex()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Tex_PezSparkleRuntime",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f;
                float r = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny));
                float a = Mathf.Pow(1f - r, 2.2f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    static Material CreateSparkleMat(Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        var mat = new Material(shader) { name = "Mat_PezSparkleRuntime", mainTexture = tex };
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }

    IEnumerator Consume()
    {
        Vector3 initialScale = transform.localScale;
        float elapsed = 0f;
        while (elapsed < consumeDuration)
        {
            elapsed += Time.deltaTime;
            transform.localScale = Vector3.Lerp(initialScale, Vector3.zero, elapsed / consumeDuration);
            yield return null;
        }
        Destroy(gameObject);
    }
}
