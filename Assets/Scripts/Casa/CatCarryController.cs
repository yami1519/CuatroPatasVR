using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using CuatroPatasVR.Comun;

public sealed class CatCarryController : MonoBehaviour
{
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Vector3 carryOffset = new Vector3(0.35f, -0.25f, 0.7f);
    [SerializeField] private float carryMoodPerSecond = 2f;

    private Transform carryAnchor;
    private Transform carriedCat;
    private CatWander carriedWander;
    private CatModeController carriedMode;
    private NavMeshAgent carriedAgent;
    private bool agentWasEnabled;
    private Rigidbody carriedBody;
    private bool bodyWasKinematic;
    private readonly List<Collider> carriedColliders = new List<Collider>();
    private readonly List<bool> colliderStates = new List<bool>();

    private void Awake()
    {
        if (cameraTransform == null)
        {
            Camera main = Camera.main;
            if (main != null) cameraTransform = main.transform;
        }

        if (cameraTransform == null)
            return;

        var anchor = new GameObject("CatCarryAnchor");
        carryAnchor = anchor.transform;
        carryAnchor.SetParent(cameraTransform, false);
        carryAnchor.localPosition = carryOffset;
        carryAnchor.localRotation = Quaternion.identity;
    }

    private void Update()
    {
        var gm = GameManager.Get();
        bool caregiver = gm != null && gm.data != null && gm.data.role == PlayerRole.Caregiver;
        if (!caregiver)
        {
            if (carriedCat != null) ReleaseCat();
            return;
        }

        MotoController moto = FindAnyObjectByType<MotoController>();
        if (moto != null && moto.IsMounted)
            return;

        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.fKey.wasPressedThisFrame)
        {
            if (carriedCat != null)
                ReleaseCat();
            else
                TryCarryNearbyCat();
        }

        if (carriedCat != null && HouseManager.Instance != null)
            HouseManager.Instance.RaiseMood(carryMoodPerSecond * Time.deltaTime);
    }

    private void TryCarryNearbyCat()
    {
        if (carryAnchor == null)
        {
            Debug.LogError("CatCarryController cannot carry cats because no player camera is assigned.", this);
            return;
        }

        Interactable nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (Interactable interactable in Interactable.All)
        {
            if (interactable == null || interactable.type != InteractionType.Acariciar)
                continue;

            Transform root = interactable.transform;
            if (root.GetComponent<CatWander>() == null && root.GetComponent<CatModeController>() == null)
                continue;

            float distance = Vector3.Distance(transform.position, root.position);
            if (distance <= interactable.range && distance < nearestDistance)
            {
                nearest = interactable;
                nearestDistance = distance;
            }
        }

        if (nearest == null)
            return;

        carriedCat = nearest.transform;
        carriedWander = carriedCat.GetComponent<CatWander>();
        carriedMode = carriedCat.GetComponent<CatModeController>();
        carriedAgent = carriedCat.GetComponent<NavMeshAgent>();
        carriedBody = carriedCat.GetComponent<Rigidbody>();

        if (carriedWander != null)
            carriedWander.enabled = false;
        if (carriedAgent != null)
        {
            agentWasEnabled = carriedAgent.enabled;
            if (carriedAgent.enabled && carriedAgent.isOnNavMesh)
                carriedAgent.ResetPath();
            carriedAgent.enabled = false;
        }
        if (carriedMode != null)
            carriedMode.SetCarried(true);

        carriedColliders.Clear();
        colliderStates.Clear();
        foreach (Collider catCollider in carriedCat.GetComponentsInChildren<Collider>(true))
        {
            carriedColliders.Add(catCollider);
            colliderStates.Add(catCollider.enabled);
            catCollider.enabled = false;
        }

        if (carriedBody != null)
        {
            bodyWasKinematic = carriedBody.isKinematic;
            carriedBody.isKinematic = true;
        }

        carriedCat.SetParent(carryAnchor, false);
        carriedCat.localPosition = Vector3.zero;
        carriedCat.localRotation = Quaternion.identity;
        HouseManager.Instance?.Notify("Gato cargado · F para soltarlo");
    }

    private void ReleaseCat()
    {
        Transform cat = carriedCat;
        if (cat == null)
            return;

        cat.SetParent(null, true);
        Vector3 releasePosition = transform.position + transform.forward * 0.85f;
        if (Physics.Raycast(releasePosition + Vector3.up, Vector3.down, out RaycastHit ground, 3f, ~0, QueryTriggerInteraction.Ignore))
            releasePosition.y = ground.point.y;
        cat.position = releasePosition;

        for (int i = 0; i < carriedColliders.Count; i++)
        {
            if (carriedColliders[i] != null)
                carriedColliders[i].enabled = colliderStates[i];
        }
        if (carriedBody != null)
            carriedBody.isKinematic = bodyWasKinematic;

        if (carriedMode != null)
            carriedMode.SetCarried(false);
        else if (carriedWander != null)
            carriedWander.enabled = true;

        if (carriedAgent != null && agentWasEnabled &&
            NavMesh.SamplePosition(cat.position, out NavMeshHit navHit, 2f, NavMesh.AllAreas))
        {
            carriedAgent.enabled = true;
            carriedAgent.Warp(navHit.position);
        }

        carriedCat = null;
        carriedWander = null;
        carriedMode = null;
        carriedAgent = null;
        carriedBody = null;
        carriedColliders.Clear();
        colliderStates.Clear();
        GameManager.Get()?.Save();
        HouseManager.Instance?.Notify("Gato soltado.");
    }

    private void OnDisable()
    {
        if (carriedCat != null)
            ReleaseCat();
    }
}
