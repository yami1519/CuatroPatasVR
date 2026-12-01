using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Menú de Pausa y Guía de Controles (tecla P) con progreso de objetivos,
    /// control de volumen y botones Reanudar / Reiniciar / Menú Principal.
    /// </summary>
    public sealed class MenuPausaYGuia : MonoBehaviour
    {
        public static bool EstaPausado { get; private set; }

        private MotoController motoController;
        private GameObject pauseRoot;
        private TMP_Text objectivesText;
        private TMP_Text volumeLabelText;
        private Slider volumeSlider;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachIfGameplayScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EstaPausado = false;
            Time.timeScale = 1f;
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

            if (FindAnyObjectByType<MenuPausaYGuia>() != null)
                return;

            var go = new GameObject("MenuPausaYGuia");
            go.AddComponent<MenuPausaYGuia>();
        }

        private void Awake()
        {
            EstaPausado = false;
            Time.timeScale = 1f;
        }

        private void Start()
        {
            motoController = FindAnyObjectByType<MotoController>();
            CreatePauseUI();
            if (pauseRoot != null)
                pauseRoot.SetActive(false);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.pKey.wasPressedThisFrame)
                return;

            var gm = GameManager.Get();
            if (gm != null && gm.data != null && gm.data.IsGameOver)
                return;

            var hm = HouseManager.Instance;
            if (!EstaPausado && hm != null)
            {
                bool otherModalOpen =
                    (hm.shopPanel && hm.shopPanel.activeSelf) ||
                    (hm.summaryPanel && hm.summaryPanel.activeSelf) ||
                    (hm.gameOverPanel && hm.gameOverPanel.activeSelf);
                if (otherModalOpen)
                    return;
            }

            SetPaused(!EstaPausado);
        }

        public void SetPaused(bool paused)
        {
            EstaPausado = paused;
            Time.timeScale = paused ? 0f : 1f;

            if (pauseRoot != null)
                pauseRoot.SetActive(paused);

            if (paused)
            {
                RefreshPauseContent();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                var hm = HouseManager.Instance;
                if (hm != null && hm.IsUIOpen)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else if (motoController != null && motoController.IsMounted)
                {
                    bool firstPerson = motoController.IsFirstPersonRiding;
                    Cursor.lockState = firstPerson ? CursorLockMode.Locked : CursorLockMode.None;
                    Cursor.visible = !firstPerson;
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        private void RefreshPauseContent()
        {
            if (objectivesText != null)
            {
                objectivesText.text =
                    "<b>OBJETIVOS DE HOY</b>\n" +
                    FeedbackGatoYMisiones.ObtenerResumenObjetivos();
            }

            if (volumeSlider != null)
                volumeSlider.SetValueWithoutNotify(AudioListener.volume);
            UpdateVolumeLabel(AudioListener.volume);
        }

        private void OnVolumeChanged(float val)
        {
            AudioListener.volume = val;
            PlayerPrefs.SetFloat("CuatroPatas_Volumen", val);
            PlayerPrefs.Save();
            UpdateVolumeLabel(val);
        }

        private void UpdateVolumeLabel(float val)
        {
            if (volumeLabelText != null)
                volumeLabelText.text = $"Volumen general: {Mathf.RoundToInt(val * 100f)}%";
        }

        private void OnResumeClicked() => SetPaused(false);

        private void OnRestartClicked()
        {
            EstaPausado = false;
            Time.timeScale = 1f;
            if (HouseManager.Instance != null)
                HouseManager.Instance.Restart();
            else
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void OnMenuClicked()
        {
            EstaPausado = false;
            Time.timeScale = 1f;
            if (HouseManager.Instance != null)
                HouseManager.Instance.GoMenu();
            else
                SceneManager.LoadScene("Menu");
        }

        private void CreatePauseUI()
        {
            var hm = HouseManager.Instance;
            TMP_FontAsset font = hm != null && hm.infoText != null ? hm.infoText.font : TMP_Settings.defaultFontAsset;

            var canvasGo = new GameObject("CanvasPausaVR");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            pauseRoot = new GameObject("OverlayPausa");
            pauseRoot.transform.SetParent(canvasGo.transform, false);
            var ovRt = pauseRoot.AddComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero;
            ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero;
            ovRt.offsetMax = Vector2.zero;
            var ovImg = pauseRoot.AddComponent<Image>();
            ovImg.color = new Color(0.02f, 0.04f, 0.08f, 0.72f);

            var cardGo = new GameObject("PanelPausa");
            cardGo.transform.SetParent(pauseRoot.transform, false);
            var cardRt = cardGo.AddComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(720f, 560f);
            var cardImg = cardGo.AddComponent<Image>();
            cardImg.color = new Color(0.08f, 0.12f, 0.19f, 0.96f);

            CreateLabel(
                cardGo.transform, font, "Titulo",
                new Vector2(36f, 490f), new Vector2(648f, 44f),
                "<b>PAUSA — CUATRO PATAS VR</b>", 28f, TextAlignmentOptions.Center,
                new Color(1f, 0.92f, 0.62f, 1f));

            CreateLabel(
                cardGo.transform, font, "Controles",
                new Vector2(36f, 255f), new Vector2(648f, 220f),
                "<b>GUÍA DE CONTROLES</b>\n" +
                "• <b>WASD / Flechas:</b> Moverse o conducir la moto   • <b>Shift:</b> Correr\n" +
                "• <b>E:</b> Interactuar / Subir moto   • <b>F:</b> Bajar de la moto\n" +
                "• <b>V:</b> Cámara 1.ª / 3.ª persona (pie y moto)   • <b>G:</b> Saludar (Sabrina)\n" +
                "• <b>L:</b> Clima (Lluvia / Tormenta / Despejado)   • <b>Espacio:</b> Saltar / Freno\n" +
                "• <b>1 / 2:</b> Cambiar Humano / Gato   • <b>M:</b> Reparto   • <b>H:</b> Objetivos   • <b>P:</b> Pausa",
                18f, TextAlignmentOptions.TopLeft,
                new Color(0.92f, 0.96f, 1f, 1f));

            objectivesText = CreateLabel(
                cardGo.transform, font, "Objetivos",
                new Vector2(36f, 150f), new Vector2(648f, 100f),
                "", 18f, TextAlignmentOptions.TopLeft,
                new Color(0.75f, 0.95f, 0.84f, 1f));

            volumeLabelText = CreateLabel(
                cardGo.transform, font, "EtiquetaVolumen",
                new Vector2(36f, 108f), new Vector2(300f, 30f),
                "Volumen general: 80%", 18f, TextAlignmentOptions.MidlineLeft,
                new Color(0.92f, 0.96f, 1f, 1f));

            CreateVolumeSlider(cardGo.transform);

            CreateButton(cardGo.transform, font, "BtnReanudar", new Vector2(48f, 28f), new Vector2(190f, 50f),
                "Reanudar", new Color(0.18f, 0.62f, 0.42f, 1f), OnResumeClicked);
            CreateButton(cardGo.transform, font, "BtnReiniciar", new Vector2(265f, 28f), new Vector2(190f, 50f),
                "Reiniciar", new Color(0.22f, 0.46f, 0.72f, 1f), OnRestartClicked);
            CreateButton(cardGo.transform, font, "BtnMenu", new Vector2(482f, 28f), new Vector2(190f, 50f),
                "Menú Principal", new Color(0.58f, 0.26f, 0.28f, 1f), OnMenuClicked);
        }

        private void CreateVolumeSlider(Transform parent)
        {
            var sliderGo = new GameObject("SliderVolumen");
            sliderGo.transform.SetParent(parent, false);
            var sRt = sliderGo.AddComponent<RectTransform>();
            sRt.anchorMin = Vector2.zero;
            sRt.anchorMax = Vector2.zero;
            sRt.pivot = Vector2.zero;
            sRt.anchoredPosition = new Vector2(345f, 110f);
            sRt.sizeDelta = new Vector2(335f, 26f);

            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(sliderGo.transform, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.25f);
            bgRt.anchorMax = new Vector2(1f, 0.75f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgGo.AddComponent<Image>().color = new Color(0.20f, 0.26f, 0.36f, 1f);

            var fillAreaGo = new GameObject("Fill Area");
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            var faRt = fillAreaGo.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.25f);
            faRt.anchorMax = new Vector2(1f, 0.75f);
            faRt.offsetMin = new Vector2(5f, 0f);
            faRt.offsetMax = new Vector2(-5f, 0f);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            var fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            fillGo.AddComponent<Image>().color = new Color(0.32f, 0.78f, 0.92f, 1f);

            var handleAreaGo = new GameObject("Handle Slide Area");
            handleAreaGo.transform.SetParent(sliderGo.transform, false);
            var haRt = handleAreaGo.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(10f, 0f);
            haRt.offsetMax = new Vector2(-10f, 0f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(handleAreaGo.transform, false);
            var hRt = handleGo.AddComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(22f, 26f);
            var hImg = handleGo.AddComponent<Image>();
            hImg.color = Color.white;

            volumeSlider = sliderGo.AddComponent<Slider>();
            volumeSlider.fillRect = fillRt;
            volumeSlider.handleRect = hRt;
            volumeSlider.targetGraphic = hImg;
            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 1f;
            volumeSlider.SetValueWithoutNotify(AudioListener.volume);
            volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
        }

        private static TMP_Text CreateLabel(
            Transform parent,
            TMP_FontAsset font,
            string objName,
            Vector2 pos,
            Vector2 size,
            string text,
            float fontSize,
            TextAlignmentOptions align,
            Color color)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void CreateButton(
            Transform parent,
            TMP_FontAsset font,
            string objName,
            Vector2 pos,
            Vector2 size,
            string caption,
            Color bgColor,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.color = bgColor;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Texto");
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var tmp = txtGo.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = caption;
            tmp.fontSize = 20f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
        }

        private void OnDestroy()
        {
            EstaPausado = false;
            Time.timeScale = 1f;
        }
    }
}
