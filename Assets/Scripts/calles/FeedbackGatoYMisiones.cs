using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Maullidos reactivos cuando el gato necesita cuidados, alerta ante carros en movimiento
    /// en modo gato y tarjeta compacta de objetivos diarios (tecla H para ocultar/mostrar).
    /// </summary>
    public sealed class FeedbackGatoYMisiones : MonoBehaviour
    {
        public static bool ObjCuidado { get; private set; }
        public static bool ObjAcaricia { get; private set; }
        public static bool ObjEntrega { get; private set; }
        public static bool ObjExplorarGato { get; private set; }

        private static bool bonusPaid;

        private readonly List<CatModeController> catModes = new List<CatModeController>();
        private readonly List<CarTrafficMover> trafficCars = new List<CarTrafficMover>();
        private readonly List<AudioClip> runtimeClips = new List<AudioClip>();

        private Collider zonaCasa;
        private AudioSource feedbackAudio;
        private AudioClip meowClip;
        private AudioClip bonusClip;

        private float meowTimer;
        private float toastCooldown;
        private float carWarnCooldown;

        private GameObject cardPanel;
        private TMP_Text cardText;
        private bool hudVisible = true;

        private bool lastCuidado;
        private bool lastAcaricia;
        private bool lastEntrega;
        private bool lastExplorar;
        private bool lastBonus;
        private bool cardInitialized;

        public static void RegistrarCuidadoGato() => ObjCuidado = true;
        public static void RegistrarAcariciaGato() => ObjAcaricia = true;
        public static void RegistrarEntregaMoto() => ObjEntrega = true;

        public static string ObtenerResumenObjetivos()
        {
            return
                $"{(ObjCuidado ? "[✓]" : "[ ]")} Alimenta o da agua al gato\n" +
                $"{(ObjAcaricia ? "[✓]" : "[ ]")} Acaricia a tu gato\n" +
                $"{(ObjEntrega ? "[✓]" : "[ ]")} Haz una entrega en moto [M]\n" +
                $"{(ObjExplorarGato ? "[✓]" : "[ ]")} Sal al pueblo siendo gato [2]";
        }

        private static void ResetSessionProgress()
        {
            ObjCuidado = false;
            ObjAcaricia = false;
            ObjEntrega = false;
            ObjExplorarGato = false;
            bonusPaid = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachIfGameplayScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ResetSessionProgress();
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
                FindAnyObjectByType<HouseManager>() != null;

            if (!isGameplay)
                return;

            if (FindAnyObjectByType<FeedbackGatoYMisiones>() != null)
                return;

            var go = new GameObject("SistemaMisionesGato");
            go.AddComponent<FeedbackGatoYMisiones>();
        }

        private void Awake()
        {
            ResetSessionProgress();
        }

        private void Start()
        {
            zonaCasa = GameObject.Find("ZonaCasa")?.GetComponent<Collider>();

            foreach (CatModeController c in FindObjectsByType<CatModeController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c != null) catModes.Add(c);
            }

            foreach (CarTrafficMover car in FindObjectsByType<CarTrafficMover>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (car != null) trafficCars.Add(car);
            }

            CreateAudio();
            CreateObjectivesHUD();
            meowTimer = UnityEngine.Random.Range(15f, 25f);
            RefreshObjectivesText(force: true);
        }

        private void CreateAudio()
        {
            meowClip = GenerateMeowClip();
            bonusClip = GenerateBonusChime();
            runtimeClips.Add(meowClip);
            runtimeClips.Add(bonusClip);

            feedbackAudio = gameObject.AddComponent<AudioSource>();
            feedbackAudio.playOnAwake = false;
            feedbackAudio.spatialBlend = 0f;
        }

        private void CreateObjectivesHUD()
        {
            var hm = HouseManager.Instance;
            TMP_FontAsset fontAsset = hm != null && hm.infoText != null ? hm.infoText.font : TMP_Settings.defaultFontAsset;

            var canvasGo = new GameObject("HUD_ObjetivosDia");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 24;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panelGo = new GameObject("TarjetaObjetivos");
            panelGo.transform.SetParent(canvasGo.transform, false);
            var rt = panelGo.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(18f, 18f);
            rt.sizeDelta = new Vector2(360f, 165f);

            var bg = panelGo.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.10f, 0.16f, 0.80f);
            bg.raycastTarget = false;

            var txtGo = new GameObject("TextoObjetivos");
            txtGo.transform.SetParent(panelGo.transform, false);
            var trt = txtGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 10f);
            trt.offsetMax = new Vector2(-14f, -10f);

            cardText = txtGo.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) cardText.font = fontAsset;
            cardText.fontSize = 18f;
            cardText.color = new Color(0.94f, 0.97f, 1f, 1f);
            cardText.alignment = TextAlignmentOptions.TopLeft;
            cardText.raycastTarget = false;

            cardPanel = panelGo;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (toastCooldown > 0f) toastCooldown -= dt;
            if (carWarnCooldown > 0f) carWarnCooldown -= dt;

            var hm = HouseManager.Instance;
            bool uiOpen = hm != null && hm.IsUIOpen;
            var gm = GameManager.Get();
            GameData d = gm != null ? gm.data : null;

            var kb = Keyboard.current;
            if (!uiOpen && kb != null && kb.hKey.wasPressedThisFrame)
                hudVisible = !hudVisible;

            if (cardPanel != null)
            {
                bool show = hudVisible && !uiOpen;
                if (cardPanel.activeSelf != show)
                    cardPanel.SetActive(show);
            }

            if (uiOpen || d == null)
            {
                RefreshObjectivesText(force: false);
                return;
            }

            CatModeController activeCat = GetActiveControlledCat();
            if (!ObjExplorarGato && d.role == PlayerRole.CatPlayer && activeCat != null)
            {
                Vector3 pos = activeCat.transform.position;
                bool outdoors = zonaCasa != null
                    ? !zonaCasa.bounds.Contains(pos)
                    : FlatDistance(pos, new Vector3(0f, 0f, -6f)) > 10f;

                if (outdoors)
                    ObjExplorarGato = true;
            }

            if (!bonusPaid && ObjCuidado && ObjAcaricia && ObjEntrega && ObjExplorarGato)
            {
                bonusPaid = true;
                gm.AddCoins(30);
                if (feedbackAudio != null && bonusClip != null)
                    feedbackAudio.PlayOneShot(bonusClip, 0.55f);
                hm?.Notify("¡Objetivos del día completados! +30 monedas extra");
            }

            UpdateReactiveMeow(dt, d, hm);
            UpdateCarDangerAlert(d, activeCat, hm);
            RefreshObjectivesText(force: false);
        }

        private void UpdateReactiveMeow(float dt, GameData d, HouseManager hm)
        {
            meowTimer -= dt;
            if (meowTimer > 0f)
                return;

            meowTimer = UnityEngine.Random.Range(22f, 35f);
            bool needsCare = d.catIsSick || d.hunger < 25f || d.thirst < 25f || d.cleanliness < 25f;
            if (!needsCare)
                return;

            Vector3? catPos = null;
            if (CatMood.Instance != null)
            {
                catPos = CatMood.Instance.transform.position;
            }
            else
            {
                CatModeController activeCat = GetActiveControlledCat();
                if (activeCat != null)
                    catPos = activeCat.transform.position;
            }

            if (meowClip != null)
            {
                if (catPos.HasValue)
                    AudioSource.PlayClipAtPoint(meowClip, catPos.Value, 0.55f);
                else if (feedbackAudio != null)
                    feedbackAudio.PlayOneShot(meowClip, 0.45f);
            }

            if (toastCooldown <= 0f)
            {
                toastCooldown = 45f;
                string alert = d.catIsSick
                    ? "Miau... ¡tu gato está enfermo! Compra veterinario en la tienda"
                    : "Miau... tu gato necesita comida, agua o limpieza en casa";
                hm?.Notify(alert);
            }
        }

        private void UpdateCarDangerAlert(GameData d, CatModeController activeCat, HouseManager hm)
        {
            if (d.role != PlayerRole.CatPlayer || activeCat == null || activeCat.IsHitByCar || carWarnCooldown > 0f)
                return;

            Vector3 catPos = activeCat.transform.position;
            foreach (CarTrafficMover car in trafficCars)
            {
                if (car == null || !car.gameObject.activeInHierarchy || !car.EstaEnMovimiento)
                    continue;

                Vector3 toCat = catPos - car.transform.position;
                toCat.y = 0f;
                float dist = toCat.magnitude;
                if (dist > 0.5f && dist < 13f && Vector3.Dot(car.transform.forward, toCat / dist) > 0.45f)
                {
                    carWarnCooldown = 3.5f;
                    hm?.Notify("¡Cuidado! Se acerca un carro");
                    break;
                }
            }
        }

        private CatModeController GetActiveControlledCat()
        {
            foreach (CatModeController c in catModes)
            {
                if (c != null && c.isActiveAndEnabled && c.IsPlayerControlled)
                    return c;
            }
            return null;
        }

        private void RefreshObjectivesText(bool force)
        {
            if (cardText == null)
                return;

            if (!force &&
                cardInitialized &&
                lastCuidado == ObjCuidado &&
                lastAcaricia == ObjAcaricia &&
                lastEntrega == ObjEntrega &&
                lastExplorar == ObjExplorarGato &&
                lastBonus == bonusPaid)
            {
                return;
            }

            cardInitialized = true;
            lastCuidado = ObjCuidado;
            lastAcaricia = ObjAcaricia;
            lastEntrega = ObjEntrega;
            lastExplorar = ObjExplorarGato;
            lastBonus = bonusPaid;

            string title = bonusPaid
                ? "<b>OBJETIVOS DEL DÍA (¡LISTO!)</b>"
                : "<b>OBJETIVOS DEL DÍA (+30)</b>";

            cardText.text =
                $"{title}\n" +
                ObtenerResumenObjetivos() +
                "\n<size=14><color=#B8D4EA>[H] Ocultar · [P] Pausa y controles</color></size>";
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static AudioClip GenerateMeowClip()
        {
            const int sampleRate = 44100;
            const int length = (int)(sampleRate * 0.45f);
            float[] data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / sampleRate;
                float norm = t / 0.45f;
                float freq = norm < 0.35f
                    ? Mathf.Lerp(620f, 880f, norm / 0.35f)
                    : Mathf.Lerp(880f, 510f, (norm - 0.35f) / 0.65f);

                float attack = Mathf.Clamp01(norm / 0.12f);
                float release = Mathf.Clamp01((1f - norm) / 0.28f);
                float env = attack * release;

                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.6f +
                             Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.25f +
                             Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * 0.10f;
                data[i] = Mathf.Clamp(wave * env * 0.38f, -0.75f, 0.75f);
            }

            var clip = AudioClip.Create("Audio_MiauRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip GenerateBonusChime()
        {
            const int sampleRate = 44100;
            const int length = (int)(sampleRate * 0.52f);
            float[] data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / sampleRate;
                float freq = t < 0.13f ? 523.25f : (t < 0.26f ? 659.25f : (t < 0.38f ? 783.99f : 1046.5f));
                float localT = t % 0.13f;
                float env = Mathf.Exp(-9f * localT) * Mathf.Clamp01(localT / 0.008f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f +
                             Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.15f;
                data[i] = Mathf.Clamp(wave * env * 0.45f, -0.8f, 0.8f);
            }

            var clip = AudioClip.Create("Audio_ObjetivosBonusRuntime", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (AudioClip clip in runtimeClips)
            {
                if (clip != null) Destroy(clip);
            }
            runtimeClips.Clear();
        }
    }
}
