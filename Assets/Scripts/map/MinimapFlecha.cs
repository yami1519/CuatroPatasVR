using UnityEngine;

// Va en la flecha del minimapa (hijo del RawImage).
// Hace que la flechita apunte hacia donde mira el jugador.
public class MinimapFlecha : MonoBehaviour
{
    public RectTransform flecha;
    [Tooltip("Tildá esto si la flecha quedó girada al revés")]
    public bool invertir = false;

    void Update()
    {
        var cam = MinimapSeguir.ObtenerCamaraActiva();
        if (cam == null || flecha == null) return;

        float yaw = cam.transform.eulerAngles.y;
        flecha.localEulerAngles = new Vector3(0f, 0f, invertir ? yaw : -yaw);
    }
}
