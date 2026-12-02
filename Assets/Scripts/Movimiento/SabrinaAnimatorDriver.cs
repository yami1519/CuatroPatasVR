using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Conecta en tiempo de ejecución las animaciones (Idle, Walk, Run, Interact, Wave) al personaje Sabrina
    /// sin modificar PuebloVR.unity, y permite alternar 1ª/3ª persona en escritorio con la tecla V.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public sealed class SabrinaAnimatorDriver : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsRunningHash = Animator.StringToHash("IsRunning");
        private static readonly int MoveAnimSpeedHash = Animator.StringToHash("MoveAnimSpeed");
        private static readonly int InteractHash = Animator.StringToHash("Interact");
        private static readonly int WaveHash = Animator.StringToHash("Wave");

        private const float RunSpeedThreshold = 3.2f;
        private const float ThirdPersonDist = 2.6f;
        private const float ThirdPersonPivotHeight = 1.55f;
        private const float ThirdPersonSphereRadius = 0.2f;

        private Animator anim;
        private Transform parentRoot;
        private CharacterController parentCc;
        private PCWalkController pcWalk;
        private MotoController moto;
        private Camera playerCam;
        private readonly List<Renderer> bodyRenderers = new List<Renderer>();
        private readonly List<bool> bodyRendererInitialStates = new List<bool>();
        private bool bodyVisibilityInitialized;
        private bool bodyVisible;

        private float baseLocalYaw;
        private Vector3 firstPersonCamLocalPos = new Vector3(0f, 1.6f, 0f);
        private Vector3 prevParentPos;
        private float smoothedSpeed;
        private bool thirdPersonView;
        private bool thirdPersonPosInitialized;
        private Vector3 thirdPersonCamWorldPos;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachToSabrina();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachToSabrina();

        private static void AttachToSabrina()
        {
            Transform target = FindSabrinaTransform();
            if (target == null) return;
            if (target.GetComponent<SabrinaAnimatorDriver>() == null)
                target.gameObject.AddComponent<SabrinaAnimatorDriver>();
        }

        private static Transform FindSabrinaTransform()
        {
            PCWalkController walk = FindAnyObjectByType<PCWalkController>();
            if (walk != null)
            {
                Transform named = FindNamedChild(walk.transform, "Sabrina");
                if (named != null) return named;

                foreach (Transform tr in walk.GetComponentsInChildren<Transform>(true))
                {
                    if (tr != walk.transform && tr.Find("CharacterArmature") != null)
                        return tr;
                }
            }

            foreach (GameObject go in FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if ((go.name == "Sabrina" || go.name == "Sabrina 1") &&
                    go.transform.Find("CharacterArmature") != null)
                {
                    return go.transform;
                }
            }

            return null;
        }

        private static Transform FindNamedChild(Transform root, string namePrefix)
        {
            foreach (Transform tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr != root && tr.name.StartsWith(namePrefix, System.StringComparison.Ordinal))
                    return tr;
            }
            return null;
        }

        private void Awake()
        {
            baseLocalYaw = transform.localEulerAngles.y;

            anim = GetComponent<Animator>();
            if (anim == null) anim = gameObject.AddComponent<Animator>();

            RuntimeAnimatorController ctrl = Resources.Load<RuntimeAnimatorController>("SabrinaAnimator");
            if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            pcWalk = GetComponentInParent<PCWalkController>();
            parentRoot = pcWalk != null ? pcWalk.transform : transform.parent;
            if (parentRoot != null)
            {
                parentCc = parentRoot.GetComponent<CharacterController>();
                prevParentPos = parentRoot.position;
                playerCam = FindPlayerCamera(parentRoot);
                if (playerCam != null)
                    firstPersonCamLocalPos = playerCam.transform.localPosition;
            }

            moto = FindAnyObjectByType<MotoController>();

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                bodyRenderers.Add(renderer);
                bodyRendererInitialStates.Add(renderer.enabled);
            }
        }

        private static Camera FindPlayerCamera(Transform root)
        {
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
            {
                if (cam != null && cam.transform != root)
                    return cam;
            }
            return Camera.main;
        }

        private void Update()
        {
            if (anim == null || parentRoot == null) return;

            var gm = GameManager.Get();
            bool isCat = gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer;
            bool uiOpen = HouseManager.Instance != null && HouseManager.Instance.IsUIOpen;
            bool riding = moto != null && moto.IsMounted;
            bool xrActive = XRSettings.isDeviceActive;

            var kb = Keyboard.current;
            if (!xrActive && !isCat && !uiOpen && !riding && kb != null && kb.vKey.wasPressedThisFrame)
            {
                thirdPersonView = !thirdPersonView;
                thirdPersonPosInitialized = false;
                if (!thirdPersonView && playerCam != null && playerCam.transform.parent == parentRoot)
                    playerCam.transform.localPosition = firstPersonCamLocalPos;
            }

            if (isCat || riding || xrActive)
            {
                if (thirdPersonView)
                {
                    thirdPersonView = false;
                    thirdPersonPosInitialized = false;
                    if (playerCam != null && playerCam.transform.parent == parentRoot)
                        playerCam.transform.localPosition = firstPersonCamLocalPos;
                }
            }

            // Mantener a Sabrina erguida conservando su orientación local inicial
            transform.localRotation = Quaternion.Euler(0f, baseLocalYaw, 0f);

            if (!riding)
                SetBodyVisible(xrActive || isCat || thirdPersonView);

            float dt = Time.deltaTime;
            float instantSpeed = 0f;
            if (dt > 0.0001f && !isCat && !uiOpen && !riding)
            {
                Vector3 delta = parentRoot.position - prevParentPos;
                delta.y = 0f;
                instantSpeed = delta.magnitude / dt;

                if (parentCc != null && parentCc.enabled)
                {
                    Vector3 ccVel = parentCc.velocity;
                    ccVel.y = 0f;
                    instantSpeed = Mathf.Max(instantSpeed, ccVel.magnitude * 0.5f);
                }
            }
            prevParentPos = parentRoot.position;

            smoothedSpeed = Mathf.Lerp(smoothedSpeed, instantSpeed, 1f - Mathf.Exp(-12f * Mathf.Max(0f, dt)));

            bool moving = smoothedSpeed > 0.15f;
            bool running = smoothedSpeed > RunSpeedThreshold ||
                           (moving && kb != null && kb.leftShiftKey.isPressed && !uiOpen && !isCat && !riding);

            float moveAnimSpeed = running
                ? Mathf.Clamp(smoothedSpeed / 4.5f, 0.8f, 1.5f)
                : Mathf.Clamp(smoothedSpeed / 2.4f, 0.7f, 1.35f);

            anim.SetFloat(SpeedHash, smoothedSpeed);
            anim.SetBool(IsRunningHash, running);
            anim.SetFloat(MoveAnimSpeedHash, moveAnimSpeed);

            if (!isCat && !uiOpen && !riding && kb != null)
            {
                if (kb.eKey.wasPressedThisFrame && HasNearbyInteractable())
                    anim.SetTrigger(InteractHash);

                if (kb.gKey.wasPressedThisFrame)
                    anim.SetTrigger(WaveHash);
            }
        }

        private void LateUpdate()
        {
            if (playerCam == null || parentRoot == null) return;

            var gm = GameManager.Get();
            bool isCat = gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer;
            bool riding = moto != null && moto.IsMounted;
            if (XRSettings.isDeviceActive || isCat || riding) return;

            if (!thirdPersonView)
            {
                if (playerCam.transform.parent == parentRoot)
                    playerCam.transform.localPosition = firstPersonCamLocalPos;
                return;
            }

            Vector3 pivot = parentRoot.position + Vector3.up * ThirdPersonPivotHeight;
            Vector3 backDir = -playerCam.transform.forward;
            if (backDir.sqrMagnitude < 0.001f) backDir = -parentRoot.forward;
            backDir.Normalize();

            float dist = ThirdPersonDist;
            if (Physics.SphereCast(pivot, ThirdPersonSphereRadius, backDir, out RaycastHit hit, ThirdPersonDist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != parentRoot && !hit.transform.IsChildOf(parentRoot))
                    dist = Mathf.Clamp(hit.distance - 0.12f, 0.45f, ThirdPersonDist);
            }

            Vector3 desiredWorldPos = pivot + backDir * dist;
            if (!thirdPersonPosInitialized)
            {
                thirdPersonCamWorldPos = desiredWorldPos;
                thirdPersonPosInitialized = true;
            }
            else
            {
                float blend = 1f - Mathf.Exp(-14f * Time.deltaTime);
                thirdPersonCamWorldPos = Vector3.Lerp(thirdPersonCamWorldPos, desiredWorldPos, blend);
            }

            playerCam.transform.position = thirdPersonCamWorldPos;
        }

        private bool HasNearbyInteractable()
        {
            if (parentRoot == null) return false;
            Vector3 pos = parentRoot.position;
            foreach (Interactable it in Interactable.All)
            {
                if (it == null) continue;
                Vector3 d = it.transform.position - pos;
                d.y = 0f;
                if (d.magnitude <= it.range)
                    return true;
            }
            return false;
        }

        private void SetBodyVisible(bool visible)
        {
            if (bodyVisibilityInitialized && bodyVisible == visible)
                return;

            for (int i = 0; i < bodyRenderers.Count; i++)
            {
                if (bodyRenderers[i] != null)
                    bodyRenderers[i].enabled = visible && bodyRendererInitialStates[i];
            }

            bodyVisible = visible;
            bodyVisibilityInitialized = true;
        }

        private void OnDisable()
        {
            for (int i = 0; i < bodyRenderers.Count; i++)
            {
                if (bodyRenderers[i] != null)
                    bodyRenderers[i].enabled = bodyRendererInitialStates[i];
            }
            bodyVisibilityInitialized = false;
            if (thirdPersonView && playerCam != null && parentRoot != null && playerCam.transform.parent == parentRoot)
                playerCam.transform.localPosition = firstPersonCamLocalPos;
            thirdPersonView = false;
            thirdPersonPosInitialized = false;
        }
    }
}
