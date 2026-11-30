using UnityEngine;

// Pegar en la CamaraMinimapa. Sigue en XZ a la cámara activa
// (la del humano o la del gato, la que esté encendida).
public class MinimapSeguir : MonoBehaviour
{
    [Tooltip("A qué altura vuela la cámara del minimapa")]
    public float altura = 60f;
    [Tooltip("Suavizado del seguimiento (5 = suave)")]
    public float suavizado = 5f;

    void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null) return;

        Vector3 destino = new Vector3(cam.transform.position.x, altura, cam.transform.position.z);
        transform.position = Vector3.Lerp(transform.position, destino, suavizado * Time.deltaTime);
        transform.rotation = Quaternion.Euler(90f, 0f, 0f); // siempre mirando al piso
    }
}
