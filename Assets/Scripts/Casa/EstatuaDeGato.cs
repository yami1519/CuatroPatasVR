using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using CuatroPatasVR.Comun;

// Va en el objeto EstatuaGato, junto a un Interactable de tipo Estatua.
// Un solo botón rota entre formas: humano -> gato 1 -> gato 2 -> gato 3 -> humano.
// El sistema existente (CatModeController) hace todo el trabajo de cámaras y control.
public class EstatuaDeGato : MonoBehaviour
{
    [Header("Textos del prompt")]
    public string labelGato = "Cambiar a gato";
    public string labelCambioGato = "Cambiar de gato";
    public string labelHumano = "Volver a humano";
    public float rangoEstatua = 2f;

    [Header("Cuántos gatos se pueden elegir")]
    public int totalGatos = 3;

    Interactable it;
    CatModeController[] gatos;
    ParticleSystem auraPs;
    ParticleSystem burstPs;
    Light glowLight;
    Texture2D sparkleTex;
    Material sparkleMat;

    void Awake()
    {
        it = GetComponent<Interactable>();
        gatos = FindObjectsByType<CatModeController>(FindObjectsSortMode.None);
    }

    void Start()
    {
        SetupMagicEffects();
    }

    void OnDestroy()
    {
        if (sparkleMat != null) Destroy(sparkleMat);
        if (sparkleTex != null) Destroy(sparkleTex);
    }

    void Update()
    {
        if (glowLight != null)
            glowLight.intensity = 0.9f + Mathf.Sin(Time.time * 2.5f) * 0.35f;

        var gm = GameManager.Get();
        if (gm == null || gm.data == null) return;

        bool esGato = gm.data.role == PlayerRole.CatPlayer;

        // El texto del prompt dice qué viene al presionar E
        if (it != null)
        {
            if (!esGato)
                it.label = labelGato;
            else
                it.label = (gm.data.selectedCatIndex + 1 >= totalGatos) ? labelHumano : labelCambioGato;
        }

        // Siendo gato, el interactor del humano está apagado: detectamos la E por nuestra cuenta
        if (!esGato) return;

        Transform gatoJugador = null;
        foreach (var g in gatos)
        {
            if (g != null && g.IsPlayerControlled) { gatoJugador = g.transform; break; }
        }
        if (gatoJugador == null) return;

        bool cerca = Vector3.Distance(transform.position, gatoJugador.position) <= rangoEstatua;

        var hm = HouseManager.Instance;
        if (hm == null || hm.IsUIOpen) return;

        hm.SetPrompt(cerca ? "[E] " + it.label : "");
        var kb = Keyboard.current;
        if (cerca && kb != null && kb.eKey.wasPressedThisFrame)
            CambiarForma();
    }

    // Lo llama HouseManager.Interact() cuando eres humano y presionás E mirando la estatua
    public void CambiarForma()
    {
        var gm = GameManager.Get();
        if (gm == null || gm.data == null) return;

        Vector3 fxExtraPos = transform.position + Vector3.up * 0.8f;

        if (gm.data.role == PlayerRole.CatPlayer)
        {
            int siguiente = gm.data.selectedCatIndex + 1;

            if (siguiente >= totalGatos)
            {
                // Último gato -> volver a humano (aparece donde quedó su cuerpo)
                EmitMagicBurst(transform.position + Vector3.up * 0.8f, fxExtraPos);
                gm.SetRoleAndCat(PlayerRole.Caregiver, 0);
            }
            else
            {
                CatModeController targetCat = GetCatByIndex(siguiente);
                Vector3 spawnPos = GetStatueSpawnPosition(targetCat);
                fxExtraPos = spawnPos + Vector3.up * 0.35f;
                CatModeController.overrideSpawnPosition = spawnPos;
                CatModeController.overrideSpawnYaw = transform.eulerAngles.y;
                EmitMagicBurst(transform.position + Vector3.up * 0.8f, fxExtraPos);
                gm.SetRoleAndCat(PlayerRole.CatPlayer, siguiente);
            }
        }
        else
        {
            CatModeController targetCat = GetCatByIndex(0);
            Vector3 pos = GetStatueSpawnPosition(targetCat);
            CatModeController.overrideSpawnPosition = pos;
            CatModeController.overrideSpawnYaw = transform.eulerAngles.y;
            EmitMagicBurst(transform.position + Vector3.up * 0.8f, pos + Vector3.up * 0.35f);
            gm.SetRoleAndCat(PlayerRole.CatPlayer, 0);
        }
    }

