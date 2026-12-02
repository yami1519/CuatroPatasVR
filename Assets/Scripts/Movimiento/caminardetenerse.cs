using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CuatroPatasVR.Comun
{
    public class SabrinaWalkAndHeadLook : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private Animator animator;
        [SerializeField] private CharacterController controller;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Transform headBone;

        [Header("Cámara (Ratón)")]
        [SerializeField] private float lookSensitivity = 0.15f;
        [SerializeField] private float minPitch = -85f;
        [SerializeField] private float maxPitch = 85f;
        [SerializeField] private bool lockCursorOnStart = true;

        [Header("Movimiento")]
        [SerializeField] private float moveSpeed = 3.5f;
        [SerializeField] private float runMultiplier = 2.0f;
        [SerializeField] private float bodyTurnSpeed = 10f;
        [SerializeField] private float gravity = -20f;

        [Header("Límites de Cabeza")]
        [SerializeField] private float maxHeadYaw = 65f;
        [SerializeField] private float maxHeadPitch = 40f;
        [SerializeField] private float headTurnSpeed = 12f;

        [Header("Interacción con clic")]
        [SerializeField] private float interactDistance = 6f;

        private float camYaw;
        private float camPitch;
        private float verticalVelocity;
        private Quaternion baseHeadLocalRotation;
        private Quaternion currentHeadOffset = Quaternion.identity;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();

            if (cameraTransform == null)
            {
                foreach (var cam in GetComponentsInChildren<Camera>(true))
                {
                    if (cam.transform != transform)
                    {
                        cameraTransform = cam.transform;
                        break;
                    }
                }
            }

            if (cameraTransform == null && Camera.main != null && Camera.main.transform != transform)
                cameraTransform = Camera.main.transform;

            if (headBone != null)
                baseHeadLocalRotation = headBone.localRotation;
        }

        private void Start()
        {
            // Asegura que el cuerpo padre nunca quede inclinado en X o Z
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            if (cameraTransform != null && cameraTransform != transform)
            {
                camYaw = cameraTransform.eulerAngles.y;
                float rawPitch = cameraTransform.localEulerAngles.x;
                if (rawPitch > 180f) rawPitch -= 360f;
                camPitch = Mathf.Clamp(rawPitch, minPitch, maxPitch);
            }
            else
            {
                camYaw = transform.eulerAngles.y;
                camPitch = 0f;
            }

            if (lockCursorOnStart)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        // Mantiene compatibilidad con el sistema de moto al desmontar
        public void SyncYaw()
        {
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            camYaw = transform.eulerAngles.y;
            currentHeadOffset = Quaternion.identity;
        }

        private void Update()
        {
            var gm = GameManager.Instance;
            if (gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer)
            {
                SetAnimatorSpeed(0f);
                return;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            // Si estamos subidos en la moto y el CharacterController está apagado, no mover ni pedir Move()
            if (controller == null || !controller.enabled || !controller.gameObject.activeInHierarchy)
            {
                SetAnimatorSpeed(0f);
                return;
            }

            var hm = HouseManager.Instance;
            if (hm != null && hm.IsUIOpen)
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                SetAnimatorSpeed(0f);
                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ApplyGravityOnly(kb);
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                ApplyGravityOnly(kb);
                return;
            }

            // 1. Girar SOLO la cámara con el ratón (sin inclinar el cuerpo padre)
            if (mouse != null && cameraTransform != null && cameraTransform != transform)
            {
                Vector2 delta = mouse.delta.ReadValue();
                camYaw += delta.x * lookSensitivity;
                camPitch = Mathf.Clamp(camPitch - delta.y * lookSensitivity, minPitch, maxPitch);
                cameraTransform.rotation = Quaternion.Euler(camPitch, camYaw, 0f);
            }

            // 2. Interacción con clic izquierdo (igual que PCWalkController)
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                TryPressButton();
            }

            // 3. Leer movimiento WASD relativo a la cámara en el plano horizontal
            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);

            Vector3 camForward = (cameraTransform != null && cameraTransform != transform) ? cameraTransform.forward : transform.forward;
            Vector3 camRight = (cameraTransform != null && cameraTransform != transform) ? cameraTransform.right : transform.right;
            camForward.y = 0f;
            camRight.y = 0f;
            if (camForward.sqrMagnitude > 0.0001f) camForward.Normalize();
            if (camRight.sqrMagnitude > 0.0001f) camRight.Normalize();

            Vector3 moveDir = camForward * z + camRight * x;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            bool isMoving = moveDir.sqrMagnitude > 0.01f;

            // 4. Rotar el cuerpo SOLO en el eje Y y SOLO cuando caminas
            if (isMoving)
            {
                Quaternion targetBodyRot = Quaternion.LookRotation(moveDir, Vector3.up);
                Quaternion currentFlatRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                transform.rotation = Quaternion.Slerp(currentFlatRot, targetBodyRot, bodyTurnSpeed * Time.deltaTime);
            }
            else
            {
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }

            // 5. Gravedad y desplazamiento
            float currentSpeed = moveSpeed * (kb.leftShiftKey.isPressed ? runMultiplier : 1f);
            UpdateVerticalVelocity();

            Vector3 motion = (moveDir * currentSpeed + Vector3.up * verticalVelocity) * Time.deltaTime;
            controller.Move(motion);

            // 6. Actualizar animación (0 quieta, > 0 caminando/corriendo)
            SetAnimatorSpeed(isMoving ? currentSpeed : 0f);
        }

        private void ApplyGravityOnly(Keyboard kb)
        {
            UpdateVerticalVelocity();
            controller.Move(new Vector3(0f, verticalVelocity, 0f) * Time.deltaTime);

            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            bool hasInput = (x * x + z * z) > 0.01f;
            SetAnimatorSpeed(hasInput ? moveSpeed : 0f);
        }

        private void UpdateVerticalVelocity()
        {
            if (controller.isGrounded && verticalVelocity < 0f)
                verticalVelocity = -2f;
            else
                verticalVelocity += gravity * Time.deltaTime;
        }

        private void SetAnimatorSpeed(float value)
        {
            if (animator != null)
                animator.SetFloat("Speed", value);
        }

        private void TryPressButton()
        {
            Transform origin = (cameraTransform != null && cameraTransform != transform) ? cameraTransform : transform;
            Ray ray = new Ray(origin.position, origin.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, interactDistance)) return;

            XRSimpleInteractable interactable = hit.collider.GetComponentInParent<XRSimpleInteractable>();
            if (interactable != null)
            {
                interactable.selectEntered?.Invoke(new SelectEnterEventArgs());
                Debug.Log("PRUEBA_PC: boton presionado " + interactable.name);
            }
        }

        private void LateUpdate()
        {
            if (headBone == null || cameraTransform == null || cameraTransform == transform) return;
            var gm = GameManager.Instance;
            if (gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer) return;
            if (controller == null || !controller.enabled || !controller.gameObject.activeInHierarchy) return;

            Vector3 localLookDir = transform.InverseTransformDirection(cameraTransform.forward);
            float yaw = Mathf.Clamp(Mathf.Atan2(localLookDir.x, localLookDir.z) * Mathf.Rad2Deg, -maxHeadYaw, maxHeadYaw);
            float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localLookDir.y, -1f, 1f)) * Mathf.Rad2Deg, -maxHeadPitch, maxHeadPitch);

            Quaternion targetOffset = Quaternion.Euler(pitch, yaw, 0f);
            currentHeadOffset = Quaternion.Slerp(currentHeadOffset, targetOffset, headTurnSpeed * Time.deltaTime);
            headBone.localRotation = baseHeadLocalRotation * currentHeadOffset;
        }

        private void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}