using UnityEngine;

public static class CatPositionPersistence
{
    private const string Prefix = "CuatroPatas_CatPosition_";
    private static float lastFlushTime;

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

    public static void Save(string catId, Vector3 position, float yaw)
    {
        if (string.IsNullOrWhiteSpace(catId))
            return;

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
