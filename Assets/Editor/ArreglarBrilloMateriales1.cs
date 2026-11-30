using UnityEngine;
using UnityEditor;

// Herramienta de editor: quita el brillo metálico exagerado de TODOS los materiales.
// Uso: menú superior  CuatroPatas → Herramientas → "Quitar brillo metálico".
public static class ArreglarBrilloMateriales
{
    [MenuItem("Cuatro Patas/Herramientas/Quitar brillo metálico (todos los materiales)")]
    public static void QuitarBrillo()
    {
        int cambiados = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Material"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith("Packages/")) continue; // los de paquetes son de solo lectura

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null) continue;

            bool toco = false;

            if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
            {
                mat.SetFloat("_Metallic", 0f);   // nada de metal (estilo cartoon)
                toco = true;
            }
            if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") > 0.3f)
            {
                mat.SetFloat("_Smoothness", 0.3f); // brillo suave, no espejo
                toco = true;
            }
            if (mat.HasProperty("_Glossiness") && mat.GetFloat("_Glossiness") > 0.3f)
            {
                mat.SetFloat("_Glossiness", 0.3f);
                toco = true;
            }

            if (toco)
            {
                EditorUtility.SetDirty(mat);
                cambiados++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[Brillo] ✅ {cambiados} materiales ajustados: Metallic → 0, Smoothness → máx 0.3.");
    }
}
