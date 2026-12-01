using System;
using UnityEngine;

// Pegar en la CamaraMinimapa. Sigue en XZ a la cámara activa
// (la del humano, moto en 3ª persona o gato, la que esté encendida).
public class MinimapSeguir : MonoBehaviour
{
    [Tooltip("A qué altura vuela la cámara del minimapa")]
    public float altura = 60f;
    [Tooltip("Suavizado del seguimiento (5 = suave)")]
    public float suavizado = 5f;

    private static Camera[] camBuffer = new Camera[8];

    public static Camera ObtenerCamaraActiva()
    {
        var main = Camera.main;
        if (main != null && main.isActiveAndEnabled && main.targetTexture == null)
            return main;

        int count = Camera.allCamerasCount;
        if (count > camBuffer.Length)
            camBuffer = new Camera[Mathf.NextPowerOfTwo(count)];

        int filled = Camera.GetAllCameras(camBuffer);
        Camera best = null;
        float bestDepth = float.NegativeInfinity;

        for (int i = 0; i < filled; i++)
        {
            Camera cam = camBuffer[i];
            if (cam == null || !cam.isActiveAndEnabled || cam.targetTexture != null)
                continue;
            if (cam.name.IndexOf("Minimap", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            if (cam.depth >= bestDepth)
            {
                bestDepth = cam.depth;
                best = cam;
            }
        }

        return best;
    }

    void LateUpdate()
    {
        var cam = ObtenerCamaraActiva();
        if (cam == null) return;

        Vector3 destino = new Vector3(cam.transform.position.x, altura, cam.transform.position.z);
        transform.position = Vector3.Lerp(transform.position, destino, suavizado * Time.deltaTime);
        transform.rotation = Quaternion.Euler(90f, 0f, 0f); // siempre mirando al piso
    }
}
