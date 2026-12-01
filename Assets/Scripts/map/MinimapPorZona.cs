using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Va en la CamaraMinimapa (siempre activa).
// Oculta el minimapa dentro de casa y oculta las barras de necesidades del gato al salir a la calle.
public class MinimapPorZona : MonoBehaviour
{
    [Tooltip("El canvas del minimapa que se oculta adentro de casa")]
    public GameObject minimapCanvas;
    [Tooltip("Un Box Collider (puede ser trigger) que cubre toda la casa")]
    public Collider zonaCasa;

    private readonly List<GameObject> hudCasa = new List<GameObject>();

    void Start()
    {
        ApplyCyberpunkStyle();

        Transform uiCasa = null;
        var hm = HouseManager.Instance;
        if (hm != null && hm.hungerFill != null && hm.hungerFill.transform.parent != null)
            uiCasa = hm.hungerFill.transform.parent.parent;

        if (uiCasa == null)
        {
            var go = GameObject.Find("UI_Casa");
            if (go != null) uiCasa = go.transform;
        }

        if (uiCasa != null)
        {
            foreach (Transform child in uiCasa)
            {
                if (child == null) continue;
                string n = child.name;
                if (n.StartsWith("Barra_", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("Etiqueta_", StringComparison.OrdinalIgnoreCase))
                {
                    hudCasa.Add(child.gameObject);
                }
            }

            AddHudObject(hm != null && hm.infoText != null ? hm.infoText.gameObject : null);
            AddHudObject(uiCasa.Find("Reloj")?.gameObject);
        }
    }

    private void ApplyCyberpunkStyle()
    {
        Transform map = minimapCanvas != null ? minimapCanvas.transform.Find("Minimap") : null;
        if (map == null) return;

        RectTransform mapRect = map.GetComponent<RectTransform>();
        RawImage mapImage = map.GetComponent<RawImage>();
        if (mapRect == null || mapImage == null) return;

        const float mapSize = 110f;
        const float framePadding = 4f;
        mapRect.sizeDelta = new Vector2(mapSize, mapSize);
        mapImage.color = new Color(0.58f, 0.78f, 1f, 0.9f);
        mapImage.raycastTarget = false;

        Transform tint = map.Find("MinimapCyberpunkTint");
        if (tint == null)
        {
            var tintObject = new GameObject(
                "MinimapCyberpunkTint",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            tint = tintObject.transform;
            tint.SetParent(map, false);
        }

        RectTransform tintRect = tint.GetComponent<RectTransform>();
        tintRect.anchorMin = Vector2.zero;
        tintRect.anchorMax = Vector2.one;
        tintRect.offsetMin = Vector2.zero;
        tintRect.offsetMax = Vector2.zero;
        tint.SetAsFirstSibling();

        Image tintImage = tint.GetComponent<Image>();
        tintImage.color = new Color(0.01f, 0.04f, 0.12f, 0.36f);
        tintImage.raycastTarget = false;

        Transform arrow = map.Find("▲");
        if (arrow != null)
        {
            RectTransform arrowRect = arrow.GetComponent<RectTransform>();
            if (arrowRect != null)
            {
                arrowRect.anchoredPosition = Vector2.zero;
                arrowRect.sizeDelta = new Vector2(86f, 28f);
            }

            TMP_Text arrowText = arrow.GetComponent<TMP_Text>();
            if (arrowText != null)
            {
                arrowText.fontSize = 22f;
                arrowText.color = new Color(0.25f, 0.95f, 1f, 1f);
            }
        }

        Transform frame = map.parent.Find("MinimapCyberpunkFrame");
        if (frame == null)
        {
            var frameObject = new GameObject(
                "MinimapCyberpunkFrame",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            frame = frameObject.transform;
            frame.SetParent(map.parent, false);
        }

        RectTransform frameRect = frame.GetComponent<RectTransform>();
        frameRect.anchorMin = mapRect.anchorMin;
        frameRect.anchorMax = mapRect.anchorMax;
        frameRect.pivot = mapRect.pivot;
        frameRect.anchoredPosition = mapRect.anchoredPosition + new Vector2(-framePadding, framePadding);
        frameRect.sizeDelta = mapRect.sizeDelta + Vector2.one * (framePadding * 2f);
        frame.SetSiblingIndex(map.GetSiblingIndex());

        Image frameImage = frame.GetComponent<Image>();
        frameImage.color = new Color(0.015f, 0.05f, 0.1f, 0.82f);
        frameImage.raycastTarget = false;

        Outline neonOutline = frame.GetComponent<Outline>();
        if (neonOutline == null)
            neonOutline = frame.gameObject.AddComponent<Outline>();
        neonOutline.effectColor = new Color(0.05f, 0.92f, 1f, 1f);
        neonOutline.effectDistance = new Vector2(2.5f, 2.5f);
        neonOutline.useGraphicAlpha = false;
    }

    private void AddHudObject(GameObject gameObject)
    {
        if (gameObject != null && !hudCasa.Contains(gameObject))
            hudCasa.Add(gameObject);
    }

    void Update()
    {
        var cam = MinimapSeguir.ObtenerCamaraActiva();
        if (cam == null || minimapCanvas == null || zonaCasa == null) return;

        bool dentroDeCasa = zonaCasa.bounds.Contains(cam.transform.position);
        GameManager gm = GameManager.Instance;
        bool esGato = gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer;
        bool mostrarMinimapa = !esGato && !dentroDeCasa;
        if (minimapCanvas.activeSelf != mostrarMinimapa)
            minimapCanvas.SetActive(mostrarMinimapa);

        foreach (GameObject go in hudCasa)
        {
            if (go != null && go.activeSelf != dentroDeCasa)
                go.SetActive(dentroDeCasa);
        }
    }
}
