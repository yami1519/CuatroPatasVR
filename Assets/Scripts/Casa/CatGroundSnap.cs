using System;
using System.Linq;
using UnityEngine;
using CuatroPatasVR.Comun;

public static class CatGroundSnap
{
    const float RayStartHeight = 20f;
    const float RayDistance = 100f;
    const float GroundClearance = 0.1f;
    const float MaxGroundAboveCandidate = 0.5f;
    const float MaxGroundBelowCandidate = 2f;
    public static bool TrySnapToGround(Vector3 candidate, Transform actor, out Vector3 snapped, out float groundY)
    {
        snapped = default;
        groundY = default;

        RaycastHit[] hits = Physics.RaycastAll(
            candidate + Vector3.up * RayStartHeight,
            Vector3.down,
            RayDistance,
            ~0,
            QueryTriggerInteraction.Ignore);

        bool foundGround = false;
        bool bestIsFloor = false;
        foreach (RaycastHit hit in hits)
        {
            if (!IsGroundCollider(hit, actor) ||
                hit.point.y > candidate.y + MaxGroundAboveCandidate ||
                hit.point.y < candidate.y - MaxGroundBelowCandidate)
                continue;

            bool isFloor = IsFloorCollider(hit.collider);
            if (!foundGround || (isFloor && !bestIsFloor) || (isFloor == bestIsFloor && hit.point.y > groundY))
            {
                groundY = hit.point.y;
                bestIsFloor = isFloor;
                foundGround = true;
            }
        }

        if (!foundGround)
            return false;

        snapped = new Vector3(
            candidate.x,
            groundY + GroundClearance - GetGroundContactOffset(actor),
            candidate.z);
        return true;
    }

    public static Vector3 SnapToGroundOrHome(Vector3 candidate, Transform actor)
    {
        if (TrySnapToGround(candidate, actor, out Vector3 snapped, out _))
            return snapped;

        GameObject home = GameObject.Find("Casa");
        if (home != null)
        {
            Vector3 homeCenter = GetHomeGroundCenter(home.transform, out bool hasFloorBounds, out float floorY);
            if (TrySnapToGround(homeCenter, actor, out snapped, out _))
                return snapped;

            if (hasFloorBounds)
            {
                return new Vector3(
                    homeCenter.x,
                    floorY + GroundClearance - GetGroundContactOffset(actor),
                    homeCenter.z);
            }

            if (TrySnapToGround(home.transform.position, actor, out snapped, out _))
                return snapped;

            Debug.LogWarning($"No ground collider found for {GetActorName(actor)}; placing it at Casa's center height.");
            return new Vector3(
                home.transform.position.x,
                Mathf.Max(home.transform.position.y + GetGroundContactOffset(actor), GroundClearance) -
                GetGroundContactOffset(actor),
                home.transform.position.z);
        }

        Debug.LogWarning($"No ground collider or Casa found for {GetActorName(actor)}; clamping its contact point above world Y=0.");
        float contactOffset = GetGroundContactOffset(actor);
        return new Vector3(candidate.x, Mathf.Max(candidate.y + contactOffset, GroundClearance) - contactOffset, candidate.z);
    }

    public static float GetGroundContactOffset(Transform actor)
    {
        if (actor == null)
            return 0f;

        CharacterController controller = actor.GetComponent<CharacterController>();
        if (controller != null)
        {
            float scaleY = actor.lossyScale.y;
            return (controller.center.y - controller.height * 0.5f) * scaleY;
        }

        Renderer[] renderers = actor.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return 0f;

        float lowestPoint = renderers.Min(renderer => renderer.bounds.min.y);
        return lowestPoint - actor.position.y;
    }

    static bool IsGroundCollider(RaycastHit hit, Transform actor)
    {
        Collider collider = hit.collider;
        if (collider == null || !collider.enabled || hit.normal.y < 0.5f)
            return false;

        Transform hitTransform = collider.transform;
        if (actor != null && (hitTransform == actor || hitTransform.IsChildOf(actor)))
            return false;
        if (collider.name.StartsWith("Techo", StringComparison.OrdinalIgnoreCase) ||
            collider.name.Contains("ceiling", StringComparison.OrdinalIgnoreCase) ||
            collider.name.Contains("roof", StringComparison.OrdinalIgnoreCase))
            return false;
        if (collider.GetComponentInParent<CatModeController>() != null ||
            collider.GetComponentInParent<CatWander>() != null ||
            collider.GetComponentInParent<CharacterController>() != null ||
            collider.GetComponentInParent<Interactable>() != null)
            return false;
        if (collider.attachedRigidbody != null && !collider.attachedRigidbody.isKinematic)
            return false;

        return true;
    }

    static bool IsFloorCollider(Collider collider) =>
        collider != null && collider.name.StartsWith("Piso", StringComparison.OrdinalIgnoreCase);

    static Vector3 GetHomeGroundCenter(Transform home, out bool hasFloorBounds, out float floorY)
    {
        Collider[] floors = home.GetComponentsInChildren<Collider>(true)
            .Where(collider => collider != null && collider.enabled &&
                               collider.name.StartsWith("Piso", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (floors.Length > 0)
        {
            Bounds bounds = floors[0].bounds;
            floorY = bounds.max.y;
            foreach (Collider floor in floors.Skip(1))
            {
                bounds.Encapsulate(floor.bounds);
                floorY = Mathf.Max(floorY, floor.bounds.max.y);
            }

            hasFloorBounds = true;
            return new Vector3(bounds.center.x, floorY, bounds.center.z);
        }

        hasFloorBounds = false;
        floorY = home.position.y;
        return home.position;
    }

    static string GetActorName(Transform actor) => actor != null ? actor.name : "cat";
}
