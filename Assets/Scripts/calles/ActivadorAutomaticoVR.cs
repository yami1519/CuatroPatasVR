using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Detecta automáticamente si hay un visor XR conectado para activar XR Origin (VR)
    /// y XR Interaction Manager sin tocar la configuración por defecto de PC.
    /// </summary>
    public sealed class ActivadorAutomaticoVR : MonoBehaviour
    {
        private float scanElapsed;
        private float nextCheckTimer;
        private bool applied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachIfGameplayScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            AttachIfGameplayScene(scene);
        }

        private static void AttachIfGameplayScene(Scene scene)
        {
            if (!scene.IsValid())
                return;

            if (string.Equals(scene.name, "Menu", StringComparison.OrdinalIgnoreCase))
                return;

            bool isGameplay =
                scene.name.IndexOf("Pueblo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                FindAnyObjectByType<PCWalkController>() != null ||
                FindAnyObjectByType<HouseManager>() != null ||
                FindAnyObjectByType<CicloDiaNoche>() != null;

            if (!isGameplay)
                return;

            if (FindAnyObjectByType<ActivadorAutomaticoVR>() != null)
                return;

            var go = new GameObject("ActivadorAutomaticoVR");
            go.AddComponent<ActivadorAutomaticoVR>();
        }

        private void Start()
        {
            TryActivateXR();
        }

        private void Update()
        {
            if (applied || scanElapsed >= 2.0f)
                return;

            scanElapsed += Time.unscaledDeltaTime;
            nextCheckTimer -= Time.unscaledDeltaTime;
            if (nextCheckTimer <= 0f)
            {
                nextCheckTimer = 0.25f;
                TryActivateXR();
            }
        }

        private void TryActivateXR()
        {
            if (!XRSettings.isDeviceActive)
                return;

            GameObject xrManager = null;
            GameObject xrOrigin = null;
            GameObject pcRig = null;

            foreach (Transform tf in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tf == null) continue;
                if (string.Equals(tf.name, "XR Interaction Manager", StringComparison.OrdinalIgnoreCase))
                    xrManager = tf.gameObject;
                else if (string.Equals(tf.name, "XR Origin (VR)", StringComparison.OrdinalIgnoreCase))
                    xrOrigin = tf.gameObject;
                else if (tf.name.StartsWith("MODO PRUEBA PC", StringComparison.OrdinalIgnoreCase))
                    pcRig = tf.gameObject;
            }

            if (pcRig == null)
            {
                var walk = FindAnyObjectByType<PCWalkController>();
                if (walk != null)
                    pcRig = walk.gameObject;
            }

            if (xrManager != null && !xrManager.activeSelf)
                xrManager.SetActive(true);

            if (xrOrigin != null)
            {
                if (!xrOrigin.activeSelf)
                    xrOrigin.SetActive(true);

                if (pcRig != null && pcRig.activeSelf)
                    pcRig.SetActive(false);

                foreach (Camera cam in xrOrigin.GetComponentsInChildren<Camera>(true))
                {
                    if (cam == null) continue;
                    UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
                    if (camData != null)
                        camData.renderPostProcessing = true;
                }

                applied = true;
            }
        }
    }
}
