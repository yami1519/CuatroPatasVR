using UnityEngine;
using UnityEngine.InputSystem;
using CuatroPatasVR.Comun;

// Va en el objeto EstatuaGato, junto a un Interactable de tipo Estatua.
// Un solo botón rota entre formas: humano -> gato 1 -> gato 2 -> gato 3 -> humano.
// El sistema existente (CatModeController) hace todo el trabajo de cámaras y control.
public class EstatuaDeGato : MonoBehaviour
{
    [Header("Textos del prompt")]
    public string labelGato = "Cambiar a gato";
    public string labelCambioGato = "Cambiar de gato";
    public string labelHumano = "Volver a humano";
    public float rangoEstatua = 2f;

    [Header("Cuántos gatos se pueden elegir")]
    public int totalGatos = 3;

    Interactable it;
    CatModeController[] gatos;

    void Awake()
    {
        it = GetComponent<Interactable>();
        gatos = FindObjectsByType<CatModeController>(FindObjectsSortMode.None);
    }

    void Update()
    {
        var gm = GameManager.Get();
        if (gm == null || gm.data == null) return;

        bool esGato = gm.data.role == PlayerRole.CatPlayer;

        // El texto del prompt dice qué viene al presionar E
        if (it != null)
        {
            if (!esGato)
                it.label = labelGato;
            else
                it.label = (gm.data.selectedCatIndex + 1 >= totalGatos) ? labelHumano : labelCambioGato;
        }

        // Siendo gato, el interactor del humano está apagado: detectamos la E por nuestra cuenta
        if (!esGato) return;

        Transform gatoJugador = null;
        foreach (var g in gatos)
        {
            if (g != null && g.IsPlayerControlled) { gatoJugador = g.transform; break; }
        }
        if (gatoJugador == null) return;

        bool cerca = Vector3.Distance(transform.position, gatoJugador.position) <= rangoEstatua;

        var hm = HouseManager.Instance;
        if (hm == null || hm.IsUIOpen) return;

        hm.SetPrompt(cerca ? "[E] " + it.label : "");
        var kb = Keyboard.current;
        if (cerca && kb != null && kb.eKey.wasPressedThisFrame)
            CambiarForma();
    }

    // Lo llama HouseManager.Interact() cuando eres humano y presionás E mirando la estatua
    public void CambiarForma()
    {
        var gm = GameManager.Get();
        if (gm == null || gm.data == null) return;

        if (gm.data.role == PlayerRole.CatPlayer)
        {
            int siguiente = gm.data.selectedCatIndex + 1;

            if (siguiente >= totalGatos)
            {
                // Último gato -> volver a humano (aparece donde quedó su cuerpo)
                gm.SetRoleAndCat(PlayerRole.Caregiver, 0);
            }
            else
            {
                // Cambiar de gato SIN moverte: el nuevo gato aparece donde está el actual
                Transform gatoActual = null;
                foreach (var g in gatos)
                {
                    if (g != null && g.IsPlayerControlled) { gatoActual = g.transform; break; }
                }
                if (gatoActual != null)
                {
                    CatModeController.overrideSpawnPosition = gatoActual.position;
                    CatModeController.overrideSpawnYaw = gatoActual.eulerAngles.y;
                }
                gm.SetRoleAndCat(PlayerRole.CatPlayer, siguiente);
            }
        }
        else
        {
            // Humano -> gato 1, apareciendo frente a la estatua, clavado en el piso
            Vector3 pos = transform.position + transform.forward * 1.0f;
            if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f))
                pos = hit.point + Vector3.up * 0.05f;

            CatModeController.overrideSpawnPosition = pos;
            CatModeController.overrideSpawnYaw = transform.eulerAngles.y;
            gm.SetRoleAndCat(PlayerRole.CatPlayer, 0);
        }
    }
}
