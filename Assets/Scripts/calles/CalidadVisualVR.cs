using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Mejora visual y de inmersión pensada para Realidad Virtual (sin editar PuebloVR.unity):
    /// postprocesado URP seguro para VR (ACES, Bloom suave, color dinámico, viñeta de confort),
    /// cielo vivo (nubes 3D, estrellas y luna), halo 3D de interacción y ambiente sonoro de naturaleza.
    /// </summary>
    public sealed class CalidadVisualVR : MonoBehaviour
    {
        private struct CloudCluster
        {
            public Transform transform;
            public float speed;
            public float bobPhase;
            public float baseY;
        }

        private const float CloudMinX = -95f;
        private const float CloudMaxX = 120f;
        private const float CloudMinZ = -165f;
        private const float CloudMaxZ = 50f;
        private const float HaloApproachDistance = 3.6f;

        private readonly List<CloudCluster> clouds = new List<CloudCluster>();
        private readonly List<Material> runtimeMaterials = new List<Material>();
        private readonly List<Texture2D> runtimeTextures = new List<Texture2D>();
        private readonly List<AudioClip> runtimeClips = new List<AudioClip>();

        private CicloDiaNoche cicloDiaNoche;
        private HouseFX houseFx;
        private PCWalkController pcWalk;
        private MotoController motoController;
        private Rigidbody motoBody;

        private VolumeProfile volumeProfile;
        private Bloom bloom;
        private ColorAdjustments colorAdjustments;
        private Vignette vignette;

        private Material cloudMat;
        private Transform starDomeRoot;
        private ParticleSystem starPs;
        private Transform moonRoot;
        private Renderer moonRenderer;
        private Material moonMat;
        private float moonAlpha;

        private Transform haloRoot;
        private Transform haloDiamond;
        private Material haloMat;
        private float haloAlpha;

        private AudioSource birdSource;
        private AudioSource cricketSource;
        private AudioClip birdClip;
        private AudioClip cricketClip;
        private float roofCheckTimer;
        private bool isUnderRoof;
        private float birdCooldown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachIfGameplayScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            AttachIfGameplayScene(scene);
        }

        private static void AttachIfGameplayScene(Scene scene)
        {
            if (!scene.IsValid())
                return;

            if (string.Equals(scene.name, "Menu", StringComparison.OrdinalIgnoreCase))
                return;

            bool isGameplay =
                scene.name.IndexOf("Pueblo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                FindAnyObjectByType<PCWalkController>() != null ||
                FindAnyObjectByType<HouseManager>() != null ||
                FindAnyObjectByType<CicloDiaNoche>() != null;

            if (!isGameplay)
                return;

            if (FindAnyObjectByType<CalidadVisualVR>() != null)
                return;

            var go = new GameObject("CalidadVisualVR");
            go.AddComponent<CalidadVisualVR>();
        }

        private void Start()
        {
            cicloDiaNoche = FindAnyObjectByType<CicloDiaNoche>();
            houseFx = FindAnyObjectByType<HouseFX>();
            pcWalk = FindAnyObjectByType<PCWalkController>();
            motoController = FindAnyObjectByType<MotoController>();
            if (motoController != null)
                motoBody = motoController.GetComponent<Rigidbody>();

            ConfigureGameplayCameras();
            CreatePostProcessVolume();
            CreateClouds();
            CreateStarDomeAndMoon();
            CreateInteractionHalo();
            CreateNatureAmbience();

            birdCooldown = UnityEngine.Random.Range(3f, 7f);
        }

        private static void ConfigureGameplayCameras()
        {
            bool xrActive = XRSettings.isDeviceActive;
            foreach (Camera cam in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cam == null || cam.targetTexture != null)
                    continue;
                if (cam.name.IndexOf("Minimap", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
                if (camData == null)
                    continue;

                camData.renderPostProcessing = true;
                if (!xrActive && camData.antialiasing == AntialiasingMode.None)
                    camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
        }

        private void CreatePostProcessVolume()
        {
            volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            volumeProfile.name = "PerfilVisualVRRuntime";

            var volGo = new GameObject("VolumenVisualVR");
            volGo.transform.SetParent(transform, false);
            var volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.weight = 1f;
            volume.sharedProfile = volumeProfile;

            var tonemapping = volumeProfile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);

            bloom = volumeProfile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.32f);
            bloom.scatter.Override(0.62f);
            bloom.highQualityFiltering.Override(false);

            colorAdjustments = volumeProfile.Add<ColorAdjustments>(true);
            colorAdjustments.postExposure.Override(0.12f);
            colorAdjustments.contrast.Override(8f);
            colorAdjustments.saturation.Override(14f);
            colorAdjustments.colorFilter.Override(new Color(1f, 0.99f, 0.96f));

            vignette = volumeProfile.Add<Vignette>(true);
            vignette.smoothness.Override(0.45f);
            vignette.intensity.Override(XRSettings.isDeviceActive ? 0.06f : 0.12f);
        }

        private void CreateClouds()
        {
            Shader cloudShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (cloudShader == null) cloudShader = Shader.Find("Sprites/Default");

            cloudMat = new Material(cloudShader)
            {
                name = "Mat_NubesVRRuntime",
                mainTexture = Texture2D.whiteTexture
            };
            if (cloudMat.HasProperty("_BaseColor")) cloudMat.SetColor("_BaseColor", Color.white);
            if (cloudMat.HasProperty("_Color")) cloudMat.SetColor("_Color", Color.white);
            runtimeMaterials.Add(cloudMat);

            var folder = new GameObject("NubesPueblo");
            folder.transform.SetParent(transform, false);

            var rng = new System.Random(2026);
            const int cloudCount = 18;
            for (int i = 0; i < cloudCount; i++)
            {
                float cx = Mathf.Lerp(CloudMinX, CloudMaxX, (float)rng.NextDouble());
                float cz = Mathf.Lerp(CloudMinZ, CloudMaxZ, (float)rng.NextDouble());
                float cy = Mathf.Lerp(38f, 54f, (float)rng.NextDouble());

                var cluster = new GameObject("Nube_" + (i + 1));
                cluster.transform.SetParent(folder.transform, false);
                cluster.transform.position = new Vector3(cx, cy, cz);

                int puffs = rng.Next(3, 5);
                for (int p = 0; p < puffs; p++)
                {
                    var puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    DestroyIfPresent<Collider>(puff);
                    puff.name = "Puff_" + p;
                    puff.transform.SetParent(cluster.transform, false);
                    puff.transform.localPosition = new Vector3(
                        ((float)rng.NextDouble() - 0.5f) * 7.5f,
                        ((float)rng.NextDouble() - 0.5f) * 1.4f,
                        ((float)rng.NextDouble() - 0.5f) * 4.5f);

                    float sx = Mathf.Lerp(5.5f, 11.5f, (float)rng.NextDouble());
                    float sy = Mathf.Lerp(2.2f, 4.0f, (float)rng.NextDouble());
                    float sz = Mathf.Lerp(4.5f, 8.5f, (float)rng.NextDouble());
                    puff.transform.localScale = new Vector3(sx, sy, sz);

                    var rend = puff.GetComponent<Renderer>();
                    if (rend != null)
                    {
                        rend.sharedMaterial = cloudMat;
                        rend.shadowCastingMode = ShadowCastingMode.Off;
                        rend.receiveShadows = false;
                    }
                }

                clouds.Add(new CloudCluster
                {
                    transform = cluster.transform,
                    speed = Mathf.Lerp(0.8f, 1.8f, (float)rng.NextDouble()),
                    bobPhase = (float)(rng.NextDouble() * Math.PI * 2.0),
                    baseY = cy
                });
            }
        }

        private void CreateStarDomeAndMoon()
        {
            Texture2D starTex = GenerateGlowTexture(32, 2.4f, new Color32(255, 250, 225, 255));
            runtimeTextures.Add(starTex);

            Material starMat = CreateTransparentUnlitMaterial(starTex, Color.white, doubleSided: false, "Mat_EstrellasRuntime");
            runtimeMaterials.Add(starMat);

            var starGo = new GameObject("EstrellasNocturnas");
            starGo.transform.SetParent(transform, false);
            starDomeRoot = starGo.transform;

            starPs = starGo.AddComponent<ParticleSystem>();
            starPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = starPs.main;
            main.duration = 6f;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 160;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 2.0f);
            main.startColor = new Color(1f, 0.98f, 0.88f, 0.9f);

            var shape = starPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 110f;
            shape.radiusThickness = 0.08f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colLife = starPs.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.9f, 0.95f, 1f), 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.95f, 0.2f),
                    new GradientAlphaKey(0.45f, 0.55f),
                    new GradientAlphaKey(0.95f, 0.8f),
                    new GradientAlphaKey(0f, 1f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var em = starPs.emission;
            em.enabled = false;
            em.rateOverTime = 0f;

            var starRend = starPs.GetComponent<ParticleSystemRenderer>();
            starRend.renderMode = ParticleSystemRenderMode.Billboard;
            starRend.sharedMaterial = starMat;
            starRend.shadowCastingMode = ShadowCastingMode.Off;
            starRend.receiveShadows = false;
            starPs.Play();

            moonMat = CreateTransparentUnlitMaterial(Texture2D.whiteTexture, new Color(1f, 0.96f, 0.82f, 0f), doubleSided: false, "Mat_LunaRuntime");
            runtimeMaterials.Add(moonMat);

            var moonObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroyIfPresent<Collider>(moonObj);
            moonObj.name = "LunaPueblo";
            moonObj.transform.SetParent(transform, false);
            moonObj.transform.localScale = Vector3.one * 8.5f;
            moonRoot = moonObj.transform;

            moonRenderer = moonObj.GetComponent<Renderer>();
            if (moonRenderer != null)
            {
                moonRenderer.sharedMaterial = moonMat;
                moonRenderer.shadowCastingMode = ShadowCastingMode.Off;
                moonRenderer.receiveShadows = false;
            }
            moonObj.SetActive(false);
        }

        private void CreateInteractionHalo()
        {
            Texture2D ringTex = GenerateRingTexture(64);
            runtimeTextures.Add(ringTex);

            haloMat = CreateTransparentUnlitMaterial(ringTex, new Color(0.4f, 0.95f, 0.66f, 0f), doubleSided: true, "Mat_HaloInteraccionVR");
            runtimeMaterials.Add(haloMat);

            var rootObj = new GameObject("IndicadorInteraccionVR");
            rootObj.transform.SetParent(transform, false);
            haloRoot = rootObj.transform;

            var ringQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyIfPresent<Collider>(ringQuad);
            ringQuad.name = "Anillo";
            ringQuad.transform.SetParent(haloRoot, false);
            ringQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringQuad.transform.localScale = new Vector3(0.62f, 0.62f, 1f);
            var ringRend = ringQuad.GetComponent<Renderer>();
            if (ringRend != null)
            {
                ringRend.sharedMaterial = haloMat;
                ringRend.shadowCastingMode = ShadowCastingMode.Off;
                ringRend.receiveShadows = false;
            }

            var diamondObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyIfPresent<Collider>(diamondObj);
            diamondObj.name = "PunteroDiamante";
            diamondObj.transform.SetParent(haloRoot, false);
            diamondObj.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            diamondObj.transform.localRotation = Quaternion.Euler(45f, 45f, 45f);
            diamondObj.transform.localScale = Vector3.one * 0.09f;
            haloDiamond = diamondObj.transform;

            var diamondRend = diamondObj.GetComponent<Renderer>();
            if (diamondRend != null)
            {
                diamondRend.sharedMaterial = haloMat;
                diamondRend.shadowCastingMode = ShadowCastingMode.Off;
                diamondRend.receiveShadows = false;
            }

            rootObj.SetActive(false);
        }

        private void CreateNatureAmbience()
        {
            birdClip = GenerateBirdChirpClip();
            cricketClip = GenerateCricketLoopClip();
            runtimeClips.Add(birdClip);
            runtimeClips.Add(cricketClip);

            birdSource = gameObject.AddComponent<AudioSource>();
            birdSource.playOnAwake = false;
            birdSource.spatialBlend = 0f;

            cricketSource = gameObject.AddComponent<AudioSource>();
            cricketSource.clip = cricketClip;
            cricketSource.loop = true;
            cricketSource.playOnAwake = false;
            cricketSource.spatialBlend = 0f;
            cricketSource.volume = 0f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float t = Time.time;

            var climaSys = ClimaLluviaAnimado.Instance;
            EstadoClima clima = climaSys != null ? climaSys.EstadoActual : EstadoClima.Despejado;
            float rainIntensity = climaSys != null ? climaSys.IntensidadActual : 0f;

            bool isNight = CheckIsNight(out bool isDusk);
            Camera activeCam = MinimapSeguir.ObtenerCamaraActiva();
            Vector3 camPos = activeCam != null ? activeCam.transform.position : Vector3.zero;

            UpdateRoofCheck(camPos, dt);
            UpdatePostProcessing(dt, clima, rainIntensity, isNight, isDusk);
            UpdateClouds(dt, t, clima, rainIntensity, isNight, isDusk);
            UpdateStarsAndMoon(dt, camPos, isNight, clima, rainIntensity);
            UpdateInteractionHalo(dt, t, activeCam);
            UpdateNatureAmbience(dt, isNight, rainIntensity);
        }

        private void UpdateRoofCheck(Vector3 camPos, float dt)
        {
            roofCheckTimer -= dt;
            if (roofCheckTimer > 0f)
                return;

            roofCheckTimer = 0.25f;
            isUnderRoof = Physics.Raycast(
                camPos + Vector3.up * 0.2f,
                Vector3.up,
                8f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
        }

        private void UpdatePostProcessing(float dt, EstadoClima clima, float rainIntensity, bool isNight, bool isDusk)
        {
            float blend = 1f - Mathf.Exp(-3f * dt);

            if (colorAdjustments != null)
            {
                float targetExp = 0.12f;
                float targetContrast = 8f;
                float targetSat = 14f;
                Color targetFilter = new Color(1f, 0.99f, 0.96f);

                if (isNight)
                {
                    targetExp = 0.08f;
                    targetContrast = 10f;
                    targetSat = 8f;
                    targetFilter = new Color(0.90f, 0.94f, 1f);
                }
                else if (isDusk)
                {
                    targetExp = 0.06f;
                    targetContrast = 9f;
                    targetSat = 18f;
                    targetFilter = new Color(1f, 0.94f, 0.87f);
                }

                if ((clima == EstadoClima.LluviaSuave || clima == EstadoClima.Tormenta) && rainIntensity > 0.05f)
                {
                    targetExp = Mathf.Lerp(targetExp, -0.04f, rainIntensity * 0.85f);
                    targetContrast = Mathf.Lerp(targetContrast, 6f, rainIntensity * 0.8f);
                    targetSat = Mathf.Lerp(targetSat, 4f, rainIntensity * 0.85f);
                    targetFilter = Color.Lerp(targetFilter, new Color(0.92f, 0.96f, 1f), rainIntensity * 0.85f);
                }

                colorAdjustments.postExposure.value = Mathf.Lerp(colorAdjustments.postExposure.value, targetExp, blend);
                colorAdjustments.contrast.value = Mathf.Lerp(colorAdjustments.contrast.value, targetContrast, blend);
                colorAdjustments.saturation.value = Mathf.Lerp(colorAdjustments.saturation.value, targetSat, blend);
                colorAdjustments.colorFilter.value = Color.Lerp(colorAdjustments.colorFilter.value, targetFilter, blend);
            }

            if (bloom != null)
            {
                float targetBloom = isNight ? 0.42f : 0.32f;
                bloom.intensity.value = Mathf.Lerp(bloom.intensity.value, targetBloom, blend);
            }

            if (vignette != null)
            {
                bool xr = XRSettings.isDeviceActive;
                float baseVig = xr ? 0.06f : 0.12f;
                float targetVig = baseVig;

                if (motoController != null && motoController.IsMounted)
                {
                    float speed = 0f;
                    if (motoBody != null)
                    {
                        Vector3 v = motoBody.linearVelocity;
                        speed = new Vector2(v.x, v.z).magnitude;
                    }
                    float ratio = Mathf.Clamp01(speed / 18f);
                    targetVig = Mathf.Lerp(baseVig, xr ? 0.34f : 0.22f, ratio);
                }

                vignette.intensity.value = Mathf.Lerp(vignette.intensity.value, targetVig, 1f - Mathf.Exp(-6f * dt));
            }
        }

        private void UpdateClouds(float dt, float t, EstadoClima clima, float rainIntensity, bool isNight, bool isDusk)
        {
            float speedMul = clima == EstadoClima.Tormenta ? 2.2f : (clima == EstadoClima.LluviaSuave ? 1.4f : 1f);
            float driftX = 0.85f * speedMul;
            float driftZ = 0.28f * speedMul;

            float width = CloudMaxX - CloudMinX;
            float depth = CloudMaxZ - CloudMinZ;

            for (int i = 0; i < clouds.Count; i++)
            {
                CloudCluster c = clouds[i];
                if (c.transform == null) continue;

                Vector3 pos = c.transform.position;
                pos.x += c.speed * driftX * dt;
                pos.z += c.speed * driftZ * dt;
                pos.y = c.baseY + Mathf.Sin(t * 0.25f + c.bobPhase) * 0.35f;

                if (pos.x > CloudMaxX) pos.x -= width;
                if (pos.z > CloudMaxZ) pos.z -= depth;

                c.transform.position = pos;
            }

            if (cloudMat != null)
            {
                Color targetColor;
                if (isNight)
                    targetColor = new Color(0.16f, 0.20f, 0.34f, 1f);
                else if (isDusk)
                    targetColor = new Color(0.98f, 0.76f, 0.66f, 1f);
                else
                    targetColor = new Color(0.99f, 0.98f, 0.95f, 1f);

                bool cieloNublado = ClimaLluviaAnimado.Instance != null &&
                                     ClimaLluviaAnimado.Instance.CieloNublado;
                if (cieloNublado || rainIntensity > 0.05f)
                {
                    Color overcast = isNight ? new Color(0.12f, 0.14f, 0.22f, 1f) : new Color(0.55f, 0.60f, 0.67f, 1f);
                    float overcastBlend = rainIntensity > 0.05f ? rainIntensity * 0.85f : 0.55f;
                    targetColor = Color.Lerp(targetColor, overcast, overcastBlend);
                }

                Color current = cloudMat.HasProperty("_BaseColor") ? cloudMat.GetColor("_BaseColor") : cloudMat.color;
                Color next = Color.Lerp(current, targetColor, 1f - Mathf.Exp(-3f * dt));
                if (cloudMat.HasProperty("_BaseColor")) cloudMat.SetColor("_BaseColor", next);
                if (cloudMat.HasProperty("_Color")) cloudMat.SetColor("_Color", next);
            }
        }

        private void UpdateStarsAndMoon(float dt, Vector3 camPos, bool isNight, EstadoClima clima, float rainIntensity)
        {
            bool heavyStorm = clima == EstadoClima.Tormenta && rainIntensity > 0.6f;
            bool showSkyNight = isNight && !heavyStorm;

            if (starDomeRoot != null)
                starDomeRoot.position = new Vector3(camPos.x, 0f, camPos.z);

            if (starPs != null)
            {
                var em = starPs.emission;
                em.enabled = showSkyNight;
                em.rateOverTime = showSkyNight ? 24f : 0f;
            }

            moonAlpha = Mathf.MoveTowards(moonAlpha, showSkyNight ? 0.92f : 0f, dt * 0.5f);
            if (moonRoot != null && moonMat != null)
            {
                bool active = moonAlpha > 0.02f;
                if (moonRoot.gameObject.activeSelf != active)
                    moonRoot.gameObject.SetActive(active);

                if (active)
                {
                    moonRoot.position = new Vector3(camPos.x - 72f, Mathf.Max(camPos.y + 64f, 64f), camPos.z - 80f);
                    Color mc = new Color(1f, 0.96f, 0.82f, moonAlpha);
                    if (moonMat.HasProperty("_BaseColor")) moonMat.SetColor("_BaseColor", mc);
                    if (moonMat.HasProperty("_Color")) moonMat.SetColor("_Color", mc);
                }
            }
        }

        private void UpdateInteractionHalo(float dt, float t, Camera activeCam)
        {
            if (haloRoot == null || haloMat == null)
                return;

            var hm = HouseManager.Instance;
            bool uiOpen = hm != null && hm.IsUIOpen;
            bool riding = motoController != null && motoController.IsMounted;
            var gm = GameManager.Get();
            bool isCat = gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer;

            Interactable best = null;
            float bestDist = float.MaxValue;

            if (!uiOpen && !riding)
            {
                Vector3 playerPos;
                if (!isCat && pcWalk != null)
                    playerPos = pcWalk.transform.position;
                else if (activeCam != null)
                    playerPos = activeCam.transform.position;
                else
                    playerPos = Vector3.zero;

                foreach (Interactable it in Interactable.All)
                {
                    if (it == null || !it.isActiveAndEnabled)
                        continue;
                    if (isCat && it.type != InteractionType.Estatua)
                        continue;

                    Vector3 d = it.transform.position - playerPos;
                    d.y = 0f;
                    float dist = d.magnitude;
                    float maxDetect = Mathf.Max(HaloApproachDistance, it.range + 1.2f);
                    if (dist <= maxDetect && dist < bestDist)
                    {
                        bestDist = dist;
                        best = it;
                    }
                }
            }

            if (best == null)
            {
                haloAlpha = Mathf.MoveTowards(haloAlpha, 0f, dt * 6f);
                if (haloAlpha <= 0.02f)
                {
                    if (haloRoot.gameObject.activeSelf)
                        haloRoot.gameObject.SetActive(false);
                    return;
                }
            }
            else
            {
                if (!haloRoot.gameObject.activeSelf)
                    haloRoot.gameObject.SetActive(true);

                bool inRange = bestDist <= best.range;
                float targetAlpha = inRange ? 0.9f : 0.65f;
                haloAlpha = Mathf.MoveTowards(haloAlpha, targetAlpha, dt * 7f);

                Color targetRgb = inRange
                    ? new Color(0.4f, 0.95f, 0.66f, haloAlpha)
                    : new Color(1f, 0.85f, 0.48f, haloAlpha);
                if (haloMat.HasProperty("_BaseColor")) haloMat.SetColor("_BaseColor", targetRgb);
                if (haloMat.HasProperty("_Color")) haloMat.SetColor("_Color", targetRgb);

                Vector3 pos = GetInteractableHaloPosition(best, t);
                haloRoot.position = Vector3.Lerp(haloRoot.position, pos, 1f - Mathf.Exp(-14f * dt));
                if ((haloRoot.position - pos).sqrMagnitude > 4f)
                    haloRoot.position = pos;

                haloRoot.Rotate(Vector3.up, 48f * dt, Space.World);
                float pulse = inRange ? 1f + Mathf.Sin(t * 5f) * 0.08f : 0.85f;
                haloRoot.localScale = Vector3.one * pulse;

                if (haloDiamond != null)
                    haloDiamond.localPosition = new Vector3(0f, 0.22f + Mathf.Sin(t * 4f) * 0.04f, 0f);
            }
        }

        private static Vector3 GetInteractableHaloPosition(Interactable it, float t)
        {
            Collider col = it.GetComponentInChildren<Collider>();
            Renderer rend = col == null ? it.GetComponentInChildren<Renderer>() : null;

            float baseY = it.transform.position.y;
            float topY = col != null
                ? col.bounds.max.y
                : (rend != null ? rend.bounds.max.y : baseY + 0.6f);

            float clampedY = Mathf.Clamp(topY, baseY + 0.35f, baseY + 1.8f);
            float centerX = col != null ? col.bounds.center.x : it.transform.position.x;
            float centerZ = col != null ? col.bounds.center.z : it.transform.position.z;
            float bob = Mathf.Sin(t * 3f) * 0.05f;
            return new Vector3(centerX, clampedY + 0.32f + bob, centerZ);
        }

        private void UpdateNatureAmbience(float dt, bool isNight, float rainIntensity)
        {
            if (birdSource != null && birdClip != null && !isNight && rainIntensity < 0.45f)
            {
                birdCooldown -= dt;
                if (birdCooldown <= 0f)
                {
                    birdCooldown = UnityEngine.Random.Range(5f, 12f);
                    birdSource.pitch = UnityEngine.Random.Range(0.9f, 1.18f);
                    birdSource.PlayOneShot(birdClip, isUnderRoof ? 0.02f : 0.08f);
                }
            }

            if (cricketSource != null && cricketClip != null)
            {
                float targetVol = (isNight && rainIntensity < 0.6f)
                    ? (isUnderRoof ? 0.012f : 0.045f)
                    : 0f;

                cricketSource.volume = Mathf.MoveTowards(cricketSource.volume, targetVol, dt * 0.05f);
                if (cricketSource.volume > 0.001f && !cricketSource.isPlaying)
                    cricketSource.Play();
                else if (cricketSource.volume <= 0.001f && targetVol <= 0.001f && cricketSource.isPlaying)
                    cricketSource.Pause();
            }
        }

        private bool CheckIsNight(out bool isDusk)
        {
            isDusk = false;

            if (cicloDiaNoche != null)
            {
                if (cicloDiaNoche.EsDeNoche)
                    return true;

                if (cicloDiaNoche.sol != null)
                {
                    float sunY = cicloDiaNoche.sol.transform.forward.y;
                    if (sunY > -0.22f && sunY <= 0.06f)
                        isDusk = true;
                }
                return false;
            }

            if (houseFx != null)
            {
                var gm = GameManager.Get();
                if (gm != null && gm.data != null)
                {
                    if (gm.data.hour >= 20f)
                        return true;
                    if (gm.data.hour >= 17.8f)
                        isDusk = true;
                }
            }

            return false;
        }

        private static Material CreateTransparentUnlitMaterial(Texture2D tex, Color tint, bool doubleSided, string matName)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader)
            {
                name = matName,
                mainTexture = tex
            };

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Texture2D GenerateRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_HaloInteraccionRuntime",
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
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.085f, 2f));
                    float innerRing = Mathf.Exp(-Mathf.Pow((r - 0.52f) / 0.055f, 2f)) * 0.45f;
                    float a = Mathf.Clamp01((outerRing + innerRing) * (r <= 1f ? 1f : 0f));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateGlowTexture(int size, float power, Color32 rgb)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_GlowSkyRuntime",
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
                    float a = Mathf.Pow(1f - r, power);
                    pixels[y * size + x] = new Color32(rgb.r, rgb.g, rgb.b, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static AudioClip GenerateBirdChirpClip()
        {
            const int sampleRate = 44100;
            const int length = (int)(sampleRate * 0.55f);
            float[] data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / sampleRate;
                float s = 0f;

                if (t < 0.16f)
                {
                    float u = t / 0.16f;
                    float freq = Mathf.Lerp(2600f, 3500f, u) + Mathf.Sin(u * Mathf.PI * 3f) * 180f;
                    float env = Mathf.Sin(u * Mathf.PI);
                    s = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.35f;
                }
                else if (t >= 0.24f && t < 0.48f)
                {
                    float u = (t - 0.24f) / 0.24f;
                    float freq = Mathf.Lerp(3200f, 4100f, Mathf.Sin(u * Mathf.PI * 0.65f)) + Mathf.Sin(u * Mathf.PI * 4f) * 210f;
                    float env = Mathf.Sin(u * Mathf.PI);
                    s = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.4f;
                }

                data[i] = Mathf.Clamp(s, -0.8f, 0.8f);
            }

            var clip = AudioClip.Create("Audio_PajarosRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateCricketLoopClip()
        {
            const int sampleRate = 44100;
            const int length = sampleRate * 3;
            const int crossfade = 1024;

            float[] data = new float[length];
            float[] extraTail = new float[crossfade];

            for (int i = 0; i < length + crossfade; i++)
            {
                float t = (float)i / sampleRate;
                float cycle = Mathf.Repeat(t, 1.5f);
                float burstEnv = (cycle < 0.42f) ? Mathf.Max(0f, Mathf.Sin(cycle * Mathf.PI * 16f)) : 0f;
                float carrier = Mathf.Sin(2f * Mathf.PI * 4120f * t) * 0.7f +
                                Mathf.Sin(2f * Mathf.PI * 8240f * t) * 0.25f;
                float sample = Mathf.Clamp(carrier * burstEnv * 0.22f, -0.6f, 0.6f);

                if (i < length)
                    data[i] = sample;
                else
                    extraTail[i - length] = sample;
            }

            for (int i = 0; i < crossfade; i++)
            {
                float alpha = (float)i / crossfade;
                data[i] = Mathf.Lerp(extraTail[i], data[i], alpha);
            }

            var clip = AudioClip.Create("Audio_GrillosLoopRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void DestroyIfPresent<T>(GameObject obj) where T : Component
        {
            var comp = obj.GetComponent<T>();
            if (comp != null)
                Destroy(comp);
        }

        private void OnDestroy()
        {
            if (volumeProfile != null) Destroy(volumeProfile);
            foreach (Material m in runtimeMaterials)
            {
                if (m != null) Destroy(m);
            }
            runtimeMaterials.Clear();

            foreach (Texture2D tex in runtimeTextures)
            {
                if (tex != null) Destroy(tex);
            }
            runtimeTextures.Clear();

            foreach (AudioClip clip in runtimeClips)
            {
                if (clip != null) Destroy(clip);
            }
            runtimeClips.Clear();
        }
    }
}
