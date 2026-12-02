using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Sistema de entregas en moto para ganar monedas recorriendo el pueblo:
    /// baliza 3D visible en VR/PC, flecha guía flotante sobre la moto y pago de +25 monedas por entrega.
    /// </summary>
    public sealed class DeliveryMotoPueblo : MonoBehaviour
    {
        private struct DeliveryStop
        {
            public string nombre;
            public Vector3 position;
            public Vector3 approachPosition;
        }

        private const int PayPerDelivery = 25;
        private const float CompleteRadius = 4.8f;

        private static readonly string[] FallbackRoadNames =
        {
            "Avenida Norte",
            "Plaza Este",
            "Esquina Oeste",
            "Barrio Sur",
            "Parque Central",
            "Calle del Mirador",
            "Paseo del Puente",
            "Cruce Principal"
        };

        private readonly List<DeliveryStop> stops = new List<DeliveryStop>();
        private readonly List<Material> runtimeMaterials = new List<Material>();
        private readonly List<Texture2D> runtimeTextures = new List<Texture2D>();
        private readonly List<AudioClip> runtimeClips = new List<AudioClip>();

        private MotoController motoController;
        private PCWalkController pcWalk;

        private bool deliveryActive;
        private bool autoActivatedOnFirstMount;
        private bool waitingNextOrder;
        private float nextOrderTimer;
        private int currentStopIndex = -1;

        private Transform beaconRoot;
        private Transform beaconPackage;
        private Transform beaconRing;
        private ParticleSystem celebrationPs;
        private Transform arrowRoot;

        private GameObject bannerPanel;
        private TMP_Text bannerText;
        private int lastDisplayedStop = -1;
        private int lastDisplayedDist = -1;
        private bool lastWaitingState;

        private AudioSource deliveryAudio;
        private AudioClip rewardClip;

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
                FindAnyObjectByType<MotoController>() != null;

            if (!isGameplay)
                return;

            if (FindAnyObjectByType<DeliveryMotoPueblo>() != null)
                return;

            var go = new GameObject("SistemaEntregasMoto");
            go.AddComponent<DeliveryMotoPueblo>();
        }

        private void Start()
        {
            motoController = FindAnyObjectByType<MotoController>();
            pcWalk = FindAnyObjectByType<PCWalkController>();

            BuildDeliveryStops();
            CreateWorldVisuals();
            CreateBannerUI();
            CreateAudio();

            SetBeaconVisible(false);
            if (arrowRoot != null) arrowRoot.gameObject.SetActive(false);
            if (bannerPanel != null) bannerPanel.SetActive(false);
        }

        private void BuildDeliveryStops()
        {
            var waypoints = new List<RoadWaypoint>();
            foreach (RoadWaypoint wp in FindObjectsByType<RoadWaypoint>(FindObjectsSortMode.None))
            {
                if (wp != null)
                    waypoints.Add(wp);
            }

            AddStorefrontStop("Edificio PASTELERIA", "Pastelería", waypoints);
            AddStorefrontStop("Edificio BODEGA", "Bodega del Pueblo", waypoints);

            Vector3 houseCenter = new Vector3(0f, 0f, -6f);
            int roadNameIdx = 0;

            foreach (RoadWaypoint wp in waypoints)
            {
                if (stops.Count >= 8)
                    break;

                Vector3 candidate = wp.transform.position;
                candidate.y = 0.08f;

                if (FlatDistance(candidate, houseCenter) < 22f)
                    continue;

                bool tooClose = false;
                foreach (DeliveryStop existing in stops)
                {
                    if (FlatDistance(candidate, existing.position) < 25f)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose)
                    continue;

                string label = FallbackRoadNames[roadNameIdx % FallbackRoadNames.Length];
                roadNameIdx++;
                stops.Add(new DeliveryStop { nombre = label, position = candidate, approachPosition = candidate });
            }

            if (stops.Count < 2)
            {
                Vector3 avenida = new Vector3(0f, 0.08f, -16f);
                Vector3 plaza = new Vector3(40f, 0.08f, -16f);
                Vector3 esquina = new Vector3(-26f, 0.08f, -16f);
                stops.Add(new DeliveryStop { nombre = "Avenida Norte", position = avenida, approachPosition = avenida });
                stops.Add(new DeliveryStop { nombre = "Plaza Este", position = plaza, approachPosition = plaza });
                stops.Add(new DeliveryStop { nombre = "Esquina Oeste", position = esquina, approachPosition = esquina });
            }
        }

        private void AddStorefrontStop(string objectName, string displayName, List<RoadWaypoint> waypoints)
        {
            GameObject building = GameObject.Find(objectName);
            if (building == null)
                return;

            Vector3 buildingPos = building.transform.position;
            Renderer[] rends = building.GetComponentsInChildren<Renderer>(false);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++)
                {
                    if (rends[i] != null) b.Encapsulate(rends[i].bounds);
                }
                buildingPos = b.center;
            }

            Vector3 approachPos = buildingPos;
            RoadWaypoint nearest = null;
            float bestDist = float.MaxValue;
            foreach (RoadWaypoint wp in waypoints)
            {
                if (wp == null) continue;
                float d = FlatDistance(buildingPos, wp.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = wp;
                }
            }

            if (nearest != null)
            {
                Vector3 dir = nearest.transform.position - buildingPos;
                dir.y = 0f;
                float move = Mathf.Min(dir.magnitude * 0.72f, 9f);
                if (dir.sqrMagnitude > 0.01f)
                    approachPos = buildingPos + dir.normalized * move;
            }
            else
            {
                approachPos += building.transform.forward * 6f;
            }

            buildingPos.y = 0.08f;
            approachPos.y = 0.08f;
            stops.Add(new DeliveryStop
            {
                nombre = displayName,
                position = buildingPos,
                approachPosition = approachPos
            });
        }

        private void CreateWorldVisuals()
        {
            Texture2D ringTex = GenerateRingTexture(64);
            Texture2D sparkTex = GenerateSparkleTexture(32);
            runtimeTextures.Add(ringTex);
            runtimeTextures.Add(sparkTex);

            Material beamMat = CreateTransparentUnlitMat(Texture2D.whiteTexture, new Color(0.25f, 0.92f, 1f, 0.22f), doubleSided: true, "Mat_BalizaColumnaRuntime");
            Material ringMat = CreateTransparentUnlitMat(ringTex, new Color(1f, 0.85f, 0.32f, 0.92f), doubleSided: true, "Mat_BalizaAroRuntime");
            Material boxMat = CreateTransparentUnlitMat(Texture2D.whiteTexture, new Color(0.95f, 0.72f, 0.28f, 0.96f), doubleSided: false, "Mat_PaqueteEntregaRuntime");
            Material arrowMat = CreateTransparentUnlitMat(Texture2D.whiteTexture, new Color(0.32f, 0.96f, 0.85f, 0.95f), doubleSided: false, "Mat_FlechaEntregaRuntime");
            Material sparkMat = CreateTransparentUnlitMat(sparkTex, Color.white, doubleSided: false, "Mat_DestelloEntregaRuntime");
            runtimeMaterials.Add(beamMat);
            runtimeMaterials.Add(ringMat);
            runtimeMaterials.Add(boxMat);
            runtimeMaterials.Add(arrowMat);
            runtimeMaterials.Add(sparkMat);

            var beaconGo = new GameObject("BalizaEntrega");
            beaconGo.transform.SetParent(transform, false);
            beaconRoot = beaconGo.transform;

            var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            DestroyIfPresent<Collider>(pillar);
            pillar.name = "ColumnaLuz";
            pillar.transform.SetParent(beaconRoot, false);
            pillar.transform.localPosition = new Vector3(0f, 9f, 0f);
            pillar.transform.localScale = new Vector3(3.2f, 9f, 3.2f);
            SetRendererClean(pillar.GetComponent<Renderer>(), beamMat);

            var ringObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyIfPresent<Collider>(ringObj);
            ringObj.name = "AroSuelo";
            ringObj.transform.SetParent(beaconRoot, false);
            ringObj.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            ringObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringObj.transform.localScale = new Vector3(4.2f, 4.2f, 1f);
            SetRendererClean(ringObj.GetComponent<Renderer>(), ringMat);
            beaconRing = ringObj.transform;

            var pkgObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyIfPresent<Collider>(pkgObj);
            pkgObj.name = "PaqueteFlotante";
            pkgObj.transform.SetParent(beaconRoot, false);
            pkgObj.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            pkgObj.transform.localScale = Vector3.one * 0.72f;
            SetRendererClean(pkgObj.GetComponent<Renderer>(), boxMat);
            beaconPackage = pkgObj.transform;

            var fxGo = new GameObject("DestellosEntrega");
            fxGo.transform.SetParent(transform, false);
            celebrationPs = fxGo.AddComponent<ParticleSystem>();
            celebrationPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = celebrationPs.main;
            main.duration = 0.8f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.88f, 0.35f, 1f),
                new Color(0.35f, 0.95f, 1f, 1f));
            main.gravityModifier = 0.5f;

            var shape = celebrationPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.8f;

            var em = celebrationPs.emission;
            em.enabled = false;

            var rend = celebrationPs.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = sparkMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;

            var arrowGo = new GameObject("FlechaEntrega3D");
            arrowGo.transform.SetParent(transform, false);
            arrowRoot = arrowGo.transform;

            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyIfPresent<Collider>(shaft);
            shaft.name = "CuerpoFlecha";
            shaft.transform.SetParent(arrowRoot, false);
            shaft.transform.localPosition = new Vector3(0f, 0f, -0.1f);
            shaft.transform.localScale = new Vector3(0.14f, 0.08f, 0.65f);
            SetRendererClean(shaft.GetComponent<Renderer>(), arrowMat);

            var tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyIfPresent<Collider>(tip);
            tip.name = "PuntaFlecha";
            tip.transform.SetParent(arrowRoot, false);
            tip.transform.localPosition = new Vector3(0f, 0f, 0.28f);
            tip.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            tip.transform.localScale = new Vector3(0.28f, 0.09f, 0.28f);
            SetRendererClean(tip.GetComponent<Renderer>(), arrowMat);
        }

        private void CreateBannerUI()
        {
            var hm = HouseManager.Instance;
            TMP_FontAsset fontAsset = hm != null && hm.infoText != null ? hm.infoText.font : TMP_Settings.defaultFontAsset;

            var canvasGo = new GameObject("HUD_EntregaMoto");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 25;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panelGo = new GameObject("PanelEntrega");
            panelGo.transform.SetParent(canvasGo.transform, false);
            var rt = panelGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -22f);
            rt.sizeDelta = new Vector2(540f, 44f);

            var bg = panelGo.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.11f, 0.17f, 0.84f);
            bg.raycastTarget = false;

            var txtGo = new GameObject("TextoEntrega");
            txtGo.transform.SetParent(panelGo.transform, false);
            var trt = txtGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 4f);
            trt.offsetMax = new Vector2(-14f, -4f);

            bannerText = txtGo.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) bannerText.font = fontAsset;
            bannerText.fontSize = 21f;
            bannerText.color = new Color(0.95f, 0.98f, 1f, 1f);
            bannerText.alignment = TextAlignmentOptions.Center;
            bannerText.raycastTarget = false;

            bannerPanel = panelGo;
        }

        private void CreateAudio()
        {
            rewardClip = GenerateRewardChime();
            runtimeClips.Add(rewardClip);

            deliveryAudio = gameObject.AddComponent<AudioSource>();
            deliveryAudio.playOnAwake = false;
            deliveryAudio.spatialBlend = 0f;
        }

        private void Update()
        {
            var hm = HouseManager.Instance;
            bool uiOpen = hm != null && hm.IsUIOpen;
            var gm = GameManager.Get();
            bool isCat = gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer;

            if (!autoActivatedOnFirstMount && motoController != null && motoController.IsMounted)
            {
                autoActivatedOnFirstMount = true;
                if (!deliveryActive)
                    ActivateDelivery(announce: true);
            }

            var kb = Keyboard.current;
            if (!uiOpen && kb != null && kb.mKey.wasPressedThisFrame)
            {
                if (deliveryActive)
                {
                    deliveryActive = false;
                    waitingNextOrder = false;
                    SetBeaconVisible(false);
                    if (arrowRoot != null) arrowRoot.gameObject.SetActive(false);
                    if (bannerPanel != null) bannerPanel.SetActive(false);
                    hm?.Notify("Reparto en moto en pausa · Pulsa M para reanudar");
                }
                else
                {
                    ActivateDelivery(announce: true);
                }
            }

            if (bannerPanel != null)
            {
                bool showBanner = deliveryActive && !uiOpen && currentStopIndex >= 0;
                if (bannerPanel.activeSelf != showBanner)
                    bannerPanel.SetActive(showBanner);
            }

            if (!deliveryActive || currentStopIndex < 0 || currentStopIndex >= stops.Count)
                return;

            if (waitingNextOrder)
            {
                nextOrderTimer -= Time.deltaTime;
                UpdateBannerText(0, waiting: true);
                if (nextOrderTimer <= 0f)
                {
                    waitingNextOrder = false;
                    PickNextStop();
                }
                return;
            }

            DeliveryStop stop = stops[currentStopIndex];
            AnimateBeacon(stop.position);

            Vector3 playerPos = GetPlayerPosition();
            int distMeters = Mathf.RoundToInt(FlatDistance(playerPos, stop.approachPosition));
            UpdateBannerText(distMeters, waiting: false);

            UpdateArrow(stop.approachPosition);

            if (!uiOpen && !isCat && distMeters <= CompleteRadius)
                CompleteCurrentDelivery(stop);
        }

        private void ActivateDelivery(bool announce)
        {
            if (stops.Count == 0)
                return;

            deliveryActive = true;
            waitingNextOrder = false;
            PickNextStop();

            if (announce && currentStopIndex >= 0)
                HouseManager.Instance?.Notify($"Reparto activo: lleva el pedido a {stops[currentStopIndex].nombre} (+{PayPerDelivery} monedas)");
        }

        private void PickNextStop()
        {
            if (stops.Count == 0) return;

            int next = currentStopIndex;
            if (stops.Count == 1)
            {
                next = 0;
            }
            else
            {
                for (int tries = 0; tries < 6 && next == currentStopIndex; tries++)
                    next = UnityEngine.Random.Range(0, stops.Count);
                if (next == currentStopIndex)
                    next = (currentStopIndex + 1) % stops.Count;
            }

            currentStopIndex = next;
            if (beaconRoot != null)
                beaconRoot.position = stops[currentStopIndex].position;
            SetBeaconVisible(true);
        }

        private void CompleteCurrentDelivery(DeliveryStop stop)
        {
            if (celebrationPs != null)
            {
                celebrationPs.transform.position = stop.approachPosition + Vector3.up * 1.1f;
                celebrationPs.Emit(24);
            }

            if (deliveryAudio != null && rewardClip != null)
                deliveryAudio.PlayOneShot(rewardClip, 0.5f);

            GameManager.Get().AddCoins(PayPerDelivery);
            FeedbackGatoYMisiones.RegistrarEntregaMoto();
            HouseManager.Instance?.Notify($"¡Entrega en {stop.nombre} completada! +{PayPerDelivery} monedas");

            waitingNextOrder = true;
            nextOrderTimer = 1.4f;
            SetBeaconVisible(false);
            if (arrowRoot != null) arrowRoot.gameObject.SetActive(false);
        }

        private void AnimateBeacon(Vector3 basePos)
        {
            if (beaconRoot != null)
                beaconRoot.position = basePos;

            float t = Time.time;
            if (beaconPackage != null)
            {
                beaconPackage.localPosition = new Vector3(0f, 1.6f + Mathf.Sin(t * 2.6f) * 0.22f, 0f);
                beaconPackage.Rotate(Vector3.up, 55f * Time.deltaTime, Space.World);
            }

            if (beaconRing != null)
            {
                float s = 4.2f + Mathf.Sin(t * 3.5f) * 0.45f;
                beaconRing.localScale = new Vector3(s, s, 1f);
            }
        }

        private void UpdateArrow(Vector3 targetPos)
        {
            if (arrowRoot == null)
                return;

            bool showArrow = deliveryActive && !waitingNextOrder && motoController != null && motoController.IsMounted;
            if (arrowRoot.gameObject.activeSelf != showArrow)
                arrowRoot.gameObject.SetActive(showArrow);

            if (!showArrow)
                return;

            Vector3 arrowPos = motoController.transform.position + Vector3.up * 2.15f;
            arrowRoot.position = arrowPos;

            Vector3 flatDir = targetPos - arrowPos;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.01f)
                arrowRoot.rotation = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
        }

        private void UpdateBannerText(int distMeters, bool waiting)
        {
            if (bannerText == null)
                return;

            if (waiting == lastWaitingState && currentStopIndex == lastDisplayedStop && distMeters == lastDisplayedDist)
                return;

            lastWaitingState = waiting;
            lastDisplayedStop = currentStopIndex;
            lastDisplayedDist = distMeters;

            if (waiting)
                bannerText.text = "¡Entrega completada! Buscando siguiente pedido...";
            else if (currentStopIndex >= 0 && currentStopIndex < stops.Count)
                bannerText.text = $"Entrega: {stops[currentStopIndex].nombre} ({distMeters} m) · +{PayPerDelivery} monedas";
        }

        private Vector3 GetPlayerPosition()
        {
            if (motoController != null && motoController.IsMounted)
                return motoController.transform.position;
            if (pcWalk != null)
                return pcWalk.transform.position;
            Camera cam = MinimapSeguir.ObtenerCamaraActiva();
            return cam != null ? cam.transform.position : Vector3.zero;
        }

        private void SetBeaconVisible(bool visible)
        {
            if (beaconRoot != null && beaconRoot.gameObject.activeSelf != visible)
                beaconRoot.gameObject.SetActive(visible);
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static void SetRendererClean(Renderer rend, Material mat)
        {
            if (rend == null) return;
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        private static Material CreateTransparentUnlitMat(Texture2D tex, Color tint, bool doubleSided, string matName)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader) { name = matName, mainTexture = tex };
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
                name = "Tex_BalizaAroRuntime",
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
                    float outer = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.08f, 2f));
                    float inner = Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.07f, 2f)) * 0.6f;
                    float a = Mathf.Clamp01((outer + inner) * (r <= 1f ? 1f : 0f));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D GenerateSparkleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tex_EntregaSparkleRuntime",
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

        private static AudioClip GenerateRewardChime()
        {
            const int sampleRate = 44100;
            const int length = (int)(sampleRate * 0.45f);
            float[] data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / sampleRate;
                float freq;
                float localT;
                if (t < 0.12f) { freq = 523.25f; localT = t; }
                else if (t < 0.24f) { freq = 659.25f; localT = t - 0.12f; }
                else { freq = 783.99f; localT = t - 0.24f; }

                float env = Mathf.Exp(-10f * localT) * Mathf.Clamp01(localT / 0.008f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f +
                             Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.2f;
                data[i] = Mathf.Clamp(wave * env * 0.45f, -0.8f, 0.8f);
            }

            var clip = AudioClip.Create("Audio_EntregaMonedasRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void DestroyIfPresent<T>(GameObject obj) where T : Component
        {
            var comp = obj.GetComponent<T>();
            if (comp != null) Destroy(comp);
        }

        private void OnDestroy()
        {
            foreach (Material m in runtimeMaterials)
                if (m != null) Destroy(m);
            runtimeMaterials.Clear();

            foreach (Texture2D tex in runtimeTextures)
                if (tex != null) Destroy(tex);
            runtimeTextures.Clear();

            foreach (AudioClip clip in runtimeClips)
                if (clip != null) Destroy(clip);
            runtimeClips.Clear();
        }
    }
}
