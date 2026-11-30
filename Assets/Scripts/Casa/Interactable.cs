using System.Collections.Generic;
using UnityEngine;

public enum InteractionType { Alimentar, DarAgua, LimpiarArena, Acariciar, Tienda, SalirACorrer, Dormir, Puerta, Vehiculo, Estatua }
// Poner en cualquier objeto de la casa con el que el dueño pueda interactuar (plato, arenero, gato, puerta...).
public class Interactable : MonoBehaviour
{
    public InteractionType type;
    public string label = "Interactuar";
    public float range = 2f;

    [Header("Efecto al acariciar")]
    public ParticleSystem corazonesParticle;

    public static readonly List<Interactable> All = new List<Interactable>();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public void ActivarInteraccion()
    {
        if (type == InteractionType.Acariciar && corazonesParticle != null)
        {
            if (!corazonesParticle.gameObject.activeInHierarchy)
            {
                corazonesParticle.gameObject.SetActive(true);
            }

            corazonesParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            corazonesParticle.Play();
        }
    }
}