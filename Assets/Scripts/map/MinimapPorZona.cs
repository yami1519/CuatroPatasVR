using System;
using System.Collections.Generic;
using UnityEngine;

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
