using UnityEngine;

public class PatrullaPeaton : MonoBehaviour
{
    public Transform[] puntos;
    public float velocidad = 1.4f;
    public float velocidadGiro = 5f;
    private int indiceActual = 0;

    void Update()
    {
        if (puntos == null || puntos.Length == 0) return;

        Transform objetivo = puntos[indiceActual];
        Vector3 destino = new Vector3(objetivo.position.x, transform.position.y, objetivo.position.z);
        Vector3 direccion = destino - transform.position;

        if (direccion.sqrMagnitude > 0.01f)
        {
            Quaternion rotacionObjetivo = Quaternion.LookRotation(direccion);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotacionObjetivo, velocidadGiro * Time.deltaTime);
        }

        transform.position = Vector3.MoveTowards(transform.position, destino, velocidad * Time.deltaTime);

        if (Vector3.Distance(transform.position, destino) < 0.2f)
        {
            indiceActual = (indiceActual + 1) % puntos.Length;
        }
    }
}