using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Reflection;

public static class SetupTienda
{
    [MenuItem("Tools/Cuatro Patas/Arreglar Tienda (1 clic)")]
    public static void ArreglarTienda()
    {
        // 1) Escritorio
        GameObject escritorio = GameObject.Find("Escritorio_Tienda");
        if (escritorio == null) { Debug.LogError("No encuentro Escritorio_Tienda"); return; }

        var interactable = escritorio.GetComponent<Interactable>();
        if (interactable == null) interactable = escritorio.AddComponent<Interactable>();

        // configurar tipo/label/range aunque sean privados [SerializeField]
        var so = new SerializedObject(interactable);
        var tipoProp = so.FindProperty("tipo");
        if (tipoProp != null)
        {
            var enumType = campoTipo(interactable);
            if (enumType != null)
            {
                var names = System.Enum.GetNames(enumType);
                for (int i = 0; i < names.Length; i++)
                    if (names[i] == "Tienda") { tipoProp.enumValueIndex = i; break; }
            }
        }
        SetProp(so, "label", "Tienda");
        SetProp(so, "range", 2.5f);
        so.ApplyModifiedProperties();

        // 2) Controller
        var tc = escritorio.GetComponent<TiendaController>();
        if (tc == null) tc = escritorio.AddComponent<TiendaController>();

        var player = GameObject.Find("MODO PRUEBA PC (WASD + raton)");
        if (player != null) tc.player = player.transform;
        tc.interactable = interactable;
        var malla = GameObject.Find("Malla_Terraza");
        if (malla != null) tc.mallaTerraza = malla;

        // 3) Panel
        var uiCasa = GameObject.Find("UI_Casa");
        Transform panelT = uiCasa != null ? uiCasa.transform.Find("PanelTienda") : null;
        GameObject panel = panelT != null ? panelT.gameObject : null;
        if (panel == null)
        {
            panel = new GameObject("PanelTienda", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(uiCasa != null ? uiCasa.transform : GameObject.Find("Canvas")?.transform, false);
            var img = panel.GetComponent<Image>();
            img.color = new Color(0.1f, 0.1f, 0.15f, 0.95f);
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f); rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(420, 460);
        }
        tc.panel = panel;

        // 4) Contenido del panel
        tc.textoMonedas = CrearTexto(panel.transform, "TextoMonedas", new Vector2(0, 190), "Monedas: 0", 24);
        tc.botonComida = CrearBoton(panel.transform, "BotonComida", new Vector2(0, 110), "Comida +2  (15)");
        tc.botonChatarra = CrearBoton(panel.transform, "BotonChatarra", new Vector2(0, 40), "Chatarra  (10)");
        tc.botonMallaTerraza = CrearBoton(panel.transform, "BotonMalla", new Vector2(0, -30), "Malla terraza  (50)");
        tc.botonCerrar = CrearBoton(panel.transform, "BotonCerrar", new Vector2(0, -120), "Cerrar  (X)");

        // 5) OnClicks
        tc.botonComida.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(tc.botonComida.onClick, tc.ComprarComida);
        tc.botonChatarra.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(tc.botonChatarra.onClick, tc.ComprarChatarra);
        tc.botonMallaTerraza.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(tc.botonMallaTerraza.onClick, tc.ComprarMallaTerraza);
        tc.botonCerrar.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(tc.botonCerrar.onClick, tc.Cerrar);

        // 6) Panel apagado al inicio
        panel.SetActive(false);
        EditorUtility.SetDirty(escritorio);
        EditorUtility.SetDirty(panel);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

        Debug.Log("✅ Tienda lista: acércate al escritorio, E abre, X cierra.");
    }

    static System.Type campoTipo(object obj)
    {
        foreach (var f in obj.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance))
            if (f.FieldType.IsEnum && f.Name.ToLower().Contains("tipo"))
                return f.FieldType;
        return null;
    }

    static void SetProp(SerializedObject so, string name, object valor)
    {
        var p = so.FindProperty(name);
        if (p == null) return;
        if (p.propertyType == SerializedPropertyType.String) p.stringValue = (string)valor;
        else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = (float)valor;
    }

    static Text CrearTexto(Transform padre, string nombre, Vector2 pos, string contenido, int size)
    {
        var viejo = padre.Find(nombre);
        if (viejo != null) Object.DestroyImmediate(viejo.gameObject);
        var go = new GameObject(nombre, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(padre, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(400, 50);
        var t = go.GetComponent<Text>();
        t.text = contenido;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return t;
    }

    static Button CrearBoton(Transform padre, string nombre, Vector2 pos, string texto)
    {
        var viejo = padre.Find(nombre);
        if (viejo != null) Object.DestroyImmediate(viejo.gameObject);
        var go = new GameObject(nombre, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(padre, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(340, 56);

        var img = go.GetComponent<Image>();
        img.color = new Color(0.25f, 0.55f, 0.9f);

        var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        tgo.transform.SetParent(go.transform, false);
        var trt = (RectTransform)tgo.transform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
        var t = tgo.GetComponent<Text>();
        t.text = texto;
        t.fontSize = 20;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        return go.GetComponent<Button>();
    }
}