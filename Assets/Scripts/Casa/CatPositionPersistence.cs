using System.Collections.Generic;
using UnityEngine;

public static class CatPositionPersistence
{
    private const string Prefix = "CuatroPatas_CatPosition_";
    private static float lastFlushTime;
    private static readonly HashSet<string> warnedUnsafeSaves = new HashSet<string>();

    public static bool TryLoad(string catId, out Vector3 position, out float yaw)
    {
        string key = Prefix + catId;
        if (string.IsNullOrWhiteSpace(catId) || !PlayerPrefs.HasKey(key + "_x"))
        {
            position = default;
            yaw = 0f;
            return false;
        }

        position = new Vector3(
            PlayerPrefs.GetFloat(key + "_x"),
            PlayerPrefs.GetFloat(key + "_y"),
            PlayerPrefs.GetFloat(key + "_z"));
        yaw = PlayerPrefs.GetFloat(key + "_yaw");
        return true;
    }

    public static bool TryLoadGrounded(string catId, Transform actor, out Vector3 position, out float yaw)
    {
        if (!TryLoad(catId, out Vector3 savedPosition, out yaw))
        {
            position = default;
            return false;
        }

        if (!CatGroundSnap.TrySnapToGround(savedPosition, actor, out Vector3 groundedPosition, out float groundY))
        {
            Debug.LogWarning($"Ignoring unsafe saved position for {catId}; no nearby ground collider was found at {savedPosition}.", actor);
            position = default;
            yaw = 0f;
            return false;
        }

        if (savedPosition.y + CatGroundSnap.GetGroundContactOffset(actor) < groundY - 0.005f)
        {
            Debug.LogWarning($"Ignoring below-ground saved position for {catId}: {savedPosition}.", actor);
            position = default;
            yaw = 0f;
            return false;
        }

        position = groundedPosition;
        return true;
    }

    public static void Save(string catId, Vector3 position, float yaw, Transform actor = null)
    {
        if (string.IsNullOrWhiteSpace(catId))
            return;

        if (actor != null)
        {
            if (!CatGroundSnap.TrySnapToGround(position, actor, out Vector3 groundedPosition, out _))
            {
                if (actor.gameObject.activeInHierarchy && warnedUnsafeSaves.Add(catId))
                    Debug.LogWarning($"Skipping unsafe position save for {catId}; no ground collider was found.", actor);
                return;
            }

            position = groundedPosition;
            warnedUnsafeSaves.Remove(catId);
        }

        string key = Prefix + catId;
        PlayerPrefs.SetFloat(key + "_x", position.x);
        PlayerPrefs.SetFloat(key + "_y", position.y);
        PlayerPrefs.SetFloat(key + "_z", position.z);
        PlayerPrefs.SetFloat(key + "_yaw", yaw);

        if (Time.unscaledTime - lastFlushTime >= 8f)
            Flush();
    }

    public static void Flush()
    {
        PlayerPrefs.Save();
        lastFlushTime = Time.unscaledTime;
    }
}
