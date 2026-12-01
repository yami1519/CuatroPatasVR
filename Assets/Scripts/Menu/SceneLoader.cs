using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class SceneLoader : MonoBehaviour
{
    [Header("Nombres de Escenas")]
    [SerializeField] private string casaSceneName = "PuebloVR";
    [SerializeField] private string puebloSceneName = "PuebloVR";
    [SerializeField] private string tiendaSceneName = "TiendaVR";
    [SerializeField] private string menuSceneName = "Menu";

    [Header("Paneles del Menú (Opcional)")]
    [SerializeField] private GameObject panelElegirGato;
    [SerializeField] private GameObject panelOpciones;
    [SerializeField] private GameObject panelCreditos;

    private TMP_Text volumeLabel;

    private void Awake()
    {
        if (panelElegirGato == null)
            panelElegirGato = GameObject.Find("Panel_ElegirGato");

        Canvas canvas = GameObject.Find("UI_Menu")?.GetComponent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("SceneLoader requires the UI_Menu Canvas to build the Options and Credits panels.", this);
            return;
        }

        if (panelOpciones == null)
            panelOpciones = CreatePanel(canvas.transform, "Panel_Opciones", "Opciones");
        if (panelCreditos == null)
            panelCreditos = CreatePanel(canvas.transform, "Panel_Creditos", "Créditos");

        var optionsTitle = panelOpciones.transform.Find("Titulo")?.GetComponent<TMP_Text>();
        if (optionsTitle != null)
            optionsTitle.text = "Opciones";
        AddText(panelOpciones.transform, "Descripcion", "Volumen general", new Vector2(560f, 60f), new Vector2(0f, 55f), 28f);
        volumeLabel = AddText(panelOpciones.transform, "Volumen", "", new Vector2(280f, 50f), new Vector2(0f, -15f), 24f);
        ApplySavedVolume();
        CreatePanelButton(panelOpciones.transform, "VolumenMenos", "−", new Vector2(-85f, -95f), () => AdjustVolume(-0.1f), 70f);
        CreatePanelButton(panelOpciones.transform, "VolumenMas", "+", new Vector2(85f, -95f), () => AdjustVolume(0.1f), 70f);
        EnsureCloseButton(panelOpciones, CloseOpciones);

        AddText(panelCreditos.transform, "Contenido",
            "CuatroPatasVR\nUna aventura para cuidar, acompañar y explorar con tus gatos.",
            new Vector2(590f, 150f), new Vector2(0f, 5f), 26f);
        EnsureCloseButton(panelCreditos, CloseCreditos);

        var backButton = FindButton("volver");
        if (backButton != null)
            backButton.onClick.AddListener(CloseElegirGato);
        else
            Debug.LogError("SceneLoader could not find the 'volver' button in Panel_ElegirGato.", this);
    }

    // Botón: Jugar como Cuidador
    public void PlayAsCaregiver()
    {
        var gm = GameManager.Get();
        if (gm != null)
        {
            gm.SetRoleAndCat(PlayerRole.Caregiver, 0);
            gm.Save();
        }
        SceneManager.LoadScene(casaSceneName);
    }

    // Botón: Jugar como Gato (por defecto Gato 0)
    public void PlayAsCat()
    {
        var gm = GameManager.Get();
        if (gm != null)
        {
            gm.SetRoleAndCat(PlayerRole.CatPlayer, 0);
            gm.Save();
        }
        SceneManager.LoadScene(puebloSceneName);
    }

    // Elegir gato específico (0 = Nina, 1 = Teddy, 2 = Milo)
    public void PlayAsCatIndex(int catIndex)
    {
        var gm = GameManager.Get();
        if (gm != null)
        {
            gm.SetRoleAndCat(PlayerRole.CatPlayer, catIndex);
            gm.Save();
        }
        SceneManager.LoadScene(puebloSceneName);
    }

    public void LoadMenu()
    {
        if (!string.IsNullOrEmpty(menuSceneName))
            SceneManager.LoadScene(menuSceneName);
    }

    public void LoadSceneByName(string sceneName)
    {
        if (!string.IsNullOrEmpty(sceneName))
            SceneManager.LoadScene(sceneName);
    }

    public void OpenElegirGato()
    {
        if (panelOpciones != null) panelOpciones.SetActive(false);
        if (panelCreditos != null) panelCreditos.SetActive(false);
        if (panelElegirGato != null) panelElegirGato.SetActive(true);
    }

    public void CloseElegirGato()
    {
        if (panelElegirGato != null) panelElegirGato.SetActive(false);
    }

    public void OpenOpciones()
    {
        if (panelElegirGato != null) panelElegirGato.SetActive(false);
        if (panelCreditos != null) panelCreditos.SetActive(false);
        ApplySavedVolume();
        if (panelOpciones != null) panelOpciones.SetActive(true);
    }

    public void CloseOpciones()
    {
        if (panelOpciones != null) panelOpciones.SetActive(false);
    }

    public void OpenCreditos()
    {
        if (panelElegirGato != null) panelElegirGato.SetActive(false);
        if (panelOpciones != null) panelOpciones.SetActive(false);
        if (panelCreditos != null) panelCreditos.SetActive(true);
    }

    public void CloseCreditos()
    {
        if (panelCreditos != null) panelCreditos.SetActive(false);
    }

    public void QuitGame()
    {
        var gm = GameManager.Get();
        if (gm != null) gm.Save();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private GameObject CreatePanel(Transform parent, string panelName, string title)
    {
        var panel = new GameObject(panelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(parent, false);

        var rect = (RectTransform)panel.transform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(720f, 500f);

        var background = panel.GetComponent<Image>();
        background.color = new Color(0.08f, 0.10f, 0.14f, 0.96f);
        background.raycastTarget = true;
        AddText(panel.transform, "Titulo", title, new Vector2(620f, 70f), new Vector2(0f, 175f), 38f);
        panel.SetActive(false);
        return panel;
    }

    private void EnsureCloseButton(GameObject panel, UnityEngine.Events.UnityAction onClick)
    {
        if (panel.transform.Find("Cerrar") != null)
            return;

        CreatePanelButton(panel.transform, "Cerrar", "Volver", new Vector2(0f, -195f), onClick, 220f);
    }

    private Button CreatePanelButton(Transform parent, string objectName, string label, Vector2 position,
        UnityEngine.Events.UnityAction onClick, float width)
    {
        var buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        var rect = (RectTransform)buttonObject.transform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(width, 58f);

        var image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.82f, 0.48f, 0.25f, 1f);

        var button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(onClick);
        AddText(buttonObject.transform, "Texto", label, rect.sizeDelta, Vector2.zero, 22f);
        return button;
    }

    private TMP_Text AddText(Transform parent, string objectName, string value, Vector2 size, Vector2 position, float fontSize)
    {
        Transform existing = parent.Find(objectName);
        TMP_Text text;
        RectTransform rect;
        if (existing != null)
        {
            text = existing.GetComponent<TMP_Text>();
            rect = existing as RectTransform;
            if (text == null || rect == null)
                return text;
        }
        else
        {
            var textObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);
            rect = (RectTransform)textObject.transform;
            text = textObject.GetComponent<TextMeshProUGUI>();
        }

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private Button FindButton(string objectName)
    {
        Transform buttonTransform = panelElegirGato != null ? panelElegirGato.transform.Find(objectName) : null;
        return buttonTransform != null ? buttonTransform.GetComponent<Button>() : null;
    }

    private void AdjustVolume(float delta)
    {
        float volume = Mathf.Clamp01(PlayerPrefs.GetFloat(OptionsMenu.VolumeKey, 0.8f) + delta);
        AudioListener.volume = volume;
        PlayerPrefs.SetFloat(OptionsMenu.VolumeKey, volume);
        PlayerPrefs.Save();
        UpdateVolumeLabel();
    }

    private void UpdateVolumeLabel()
    {
        if (volumeLabel != null)
            volumeLabel.text = $"Volumen: {Mathf.RoundToInt(PlayerPrefs.GetFloat(OptionsMenu.VolumeKey, 0.8f) * 100f)}%";
    }

    private void ApplySavedVolume()
    {
        float volume = PlayerPrefs.GetFloat(OptionsMenu.VolumeKey, 0.8f);
        AudioListener.volume = volume;
        UpdateVolumeLabel();
    }
}