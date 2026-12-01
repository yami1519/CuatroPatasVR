using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Añade animaciones ambientales vivas sin modificar PuebloVR.unity:
    /// flotador en piscina, columpio del patio, árboles/plantas/enredaderas con viento
    /// sincronizado al clima, mariposas de día y luciérnagas al atardecer/noche.
    /// </summary>
    public sealed class AnimacionesEntornoPueblo : MonoBehaviour
    {
        private struct SwayTarget
        {
            public Transform transform;
            public Quaternion baseLocalRotation;
            public float phase;
            public float speed;
        }

        private struct FloatTarget
        {
            public Transform transform;
            public Vector3 baseLocalPos;
            public Quaternion baseLocalRot;
            public float phase;
        }

        private struct SwingTarget
        {
            public Transform transform;
            public Quaternion baseLocalRot;
            public float phase;
        }

        private struct ButterflyAgent
        {
            public Transform root;
            public Transform leftWingPivot;
            public Transform rightWingPivot;
            public Vector3 anchorPos;
            public float radiusX;
            public float radiusZ;
            public float orbitSpeed;
            public float flapSpeed;
            public float heightAmp;
            public float phase;
            public float currentScale;
        }

        private readonly List<FloatTarget> flamingoTargets = new List<FloatTarget>();
        private readonly List<SwingTarget> swingTargets = new List<SwingTarget>();
        private readonly List<SwayTarget> swayTargets = new List<SwayTarget>();
        private readonly List<ButterflyAgent> butterflies = new List<ButterflyAgent>();
        private readonly List<Texture2D> runtimeTextures = new List<Texture2D>();
        private readonly List<Material> runtimeMaterials = new List<Material>();

        private CicloDiaNoche cicloDiaNoche;
        private HouseFX houseFx;
        private Transform fireflyRoot;
        private ParticleSystem fireflyPs;
        private bool hasFireflyCamPos;
        private Vector3 smoothedFireflyPos;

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

            if (FindAnyObjectByType<AnimacionesEntornoPueblo>() != null)
                return;

            var go = new GameObject("AnimacionesEntornoPueblo");
            go.AddComponent<AnimacionesEntornoPueblo>();
        }

        private void Start()
        {
            cicloDiaNoche = FindAnyObjectByType<CicloDiaNoche>();
            houseFx = FindAnyObjectByType<HouseFX>();

            ScanEnvironmentProps();
            CreateButterflies();
            CreateFireflies();
        }

        private void ScanEnvironmentProps()
        {
            var excludedRoots = new List<Transform>();
            var walk = FindAnyObjectByType<PCWalkController>();
            if (walk != null) excludedRoots.Add(walk.transform);
            var moto = FindAnyObjectByType<MotoController>();
            if (moto != null) excludedRoots.Add(moto.transform);
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas != null)
                    excludedRoots.Add(canvas.transform);
            }

            var registeredSet = new HashSet<Transform>();
            var swayCandidates = new List<Transform>();

            foreach (Transform tf in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (tf == null || tf.gameObject.isStatic || IsUnderAnyRoot(tf, excludedRoots))
                    continue;

                string n = tf.name;
                if ((n.IndexOf("famingo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("flamingo", StringComparison.OrdinalIgnoreCase) >= 0) &&
                    IsValidIndividualProp(tf, 1.5f, 6f))
                {
                    registeredSet.Add(tf);
                    flamingoTargets.Add(new FloatTarget
                    {
                        transform = tf,
                        baseLocalPos = tf.localPosition,
                        baseLocalRot = tf.localRotation,
                        phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f)
                    });
                }
                else if (n.IndexOf("garden_swing_chair", StringComparison.OrdinalIgnoreCase) >= 0 &&
                         IsValidIndividualProp(tf, 1.2f, 6f))
                {
                    registeredSet.Add(tf);
                    swingTargets.Add(new SwingTarget
                    {
                        transform = tf,
                        baseLocalRot = tf.localRotation,
                        phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f)
                    });
                }
                else if (IsWindFoliageName(n))
                {
                    swayCandidates.Add(tf);
                }
            }

            foreach (Transform candidate in swayCandidates)
            {
                if (candidate == null || registeredSet.Contains(candidate) || HasAncestorInSet(candidate, registeredSet))
                    continue;
                if (!IsValidIndividualProp(candidate, 1.2f, 14f))
                    continue;

                registeredSet.Add(candidate);
                bool isTree = candidate.name.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0;

                swayTargets.Add(new SwayTarget
                {
                    transform = candidate,
                    baseLocalRotation = candidate.localRotation,
                    phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    speed = isTree ? UnityEngine.Random.Range(0.95f, 1.45f) : UnityEngine.Random.Range(1.5f, 2.3f)
                });
            }
        }

        private static bool IsWindFoliageName(string n)
        {
            return n.StartsWith("tree-large", StringComparison.OrdinalIgnoreCase) ||
                   n.StartsWith("tree-small", StringComparison.OrdinalIgnoreCase) ||
                   n.StartsWith("pottedPlant", StringComparison.OrdinalIgnoreCase) ||
                   n.StartsWith("Vines", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsValidIndividualProp(Transform tf, float maxHorizontalPivotOffset, float maxFootprintSize)
        {
            if (tf == null || tf.gameObject.isStatic || tf.childCount > 8)
                return false;

            Renderer[] rends = tf.GetComponentsInChildren<Renderer>(false);
            if (rends == null || rends.Length == 0)
                return false;

            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
            {
                if (rends[i] != null)
                    b.Encapsulate(rends[i].bounds);
            }

            if (b.size.x > maxFootprintSize || b.size.z > maxFootprintSize)
                return false;

            float horizDist = Vector2.Distance(
                new Vector2(b.center.x, b.center.z),
                new Vector2(tf.position.x, tf.position.z));

            return horizDist <= maxHorizontalPivotOffset;
        }

        private static bool IsUnderAnyRoot(Transform tf, List<Transform> roots)
        {
            foreach (Transform root in roots)
            {
                if (root != null && (tf == root || tf.IsChildOf(root)))
                    return true;
            }
            return false;
        }

        private static bool HasAncestorInSet(Transform tf, HashSet<Transform> set)
        {
            Transform p = tf.parent;
            while (p != null)
            {
                if (set.Contains(p))
                    return true;
                p = p.parent;
            }
            return false;
        }

        private void CreateButterflies()
        {
            Texture2D wingTex = GenerateButterflyWingTexture();
            runtimeTextures.Add(wingTex);

            Color[] palette =
            {
                new Color(1f, 0.68f, 0.36f, 0.92f),
                new Color(0.54f, 0.84f, 1f, 0.92f),
                new Color(1f, 0.92f, 0.48f, 0.92f),
                new Color(0.84f, 0.68f, 1f, 0.92f)
            };

            var wingMats = new Material[palette.Length];
            for (int i = 0; i < palette.Length; i++)
            {
                wingMats[i] = CreateTransparentMaterial(wingTex, palette[i], doubleSided: true, "Mat_MariposaAla_" + i);
                runtimeMaterials.Add(wingMats[i]);
            }

            Material bodyMat = CreateTransparentMaterial(Texture2D.whiteTexture, new Color(0.18f, 0.14f, 0.12f, 1f), doubleSided: false, "Mat_MariposaCuerpo");
            runtimeMaterials.Add(bodyMat);

            var anchors = new List<Vector3>();
            if (flamingoTargets.Count > 0 && flamingoTargets[0].transform != null)
                anchors.Add(flamingoTargets[0].transform.position + Vector3.up * 1.25f);
            if (swingTargets.Count > 0 && swingTargets[0].transform != null)
                anchors.Add(swingTargets[0].transform.position + Vector3.up * 1.35f);
            anchors.Add(new Vector3(4.5f, 1.35f, -9.5f));
            anchors.Add(new Vector3(-3.5f, 1.4f, -10.5f));
            anchors.Add(new Vector3(8f, 1.5f, -4f));

            var folder = new GameObject("MariposasPueblo");
            folder.transform.SetParent(transform, false);

            const int count = 8;
            for (int i = 0; i < count; i++)
            {
                Vector3 anchor = anchors[i % anchors.Count];
                var bRoot = new GameObject("Mariposa_" + (i + 1));
                bRoot.transform.SetParent(folder.transform, false);
                bRoot.transform.position = anchor;

                var bodyObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyIfPresent<Collider>(bodyObj);
                bodyObj.name = "Cuerpo";
                bodyObj.transform.SetParent(bRoot.transform, false);
                bodyObj.transform.localScale = new Vector3(0.012f, 0.012f, 0.075f);
                var bodyRend = bodyObj.GetComponent<Renderer>();
                if (bodyRend != null)
                {
                    bodyRend.sharedMaterial = bodyMat;
                    bodyRend.shadowCastingMode = ShadowCastingMode.Off;
                    bodyRend.receiveShadows = false;
                }

                Material mat = wingMats[i % wingMats.Length];
                Transform leftPivot = CreateWingPivot(bRoot.transform, "AlaIzquierda", -1f, mat);
                Transform rightPivot = CreateWingPivot(bRoot.transform, "AlaDerecha", 1f, mat);

                butterflies.Add(new ButterflyAgent
                {
                    root = bRoot.transform,
                    leftWingPivot = leftPivot,
                    rightWingPivot = rightPivot,
                    anchorPos = anchor + new Vector3(UnityEngine.Random.Range(-0.8f, 0.8f), UnityEngine.Random.Range(-0.15f, 0.35f), UnityEngine.Random.Range(-0.8f, 0.8f)),
                    radiusX = UnityEngine.Random.Range(1.4f, 3.0f),
                    radiusZ = UnityEngine.Random.Range(1.4f, 3.2f),
                    orbitSpeed = UnityEngine.Random.Range(0.45f, 0.85f),
                    flapSpeed = UnityEngine.Random.Range(14f, 20f),
                    heightAmp = UnityEngine.Random.Range(0.18f, 0.35f),
                    phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    currentScale = 1f
                });
            }
        }

        private static Transform CreateWingPivot(Transform parent, string pivotName, float sideSign, Material wingMat)
        {
            var pivot = new GameObject(pivotName);
            pivot.transform.SetParent(parent, false);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyIfPresent<Collider>(quad);
            quad.name = "MallaAla";
            quad.transform.SetParent(pivot.transform, false);

            const float wingW = 0.075f;
            const float wingH = 0.105f;
            quad.transform.localPosition = new Vector3(sideSign * (wingW * 0.5f), 0f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(sideSign * wingW, wingH, 1f);

            var rend = quad.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = wingMat;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            return pivot.transform;
        }

        private void CreateFireflies()
        {
            Texture2D glowTex = GenerateGlowTexture();
            runtimeTextures.Add(glowTex);

            Material fireflyMat = CreateTransparentMaterial(glowTex, Color.white, doubleSided: false, "Mat_LuciernagasRuntime");
            runtimeMaterials.Add(fireflyMat);

            var go = new GameObject("LuciernagasNocturnas");
            go.transform.SetParent(transform, false);
            fireflyRoot = go.transform;

            fireflyPs = go.AddComponent<ParticleSystem>();
            fireflyPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = fireflyPs.main;
            main.duration = 5f;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.startColor = new Color(0.86f, 1f, 0.45f, 0.95f);

            var shape = fireflyPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(22f, 4f, 22f);

            var vel = fireflyPs.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.12f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);

            var colLife = fireflyPs.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.85f, 1f, 0.45f), 0f),
                    new GradientColorKey(new Color(1f, 0.92f, 0.38f), 0.5f),
                    new GradientColorKey(new Color(0.75f, 1f, 0.45f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.95f, 0.25f),
                    new GradientAlphaKey(0.25f, 0.5f),
                    new GradientAlphaKey(0.95f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var em = fireflyPs.emission;
            em.enabled = true;
            em.rateOverTime = 0f;

            var rend = fireflyPs.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = fireflyMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;

            fireflyPs.Play();
        }

        private void Update()
        {
            float t = Time.time;
            float dt = Time.deltaTime;

            var climaSys = ClimaLluviaAnimado.Instance;
            EstadoClima clima = climaSys != null ? climaSys.EstadoActual : EstadoClima.Despejado;
            float rainIntensity = climaSys != null ? climaSys.IntensidadActual : 0f;

            float swayAmp = clima == EstadoClima.Tormenta
                ? Mathf.Lerp(0.65f, 2.6f, rainIntensity)
                : (clima == EstadoClima.LluviaSuave ? Mathf.Lerp(0.65f, 1.4f, rainIntensity) : 0.65f);
            float swingAmp = clima == EstadoClima.Tormenta
                ? Mathf.Lerp(2.0f, 5.5f, rainIntensity)
                : Mathf.Lerp(2.0f, 3.8f, rainIntensity);

            UpdateFlamingos(t);
            UpdateSwingChairs(t, swingAmp);
            UpdateFoliageSway(t, swayAmp);

            bool isDark = CheckIsDuskOrNight();
            UpdateButterflies(t, dt, clima, rainIntensity, isDark);
            UpdateFireflies(t, dt, clima, rainIntensity, isDark);
        }

        private void UpdateFlamingos(float t)
        {
            foreach (FloatTarget item in flamingoTargets)
            {
                if (item.transform == null) continue;
                float bob = Mathf.Sin(t * 1.8f + item.phase) * 0.035f;
                float rockX = Mathf.Sin(t * 1.3f + item.phase) * 3.5f;
                float rockZ = Mathf.Cos(t * 1.1f + item.phase * 0.7f) * 3.5f;
                float yaw = Mathf.Sin(t * 0.45f + item.phase) * 12f;

                item.transform.localPosition = item.baseLocalPos + Vector3.up * bob;
                item.transform.localRotation = item.baseLocalRot * Quaternion.Euler(rockX, yaw, rockZ);
            }
        }

        private void UpdateSwingChairs(float t, float swingAmp)
        {
            foreach (SwingTarget item in swingTargets)
            {
                if (item.transform == null) continue;
                float angle = Mathf.Sin(t * 1.4f + item.phase) * swingAmp;
                item.transform.localRotation = item.baseLocalRot * Quaternion.Euler(angle, 0f, 0f);
            }
        }

        private void UpdateFoliageSway(float t, float swayAmp)
        {
            foreach (SwayTarget item in swayTargets)
            {
                if (item.transform == null) continue;
                float bendX = Mathf.Sin(t * item.speed + item.phase) * swayAmp;
                float bendZ = Mathf.Cos(t * item.speed * 0.83f + item.phase * 1.3f) * (swayAmp * 0.75f);
                item.transform.localRotation = item.baseLocalRotation * Quaternion.Euler(bendX, 0f, bendZ);
            }
        }

        private void UpdateButterflies(float t, float dt, EstadoClima clima, float rainIntensity, bool isDark)
        {
            float targetScale;
            if (isDark || (clima == EstadoClima.Tormenta && rainIntensity > 0.45f))
                targetScale = 0f;
            else if (clima == EstadoClima.LluviaSuave && rainIntensity > 0.25f)
                targetScale = 0.85f;
            else
                targetScale = 1f;

            for (int i = 0; i < butterflies.Count; i++)
            {
                ButterflyAgent b = butterflies[i];
                if (b.root == null) continue;

                b.currentScale = Mathf.MoveTowards(b.currentScale, targetScale, dt * 1.2f);
                butterflies[i] = b;

                bool visible = b.currentScale > 0.02f;
                if (b.root.gameObject.activeSelf != visible)
                    b.root.gameObject.SetActive(visible);

                if (!visible)
                    continue;

                float a = t * b.orbitSpeed + b.phase;
                float x = Mathf.Sin(a) * b.radiusX;
                float z = Mathf.Sin(a * 0.5f + b.phase * 0.3f) * b.radiusZ;
                float y = Mathf.Sin(t * 2.4f + b.phase) * b.heightAmp;

                Vector3 pos = b.anchorPos + new Vector3(x, y, z);
                float dx = Mathf.Cos(a) * b.radiusX * b.orbitSpeed;
                float dz = Mathf.Cos(a * 0.5f + b.phase * 0.3f) * b.radiusZ * b.orbitSpeed * 0.5f;
                Vector3 fwd = new Vector3(dx, 0f, dz);
                if (fwd.sqrMagnitude > 0.0001f)
                    b.root.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);

                b.root.position = pos;
                b.root.localScale = Vector3.one * b.currentScale;

                float flap = Mathf.Sin(t * b.flapSpeed + b.phase) * 58f;
                if (b.leftWingPivot != null)
                    b.leftWingPivot.localRotation = Quaternion.Euler(0f, 0f, -flap);
                if (b.rightWingPivot != null)
                    b.rightWingPivot.localRotation = Quaternion.Euler(0f, 0f, flap);
            }
        }

        private void UpdateFireflies(float t, float dt, EstadoClima clima, float rainIntensity, bool isDark)
        {
            if (fireflyPs == null || fireflyRoot == null)
                return;

            Camera cam = MinimapSeguir.ObtenerCamaraActiva();
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            if (!hasFireflyCamPos)
            {
                smoothedFireflyPos = camPos;
                hasFireflyCamPos = true;
            }
            else
            {
                smoothedFireflyPos = Vector3.Lerp(smoothedFireflyPos, camPos, 1f - Mathf.Exp(-6f * dt));
            }

            fireflyRoot.position = smoothedFireflyPos + Vector3.up * 1.4f;

            var vel = fireflyPs.velocityOverLifetime;
            vel.x = new ParticleSystem.MinMaxCurve(Mathf.Sin(t * 0.7f) * 0.35f);
            vel.y = new ParticleSystem.MinMaxCurve(Mathf.Cos(t * 0.9f) * 0.18f + 0.06f);
            vel.z = new ParticleSystem.MinMaxCurve(Mathf.Cos(t * 0.6f) * 0.35f);

            float rate = 0f;
            if (isDark)
            {
                rate = (clima == EstadoClima.Tormenta && rainIntensity > 0.6f) ? 10f : 28f;
            }

            var em = fireflyPs.emission;
            em.enabled = rate > 0.1f;
            em.rateOverTime = new ParticleSystem.MinMaxCurve(rate);
        }

        private bool CheckIsDuskOrNight()
        {
            if (cicloDiaNoche != null)
            {
                if (cicloDiaNoche.EsDeNoche)
                    return true;
                if (cicloDiaNoche.sol != null && cicloDiaNoche.sol.transform.forward.y > -0.08f)
                    return true;
                return false;
            }

            if (houseFx != null)
            {
                var gm = GameManager.Get();
                if (gm != null && gm.data != null && gm.data.hour >= 18.5f)
                    return true;
            }

            return false;
        }

        private static Material CreateTransparentMaterial(Texture2D tex, Color tint, bool doubleSided, string matName)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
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
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Texture2D GenerateButterflyWingTexture()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_MariposaAlaRuntime",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size; // 0 = abajo, 1 = arriba
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size; // 0 = cuerpo, 1 = punta exterior

                    // Dos lóbulos: ala anterior (arriba) más ancha y ala posterior (abajo) más pequeña, unidos al eje del cuerpo (u = 0)
                    float dx1 = (u - 0.44f) / 0.46f;
                    float dy1 = (v - 0.64f) / 0.30f;
                    float upper = 1f - (dx1 * dx1 + dy1 * dy1);

                    float dx2 = (u - 0.34f) / 0.36f;
                    float dy2 = (v - 0.28f) / 0.24f;
                    float lower = 1f - (dx2 * dx2 + dy2 * dy2);

                    float shape = Mathf.Max(upper, lower);
                    float edge = Mathf.Clamp01(shape * 4.5f);

                    float innerShade = Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(u * 0.9f));
                    byte rgb = (byte)Mathf.RoundToInt(innerShade * 255f);
                    byte a = (byte)Mathf.RoundToInt(edge * 255f);
                    pixels[y * size + x] = new Color32(rgb, rgb, rgb, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateGlowTexture()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_LuciernagaRuntime",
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
                    float core = Mathf.Pow(1f - r, 2.4f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(core * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static void DestroyIfPresent<T>(GameObject obj) where T : Component
        {
            var comp = obj.GetComponent<T>();
            if (comp != null)
                Destroy(comp);
        }

        private void OnDestroy()
        {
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
        }
    }
}