    CatModeController GetCatByIndex(int index)
    {
        foreach (CatModeController cat in gatos)
        {
            if (cat != null && cat.CatIndex == index)
                return cat;
        }

        return null;
    }

    Vector3 GetStatueSpawnPosition(CatModeController targetCat)
    {
        Vector3 side = transform.right;
        side.y = 0f;
        if (side.sqrMagnitude < 0.001f)
            side = Vector3.right;
        side.Normalize();

        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.forward;
        forward.Normalize();

        float catIndex = targetCat != null ? targetCat.CatIndex : 0;
        float spread = (catIndex - (totalGatos - 1) * 0.5f) * 1.1f;
        Vector3 candidate = transform.position + side * 1.25f + forward * spread;
        return CatGroundSnap.SnapToGroundOrHome(candidate, targetCat != null ? targetCat.transform : null);
    }

    void EmitMagicBurst(Vector3 statuePos, Vector3 spawnPos)
    {
        if (burstPs == null) return;

        burstPs.transform.position = statuePos;
        burstPs.Emit(28);

        if ((spawnPos - statuePos).sqrMagnitude > 0.25f)
        {
            burstPs.transform.position = spawnPos;
            burstPs.Emit(28);
        }

        burstPs.transform.localPosition = Vector3.up * 0.8f;
    }

    void SetupMagicEffects()
    {
        sparkleTex = GenerateSparkleTexture();
        sparkleMat = CreateSparkleMaterial(sparkleTex);

        var glowGo = new GameObject("BrilloEstatua");
        glowGo.transform.SetParent(transform, false);
        glowGo.transform.localPosition = Vector3.up * 0.9f;
        glowLight = glowGo.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = new Color(1f, 0.82f, 0.42f);
        glowLight.range = 4.2f;
        glowLight.intensity = 0.9f;

        auraPs = CreateSparkleSystem("AuraEstatua", looping: true, burstMode: false);
        var auraEm = auraPs.emission;
        auraEm.rateOverTime = 7f;
        auraPs.Play();

        burstPs = CreateSparkleSystem("DestellosTransformacion", looping: false, burstMode: true);
        var burstEm = burstPs.emission;
        burstEm.rateOverTime = 0f;
    }

    ParticleSystem CreateSparkleSystem(string objName, bool looping, bool burstMode)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 0.8f;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = burstMode ? 0.8f : 3f;
        main.loop = looping;
        main.playOnAwake = looping;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = burstMode ? 80 : 32;
        main.startLifetime = burstMode ? new ParticleSystem.MinMaxCurve(0.45f, 0.85f) : new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        main.startSpeed = burstMode ? new ParticleSystem.MinMaxCurve(1.2f, 2.8f) : new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startSize = burstMode ? new ParticleSystem.MinMaxCurve(0.08f, 0.18f) : new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        main.startColor = new Color(1f, 0.88f, 0.45f, 0.9f);
        main.gravityModifier = burstMode ? 0.25f : -0.06f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = burstMode ? 0.35f : 0.65f;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.92f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.72f, 0.28f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        colLife.color = new ParticleSystem.MinMaxGradient(grad);

        var rend = ps.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = sparkleMat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;

        return ps;
    }

    static Material CreateSparkleMaterial(Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        var mat = new Material(shader) { name = "Mat_EstatuaSparkleRuntime", mainTexture = tex };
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

    static Texture2D GenerateSparkleTexture()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Tex_EstatuaSparkleRuntime",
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
                pixels[y * size + x] = new Color32(255, 240, 170, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }
}
