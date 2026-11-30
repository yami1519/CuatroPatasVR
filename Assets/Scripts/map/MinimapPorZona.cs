using UnityEngine;

// Va en la CamaraMinimapa (siempre activa).
// Oculta el minimapa cuando la cámara activa (humano o gato) está DENTRO de la zona de la casa.
public class MinimapPorZona : MonoBehaviour
{
    [Tooltip("El canvas del minimapa que se oculta adentro de casa")]
    public GameObject minimapCanvas;
    [Tooltip("Un Box Collider (puede ser trigger) que cubre toda la casa")]
    public Collider zonaCasa;

    void Update()
    {
        var cam = Camera.main;
        if (cam == null || minimapCanvas == null || zonaCasa == null) return;

        bool dentroDeCasa = zonaCasa.bounds.Contains(cam.transform.position);
        minimapCanvas.SetActive(!dentroDeCasa);
    }
}
