using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CuatroPatasVR.Comun
{
    public enum EstadoClima
    {
        LluviaSuave,
        Tormenta,
        Despejado
    }

    /// <summary>
    /// Sistema de clima animado con lluvia 3D, colisión con techos, salpicaduras,
    /// neblina atmosférica, viento variable, relámpagos y audio procedural amortiguado bajo techo.
    /// Se acopla automáticamente en escenas de juego sin modificar PuebloVR.unity.
    /// </summary>
    public sealed class ClimaLluviaAnimado : MonoBehaviour
    {
        private const float RainSpawnHeight = 13f;
        private const float LightRainIntensity = 0.65f;
        private const float StormIntensity = 1.0f;
        private const float MinWeatherCheckSeconds = 45f;
        private const float MaxWeatherCheckSeconds = 75f;
        private const float MinCloudyDuration = 40f;
        private const float MaxCloudyDuration = 70f;
        private const float MinRainDuration = 25f;
        private const float MaxRainDuration = 45f;
        private const float CloudyChance = 0.4f;
        private const float RainChanceWhenCloudy = 0.5f;

        private EstadoClima estado = EstadoClima.Despejado;
        private float currentIntensity;
        private float targetIntensity;
        private float weatherCheckTimer;
        private float cloudyRemaining;
        private float rainRemaining;
        private bool isCloudy;

        private Transform rainRoot;
        private Transform mistRoot;
        private ParticleSystem rainPs;
        private ParticleSystem splashPs;
        private ParticleSystem mistPs;
        private Light lightningLight;

        private AudioSource rainAudioSource;
        private AudioSource thunderAudioSource;
        private AudioLowPassFilter rainLowPass;
        private AudioClip rainClip;
        private AudioClip thunderClip;

        private Texture2D rainStreakTex;
        private Texture2D splashTex;
        private Texture2D mistTex;
        private Material rainMat;
        private Material splashMat;
        private Material mistMat;

        private bool baseFogEnabled;
        private Color baseFogColor;
        private FogMode baseFogMode;
        private float baseFogStart;
        private float baseFogEnd;
        private float baseFogDensity;

        private Camera[] cameraBuffer = new Camera[8];
        private bool hasSmoothedEmitterPos;
        private Vector3 smoothedEmitterBasePos;

        private float roofCheckTimer;
        private bool isUnderRoof;
        private float startupTimer;
        private bool startupNotified;

        private float lightningCooldown;
        private float lightningFlashElapsed = -1f;
        private float pendingThunderDelay = -1f;

        public static ClimaLluviaAnimado Instance { get; private set; }
        public EstadoClima EstadoActual => estado;
        public float IntensidadActual => currentIntensity;
        public bool lluviaForzadaDebug;
        public bool CieloNublado => isCloudy || lluviaForzadaDebug;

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

            if (FindAnyObjectByType<ClimaLluviaAnimado>() != null)
                return;

            var go = new GameObject("SistemaClimaLluvia");
            go.AddComponent<ClimaLluviaAnimado>();
        }

        private void Awake()
        {
            Instance = this;
            CacheBaseFogSettings();
            CreateTexturesAndMaterials();
            CreateParticleSystems();
            CreateLightningLight();
            CreateProceduralAudio();

            estado = EstadoClima.Despejado;
            currentIntensity = 0f;
            targetIntensity = 0f;
            weatherCheckTimer = UnityEngine.Random.Range(MinWeatherCheckSeconds, MaxWeatherCheckSeconds);
            lightningCooldown = UnityEngine.Random.Range(7f, 15f);

            ApplyParticleParameters(0f, 0f, -15f, 0f);
            UpdateFog(0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (!startupNotified)
            {
                startupTimer += dt;
                if (startupTimer >= 1.2f)
                {
                    startupNotified = true;
                    var hm = HouseManager.Instance;
                    if (hm != null && !hm.IsUIOpen)
                        hm.Notify("Clima dinámico · lluvia ocasional si se nubla");
                }
            }

            UpdateWeatherCycle(dt);
            HandleWeatherToggleInput();

            currentIntensity = Mathf.MoveTowards(currentIntensity, targetIntensity, dt * 0.45f);

            Camera activeCam = FindActiveCamera();
            Vector3 camPos = activeCam != null ? activeCam.transform.position : Vector3.zero;
            UpdateEmitterPositions(camPos, dt);
            UpdateRoofCheck(camPos, dt);

            float windAngle = Time.time * (estado == EstadoClima.Tormenta ? 0.14f : 0.06f);
            float gust = (Mathf.PerlinNoise(Time.time * 0.18f, 1.7f) - 0.35f) * 2f + Mathf.Sin(Time.time * 0.55f) * 0.4f;
            float baseWind = estado == EstadoClima.Tormenta ? 4.5f + 3.5f * gust : 1.6f + 1.2f * gust;
            float windStrength = Mathf.Max(0.3f, baseWind) * currentIntensity;
            float windX = Mathf.Cos(windAngle) * windStrength;
            float windZ = Mathf.Sin(windAngle) * windStrength;
            float fallSpeed = Mathf.Lerp(-15f, -21f, currentIntensity);

            ApplyParticleParameters(windX, fallSpeed, windZ, currentIntensity);
            UpdateFog(currentIntensity);
            UpdateAudio(dt);
            UpdateStormLightning(dt);
        }

        private void HandleWeatherToggleInput()
        {
            var hm = HouseManager.Instance;
            if (hm != null && hm.IsUIOpen)
                return;

            var kb = Keyboard.current;
            if (kb == null || !kb.lKey.wasPressedThisFrame)
                return;

            if (!CieloNublado)
            {
                hm?.Notify("El cielo está despejado; no puede llover todavía.");
                return;
            }

            switch (estado)
            {
                case EstadoClima.LluviaSuave:
                    estado = EstadoClima.Tormenta;
                    targetIntensity = StormIntensity;
                    rainRemaining = Mathf.Max(rainRemaining, UnityEngine.Random.Range(MinRainDuration, MaxRainDuration));
                    lightningCooldown = UnityEngine.Random.Range(4f, 9f);
                    hm?.Notify("Clima: Tormenta con relámpagos (L)");
                    break;

                case EstadoClima.Tormenta:
                    estado = EstadoClima.Despejado;
                    targetIntensity = 0f;
                    rainRemaining = 0f;
                    hm?.Notify("Clima: Despejado (L)");
                    break;

                default:
                    StartLightRain();
                    hm?.Notify("Clima: Lluvia suave (L)");
                    break;
            }
        }

        private void UpdateWeatherCycle(float dt)
        {
            if (lluviaForzadaDebug)
            {
                isCloudy = true;
                estado = EstadoClima.LluviaSuave;
                targetIntensity = LightRainIntensity;
                return;
            }

            if (isCloudy)
            {
                cloudyRemaining -= dt;
                if (estado != EstadoClima.Despejado)
                {
                    rainRemaining -= dt;
                    if (rainRemaining <= 0f)
                    {
                        estado = EstadoClima.Despejado;
                        targetIntensity = 0f;
                    }
                }

                if (cloudyRemaining <= 0f)
                {
                    isCloudy = false;
                    estado = EstadoClima.Despejado;
                    targetIntensity = 0f;
                    rainRemaining = 0f;
                    weatherCheckTimer = UnityEngine.Random.Range(MinWeatherCheckSeconds, MaxWeatherCheckSeconds);
                }
                return;
            }

            weatherCheckTimer -= dt;
            if (weatherCheckTimer > 0f)
                return;

            weatherCheckTimer = UnityEngine.Random.Range(MinWeatherCheckSeconds, MaxWeatherCheckSeconds);
            if (UnityEngine.Random.value >= CloudyChance)
                return;

            isCloudy = true;
            cloudyRemaining = UnityEngine.Random.Range(MinCloudyDuration, MaxCloudyDuration);
            if (UnityEngine.Random.value < RainChanceWhenCloudy)
                StartLightRain();
        }

        private void StartLightRain()
        {
            estado = EstadoClima.LluviaSuave;
            targetIntensity = LightRainIntensity;
            rainRemaining = UnityEngine.Random.Range(MinRainDuration, MaxRainDuration);
        }

        private Camera FindActiveCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.isActiveAndEnabled && main.targetTexture == null)
                return main;

            int count = Camera.allCamerasCount;
            if (count > cameraBuffer.Length)
                cameraBuffer = new Camera[Mathf.NextPowerOfTwo(count)];

            int filled = Camera.GetAllCameras(cameraBuffer);
            Camera best = null;
            float bestDepth = float.NegativeInfinity;

            for (int i = 0; i < filled; i++)
            {
                Camera cam = cameraBuffer[i];
                if (cam == null || !cam.isActiveAndEnabled || cam.targetTexture != null)
                    continue;

                if (cam.depth >= bestDepth)
                {
                    bestDepth = cam.depth;
                    best = cam;
                }
            }

            return best;
        }

        private void UpdateEmitterPositions(Vector3 camPos, float dt)
        {
            if (!hasSmoothedEmitterPos)
            {
                smoothedEmitterBasePos = camPos;
                hasSmoothedEmitterPos = true;
            }
            else
            {
                float blend = 1f - Mathf.Exp(-10f * dt);
                smoothedEmitterBasePos = Vector3.Lerp(smoothedEmitterBasePos, camPos, blend);
            }

            if (rainRoot != null)
                rainRoot.position = new Vector3(smoothedEmitterBasePos.x, smoothedEmitterBasePos.y + RainSpawnHeight, smoothedEmitterBasePos.z);

            if (mistRoot != null)
                mistRoot.position = new Vector3(smoothedEmitterBasePos.x, smoothedEmitterBasePos.y + 1.5f, smoothedEmitterBasePos.z);
        }

        private void UpdateRoofCheck(Vector3 camPos, float dt)
        {
            roofCheckTimer -= dt;
            if (roofCheckTimer > 0f)
                return;

            roofCheckTimer = 0.2f;
            isUnderRoof = Physics.Raycast(
                camPos + Vector3.up * 0.2f,
                Vector3.up,
                8f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
        }

        private void ApplyParticleParameters(float windX, float fallY, float windZ, float intensity)
        {
            bool activeWeather = intensity > 0.01f;

            if (rainPs != null)
            {
                var vel = rainPs.velocityOverLifetime;
                vel.x = new ParticleSystem.MinMaxCurve(windX);
                vel.y = new ParticleSystem.MinMaxCurve(fallY);
                vel.z = new ParticleSystem.MinMaxCurve(windZ);

                var main = rainPs.main;
                Color rainTint = estado == EstadoClima.Tormenta
                    ? new Color(0.72f, 0.82f, 0.94f, Mathf.Lerp(0.45f, 0.68f, intensity))
                    : new Color(0.78f, 0.88f, 0.98f, 0.58f);
                main.startColor = rainTint;

                float emissionRate = estado == EstadoClima.Tormenta
                    ? Mathf.Lerp(0f, 1450f, intensity)
                    : Mathf.Lerp(0f, 1000f, intensity);

                var em = rainPs.emission;
                em.enabled = activeWeather;
                em.rateOverTime = new ParticleSystem.MinMaxCurve(emissionRate);
            }

            if (mistPs != null)
            {
                var vel = mistPs.velocityOverLifetime;
                vel.x = new ParticleSystem.MinMaxCurve(windX * 0.35f);
                vel.y = new ParticleSystem.MinMaxCurve(0.08f);
                vel.z = new ParticleSystem.MinMaxCurve(windZ * 0.35f);

                float mistRate = estado == EstadoClima.Tormenta
                    ? Mathf.Lerp(0f, 18f, intensity)
                    : Mathf.Lerp(0f, 12f, intensity);

                var em = mistPs.emission;
                em.enabled = activeWeather;
                em.rateOverTime = new ParticleSystem.MinMaxCurve(mistRate);
            }
        }

        private void CacheBaseFogSettings()
        {
            baseFogEnabled = RenderSettings.fog;
            baseFogColor = RenderSettings.fogColor;
            baseFogMode = RenderSettings.fogMode;
            baseFogStart = RenderSettings.fogStartDistance;
            baseFogEnd = RenderSettings.fogEndDistance;
            baseFogDensity = RenderSettings.fogDensity;
        }

        private void UpdateFog(float intensity)
        {
            if (intensity <= 0.01f)
            {
                RenderSettings.fog = baseFogEnabled;
                RenderSettings.fogColor = baseFogColor;
                RenderSettings.fogMode = baseFogMode;
                RenderSettings.fogStartDistance = baseFogStart;
                RenderSettings.fogEndDistance = baseFogEnd;
                RenderSettings.fogDensity = baseFogDensity;
                return;
            }

            RenderSettings.fog = true;
            RenderSettings.fogColor = Color.Lerp(baseFogColor, new Color(0.56f, 0.63f, 0.72f, 1f), intensity * 0.75f);

            if (baseFogMode == FogMode.Linear || !baseFogEnabled)
            {
                RenderSettings.fogMode = FogMode.Linear;
                float startBase = baseFogEnabled ? baseFogStart : 70f;
                float endBase = baseFogEnabled ? baseFogEnd : 220f;
                RenderSettings.fogStartDistance = Mathf.Lerp(startBase, 18f, intensity);
                RenderSettings.fogEndDistance = Mathf.Lerp(endBase, 95f, intensity);
            }
            else
            {
                RenderSettings.fogDensity = Mathf.Lerp(baseFogDensity, 0.016f, intensity);
            }
        }

        private void UpdateAudio(float dt)
        {
            if (rainAudioSource == null || rainClip == null)
                return;

            float targetVol = currentIntensity <= 0.01f
                ? 0f
                : (isUnderRoof ? 0.055f : 0.16f) * currentIntensity;

            rainAudioSource.volume = Mathf.MoveTowards(rainAudioSource.volume, targetVol, dt * 0.35f);

            if (rainLowPass != null)
            {
                float targetCutoff = isUnderRoof ? 850f : 9500f;
                rainLowPass.cutoffFrequency = Mathf.MoveTowards(rainLowPass.cutoffFrequency, targetCutoff, dt * 14000f);
            }

            if (rainAudioSource.volume > 0.002f && !rainAudioSource.isPlaying)
                rainAudioSource.Play();
            else if (rainAudioSource.volume <= 0.001f && targetVol <= 0.001f && rainAudioSource.isPlaying)
                rainAudioSource.Pause();
        }

        private void UpdateStormLightning(float dt)
        {
            if (lightningLight == null)
                return;

            if (pendingThunderDelay >= 0f)
            {
                pendingThunderDelay -= dt;
                if (pendingThunderDelay <= 0f)
                {
                    pendingThunderDelay = -1f;
                    if (thunderAudioSource != null && thunderClip != null && currentIntensity > 0.25f)
                        thunderAudioSource.PlayOneShot(thunderClip, isUnderRoof ? 0.22f : 0.48f);
                }
            }

            if (lightningFlashElapsed >= 0f)
            {
                lightningFlashElapsed += dt;
                float pulse = EvaluateLightningPulse(lightningFlashElapsed);
                lightningLight.intensity = pulse;
                if (lightningFlashElapsed >= 0.36f)
                {
                    lightningFlashElapsed = -1f;
                    lightningLight.intensity = 0f;
                }
            }
            else
            {
                lightningLight.intensity = 0f;
            }

            if (estado == EstadoClima.Tormenta && currentIntensity > 0.7f)
            {
                lightningCooldown -= dt;
                if (lightningCooldown <= 0f)
                {
                    lightningCooldown = UnityEngine.Random.Range(7f, 15f);
                    lightningFlashElapsed = 0f;
                    pendingThunderDelay = 0.25f;
                    lightningLight.transform.rotation = Quaternion.Euler(
                        UnityEngine.Random.Range(35f, 65f),
                        UnityEngine.Random.Range(-180f, 180f),
                        0f);
                }
            }
        }

        private static float EvaluateLightningPulse(float t)
        {
            if (t < 0.04f)
                return Mathf.Lerp(0f, 2.2f, t / 0.04f);
            if (t < 0.11f)
                return Mathf.Lerp(2.2f, 0.25f, (t - 0.04f) / 0.07f);
            if (t < 0.16f)
                return Mathf.Lerp(0.25f, 1.6f, (t - 0.11f) / 0.05f);
            if (t < 0.36f)
                return Mathf.Lerp(1.6f, 0f, (t - 0.16f) / 0.20f);
            return 0f;
        }

        private void CreateTexturesAndMaterials()
        {
            rainStreakTex = GenerateRainStreakTexture();
            splashTex = GenerateSplashTexture();
            mistTex = GenerateMistTexture();

            rainMat = CreateParticleMaterial(rainStreakTex, "Mat_LluviaGotasRuntime");
            splashMat = CreateParticleMaterial(splashTex, "Mat_LluviaSalpicadurasRuntime");
            mistMat = CreateParticleMaterial(mistTex, "Mat_LluviaNeblinaRuntime");
        }

        private static Material CreateParticleMaterial(Texture2D tex, string matName)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader)
            {
                name = matName,
                mainTexture = tex
            };

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private void CreateParticleSystems()
        {
            // 1. Lluvia principal
            var rainGo = new GameObject("ParticulasLluvia");
            rainGo.transform.SetParent(transform, false);
            rainRoot = rainGo.transform;

            rainPs = rainGo.AddComponent<ParticleSystem>();
            rainPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var rainMain = rainPs.main;
            rainMain.duration = 5f;
            rainMain.loop = true;
            rainMain.playOnAwake = true;
            rainMain.simulationSpace = ParticleSystemSimulationSpace.World;
            rainMain.maxParticles = 3000;
            rainMain.startLifetime = 1.15f;
            rainMain.startSpeed = 0f;
            rainMain.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.095f);
            rainMain.startColor = new Color(0.78f, 0.88f, 0.98f, 0.58f);

            var rainShape = rainPs.shape;
            rainShape.enabled = true;
            rainShape.shapeType = ParticleSystemShapeType.Box;
            rainShape.scale = new Vector3(26f, 0.5f, 26f);

            var rainVel = rainPs.velocityOverLifetime;
            rainVel.enabled = true;
            rainVel.space = ParticleSystemSimulationSpace.World;
            rainVel.x = new ParticleSystem.MinMaxCurve(0f);
            rainVel.y = new ParticleSystem.MinMaxCurve(-15f);
            rainVel.z = new ParticleSystem.MinMaxCurve(0f);

            var rainCol = rainPs.collision;
            rainCol.enabled = true;
            rainCol.type = ParticleSystemCollisionType.World;
            rainCol.mode = ParticleSystemCollisionMode.Collision3D;
            rainCol.lifetimeLoss = 1f;
            rainCol.bounce = 0f;
            rainCol.dampen = 1f;
            rainCol.radiusScale = 0.03f;
            rainCol.quality = ParticleSystemCollisionQuality.High;
            rainCol.collidesWith = Physics.DefaultRaycastLayers;

            var rainEm = rainPs.emission;
            rainEm.enabled = true;
            rainEm.rateOverTime = 0f;

            var rainRend = rainPs.GetComponent<ParticleSystemRenderer>();
            rainRend.renderMode = ParticleSystemRenderMode.Stretch;
            rainRend.velocityScale = 0.048f;
            rainRend.lengthScale = 1.6f;
            rainRend.sharedMaterial = rainMat;
            rainRend.shadowCastingMode = ShadowCastingMode.Off;
            rainRend.receiveShadows = false;

            // 2. Salpicaduras al impactar techos/suelo
            var splashGo = new GameObject("ParticulasSalpicaduras");
            splashGo.transform.SetParent(rainGo.transform, false);

            splashPs = splashGo.AddComponent<ParticleSystem>();
            splashPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var splashMain = splashPs.main;
            splashMain.duration = 0.1f;
            splashMain.loop = false;
            splashMain.playOnAwake = false;
            splashMain.simulationSpace = ParticleSystemSimulationSpace.World;
            splashMain.maxParticles = 800;
            splashMain.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
            splashMain.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.3f);
            splashMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            splashMain.startColor = new Color(0.82f, 0.90f, 1f, 0.55f);
            splashMain.gravityModifier = 0.75f;

            var splashShape = splashPs.shape;
            splashShape.enabled = true;
            splashShape.shapeType = ParticleSystemShapeType.Hemisphere;
            splashShape.radius = 0.05f;
            splashShape.rotation = new Vector3(-90f, 0f, 0f);

            var splashEm = splashPs.emission;
            splashEm.enabled = true;
            splashEm.rateOverTime = 0f;
            splashEm.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, 2) });

            var splashSize = splashPs.sizeOverLifetime;
            splashSize.enabled = true;
            var sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.35f, 1.1f),
                new Keyframe(1f, 0.25f));
            splashSize.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var splashColor = splashPs.colorOverLifetime;
            splashColor.enabled = true;
            var splashGrad = new Gradient();
            splashGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            splashColor.color = new ParticleSystem.MinMaxGradient(splashGrad);

            var splashRend = splashPs.GetComponent<ParticleSystemRenderer>();
            splashRend.renderMode = ParticleSystemRenderMode.Billboard;
            splashRend.sharedMaterial = splashMat;
            splashRend.shadowCastingMode = ShadowCastingMode.Off;
            splashRend.receiveShadows = false;

            var subEmitters = rainPs.subEmitters;
            subEmitters.enabled = true;
            subEmitters.AddSubEmitter(splashPs, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);

            // 3. Neblina baja arrastrada por el viento
            var mistGo = new GameObject("ParticulasNeblinaLluvia");
            mistGo.transform.SetParent(transform, false);
            mistRoot = mistGo.transform;

            mistPs = mistGo.AddComponent<ParticleSystem>();
            mistPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var mistMain = mistPs.main;
            mistMain.duration = 6f;
            mistMain.loop = true;
            mistMain.playOnAwake = true;
            mistMain.simulationSpace = ParticleSystemSimulationSpace.World;
            mistMain.maxParticles = 120;
            mistMain.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6.5f);
            mistMain.startSpeed = 0f;
            mistMain.startSize = new ParticleSystem.MinMaxCurve(5f, 9f);
            mistMain.startColor = new Color(0.75f, 0.82f, 0.90f, 0.10f);

            var mistShape = mistPs.shape;
            mistShape.enabled = true;
            mistShape.shapeType = ParticleSystemShapeType.Box;
            mistShape.scale = new Vector3(22f, 3f, 22f);

            var mistVel = mistPs.velocityOverLifetime;
            mistVel.enabled = true;
            mistVel.space = ParticleSystemSimulationSpace.World;
            mistVel.x = new ParticleSystem.MinMaxCurve(0f);
            mistVel.y = new ParticleSystem.MinMaxCurve(0.08f);
            mistVel.z = new ParticleSystem.MinMaxCurve(0f);

            var mistColor = mistPs.colorOverLifetime;
            mistColor.enabled = true;
            var mistGrad = new Gradient();
            mistGrad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.35f),
                    new GradientAlphaKey(0.9f, 0.7f),
                    new GradientAlphaKey(0f, 1f)
                });
            mistColor.color = new ParticleSystem.MinMaxGradient(mistGrad);

            var mistEm = mistPs.emission;
            mistEm.enabled = true;
            mistEm.rateOverTime = 0f;

            var mistRend = mistPs.GetComponent<ParticleSystemRenderer>();
            mistRend.renderMode = ParticleSystemRenderMode.Billboard;
            mistRend.sharedMaterial = mistMat;
            mistRend.shadowCastingMode = ShadowCastingMode.Off;
            mistRend.receiveShadows = false;

            rainPs.Play();
            mistPs.Play();
        }

        private void CreateLightningLight()
        {
            var go = new GameObject("RelampagoLuz");
            go.transform.SetParent(transform, false);
            lightningLight = go.AddComponent<Light>();
            lightningLight.type = LightType.Directional;
            lightningLight.color = new Color(0.82f, 0.90f, 1f);
            lightningLight.shadows = LightShadows.None;
            lightningLight.intensity = 0f;
        }

        private void CreateProceduralAudio()
        {
            rainClip = GenerateRainLoopClip();
            thunderClip = GenerateThunderClip();

            rainAudioSource = gameObject.AddComponent<AudioSource>();
            rainAudioSource.clip = rainClip;
            rainAudioSource.loop = true;
            rainAudioSource.playOnAwake = false;
            rainAudioSource.spatialBlend = 0f;
            rainAudioSource.volume = 0f;

            rainLowPass = gameObject.AddComponent<AudioLowPassFilter>();
            rainLowPass.cutoffFrequency = 9500f;

            thunderAudioSource = gameObject.AddComponent<AudioSource>();
            thunderAudioSource.playOnAwake = false;
            thunderAudioSource.spatialBlend = 0f;
            thunderAudioSource.volume = 0.75f;
        }

        private static Texture2D GenerateRainStreakTexture()
        {
            const int w = 8;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Tex_RainStreakRuntime",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (float)y / (h - 1); // 0 = base de la gota, 1 = estela superior
                float verticalProfile = Mathf.Sin(v * Mathf.PI);
                float tipBias = Mathf.Lerp(1.0f, 0.35f, v);
                float vAlpha = Mathf.Pow(verticalProfile, 0.75f) * tipBias;

                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w * 2f - 1f;
                    float hAlpha = Mathf.Clamp01(1f - u * u);
                    float a = Mathf.Clamp01(vAlpha * hAlpha * hAlpha);
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * w + x] = new Color32(235, 245, 255, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateSplashTexture()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_RainSplashRuntime",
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
                    float core = Mathf.Clamp01(1f - r / 0.9f);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.58f) / 0.16f, 2f));
                    float a = Mathf.Clamp01(Mathf.Max(core * core * 0.6f, ring * 0.9f) * (r < 1f ? 1f : 0f));
                    pixels[y * size + x] = new Color32(240, 248, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateMistTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_RainMistRuntime",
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
                    float falloff = 1f - r;
                    float a = falloff * falloff * falloff;
                    pixels[y * size + x] = new Color32(225, 235, 245, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static AudioClip GenerateRainLoopClip()
        {
            const int sampleRate = 44100;
            const int length = sampleRate * 4;
            const int crossfade = 2048;

            var rng = new System.Random(1337);
            float[] data = new float[length];
            float[] extraTail = new float[crossfade];

            float b0 = 0f, b1 = 0f, b2 = 0f;
            float lp = 0f;

            for (int i = 0; i < length + crossfade; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                b0 = 0.997f * b0 + white * 0.029f;
                b1 = 0.985f * b1 + white * 0.032f;
                b2 = 0.950f * b2 + white * 0.048f;
                float pink = (b0 + b1 + b2 + white * 0.14f) * 0.35f;

                lp = lp * 0.78f + pink * 0.22f;
                float patter = rng.NextDouble() < 0.0022 ? (float)(rng.NextDouble() * 0.18 - 0.09) : 0f;
                float sample = Mathf.Clamp((lp * 0.7f + pink * 0.3f) * 0.55f + patter, -0.8f, 0.8f);

                if (i < length)
                    data[i] = sample;
                else
                    extraTail[i - length] = sample;
            }

            for (int i = 0; i < crossfade; i++)
            {
                float t = (float)i / crossfade;
                data[i] = Mathf.Lerp(extraTail[i], data[i], t);
            }

            var clip = AudioClip.Create("Audio_LluviaLoopRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateThunderClip()
        {
            const int sampleRate = 44100;
            const int length = (int)(sampleRate * 2.5f);

            var rng = new System.Random(7331);
            float[] data = new float[length];
            float rumble = 0f;

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / length;
                float attack = Mathf.Clamp01(t / 0.05f);
                float decay = Mathf.Exp(-3.2f * t);
                float swell = 0.7f + 0.3f * Mathf.Sin(t * 14f);
                float env = attack * decay * swell;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                rumble = rumble * 0.96f + white * 0.04f;
                data[i] = Mathf.Clamp(rumble * env * 2.8f, -0.95f, 0.95f);
            }

            for (int i = 0; i < 400; i++)
            {
                float fadeOut = (float)i / 400f;
                data[length - 1 - i] *= fadeOut;
            }

            var clip = AudioClip.Create("Audio_TruenoRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            RenderSettings.fog = baseFogEnabled;
            RenderSettings.fogColor = baseFogColor;
            RenderSettings.fogMode = baseFogMode;
            RenderSettings.fogStartDistance = baseFogStart;
            RenderSettings.fogEndDistance = baseFogEnd;
            RenderSettings.fogDensity = baseFogDensity;

            DestroyRuntimeObj(rainMat);
            DestroyRuntimeObj(splashMat);
            DestroyRuntimeObj(mistMat);
            DestroyRuntimeObj(rainStreakTex);
            DestroyRuntimeObj(splashTex);
            DestroyRuntimeObj(mistTex);
            DestroyRuntimeObj(rainClip);
            DestroyRuntimeObj(thunderClip);
        }

        private static void DestroyRuntimeObj(UnityEngine.Object obj)
        {
            if (obj != null)
                Destroy(obj);
        }
    }
}
