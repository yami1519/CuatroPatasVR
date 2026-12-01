using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace CuatroPatasVR.Comun
{
    [RequireComponent(typeof(CharacterController))]
    public class CatModeController : MonoBehaviour
    {
        [Header("Identidad y Spawn")]
        [Tooltip("0 = Gato 1, 1 = Gato 2, 2 = Gato 3")]
        [SerializeField] private int catIndex = 0;
        [SerializeField] private Transform playerSpawnPoint;
        [SerializeField] private Vector3 homeFallbackOffset;

        [Header("Paseo cuando NO eres este gato jugador")]
        [Tooltip("Si está marcado, camina solo cuando no controlas a este gato. Si está desmarcado, se queda quieto.")]
        [SerializeField] private bool roamWhenNotControlled = true;

        [Header("Ojos y Cámara del Gato")]
        [SerializeField] private Transform eyeAnchor;
        [SerializeField] private Camera catEyeCamera;
        [SerializeField] private Camera[] otherCamerasToDisable;

        [Header("Movimiento Jugador (PC)")]
        [SerializeField] private float moveSpeed = 3.2f;
        [SerializeField] private float lookSensitivity = 0.15f;
        [SerializeField] private float minPitch = -75f;
        [SerializeField] private float maxPitch = 75f;
        [SerializeField] private float gravity = -20f;

        [Header("Salto")]
        [Tooltip("Altura del salto del gato (tecla ESPACIO)")]
        [SerializeField] private float jumpHeight = 0.9f;

        [Header("Paseo Automático")]
        [SerializeField] private float roamSpeed = 1.4f;
        [SerializeField] private float roamTurnSpeed = 90f;
        [SerializeField] private float changeDirEvery = 2.5f;
        [SerializeField] private float obstacleCheckDist = 0.8f;
        [SerializeField] private LayerMask obstacleMask = ~0;

        private CharacterController cc;
        private NavMeshAgent navAgent;
        private CatWander catWander;
        private float yaw;
        private float pitch;
        private float verticalVelocity;
        private float roamTimer;
        private Vector3 roamDir;
        private bool wasPlayerActive;
        private bool hitByCar;
        private bool carried;
        private float persistTimer;

        // Si la estatua lo asigna, el gato aparece ahí al transformarse (en vez de ir al spawn)
        public static Vector3? overrideSpawnPosition;
        public static float? overrideSpawnYaw;

        private bool IsThisCatPlayer
        {
            get
            {
                var gm = GameManager.Get();
                return gm != null && gm.data != null &&
                       gm.data.role == PlayerRole.CatPlayer &&
                       gm.data.selectedCatIndex == catIndex;
            }
        }

        public bool IsPlayerControlled => IsThisCatPlayer;
        public bool IsHitByCar => hitByCar;
        public bool IsCarried => carried;
        public int CatIndex => catIndex;

        public void SetCarried(bool value)
        {
            carried = value;
            if (carried)
            {
                if (catWander != null) catWander.enabled = false;
                return;
            }

            ApplyModeState(forceTeleport: false);
        }

        public void MarkHitByCar()
        {
            hitByCar = true;
            if (catWander != null) catWander.enabled = false;
            if (navAgent != null)
            {
                if (navAgent.enabled && navAgent.isOnNavMesh) navAgent.ResetPath();
                navAgent.enabled = false;
            }
        }

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
            navAgent = GetComponent<NavMeshAgent>();
            catWander = GetComponent<CatWander>();
            yaw = transform.eulerAngles.y;
        }

        private void Start()
        {
            persistTimer = 2f;
            ApplyModeState(forceTeleport: true);
            PickNewRoamDirection();
            Invoke(nameof(SyncRoleOnSceneLoad), 0.05f);
        }

        private void SyncRoleOnSceneLoad()
        {
            ApplyModeState(forceTeleport: IsThisCatPlayer);
        }

        private void Update()
        {
            if (carried)
                return;

            var hm = HouseManager.Instance;
            bool uiOpen = hm != null && hm.IsUIOpen;
            var gm = GameManager.Get();
            bool isGameOver = gm != null && gm.data != null && gm.data.IsGameOver;

            if (hitByCar || isGameOver)
            {
                if (IsThisCatPlayer || wasPlayerActive)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                UpdatePositionPersistence();
                return;
            }

            var kb = Keyboard.current;
            if (kb != null && catIndex == 0 && !uiOpen)
            {
                if (kb.digit1Key.wasPressedThisFrame)
                {
                    if (gm != null) gm.SetRoleAndCat(PlayerRole.Caregiver, 0);
                }

                if (kb.digit2Key.wasPressedThisFrame)
                {
                    if (gm != null) gm.SetRoleAndCat(PlayerRole.CatPlayer, 0);
                }
            }

            bool isPlayerNow = IsThisCatPlayer;
            if (isPlayerNow != wasPlayerActive)
            {
                ApplyModeState(forceTeleport: isPlayerNow);
            }

            UpdatePositionPersistence();

            if (isPlayerNow)
            {
                if (uiOpen)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    MoveWithGravity(Vector3.zero);
                }
                else
                {
                    UpdatePlayerControl();
                }
            }
            else if (roamWhenNotControlled)
            {
                if (catWander == null || !catWander.enabled)
                    UpdateRoamAI();
            }
            else
            {
                MoveWithGravity(Vector3.zero);
            }
        }

        private void UpdatePositionPersistence()
        {
            persistTimer -= Time.deltaTime;
            if (persistTimer > 0f)
                return;

            persistTimer = 2f;
            SavePosition();
        }

        private void LateUpdate()
        {
            if (IsThisCatPlayer)
            {
                UpdateEyeCameraTransform();
            }
        }

        private void ApplyModeState(bool forceTeleport)
        {
            bool wasControllingBefore = wasPlayerActive;
            wasPlayerActive = IsThisCatPlayer;
            if (wasControllingBefore)
                SavePosition();

            if (wasPlayerActive)
            {
                if (catWander != null) catWander.enabled = false;
                if (navAgent != null)
                {
                    if (navAgent.enabled && navAgent.isOnNavMesh) navAgent.ResetPath();
                    navAgent.enabled = false;
                }

                if (forceTeleport)
                {
                    Vector3 spawnPos;
                    float spawnYaw;
                    if (overrideSpawnPosition.HasValue)
                    {
                        spawnPos = CatGroundSnap.SnapToGroundOrHome(overrideSpawnPosition.Value, transform);
                        spawnYaw = overrideSpawnYaw ?? transform.eulerAngles.y;
                    }
                    else if (!CatPositionPersistence.TryLoadGrounded(GetPersistenceId(), transform, out spawnPos, out spawnYaw))
                    {
                        spawnPos = CatGroundSnap.SnapToGroundOrHome(GetHomeFallbackPosition(), transform);
                        spawnYaw = playerSpawnPoint != null ? playerSpawnPoint.eulerAngles.y : 0f;
                    }
                    overrideSpawnPosition = null;
                    overrideSpawnYaw = null;

                    cc.enabled = false;
                    transform.SetPositionAndRotation(
                        spawnPos,
                        Quaternion.Euler(0f, spawnYaw, 0f)
                    );
                    cc.enabled = true;
                }

                yaw = transform.eulerAngles.y;
                pitch = 0f;

                if (otherCamerasToDisable != null)
                {
                    foreach (var cam in otherCamerasToDisable)
                    {
                        if (cam != null && cam != catEyeCamera)
                            cam.enabled = false;
                    }
                }

                if (catEyeCamera != null)
                {
                    catEyeCamera.gameObject.SetActive(true);
                    catEyeCamera.enabled = true;
                }

                UpdateEyeCameraTransform();

                if (HouseManager.Instance == null || !HouseManager.Instance.IsUIOpen)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
            else
            {
                if (catEyeCamera != null)
                    catEyeCamera.enabled = false;

                Vector3 safePosition = CatGroundSnap.SnapToGroundOrHome(transform.position, transform);
                bool characterControllerWasEnabled = cc.enabled;
                cc.enabled = false;
                transform.position = safePosition;
                cc.enabled = characterControllerWasEnabled;

                var gm = GameManager.Get();
                bool catPlayerMode = gm != null && gm.data != null && gm.data.role == PlayerRole.CatPlayer;
                if (!catPlayerMode && otherCamerasToDisable != null)
                {
                    foreach (var cam in otherCamerasToDisable)
                    {
                        if (cam != null)
                            cam.enabled = true;
                    }
                }

                if (navAgent != null && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                {
                    transform.position = hit.position;
                    navAgent.enabled = true;
                }

                if (catWander != null)
                {
                    if (wasControllingBefore)
                        catWander.ResumeRoamingFromCurrentPosition();
                    catWander.enabled = roamWhenNotControlled;
                }

                if (wasControllingBefore && !catPlayerMode)
                {
                    bool uiOpen = HouseManager.Instance != null && HouseManager.Instance.IsUIOpen;
                    Cursor.lockState = uiOpen ? CursorLockMode.None : CursorLockMode.Locked;
                    Cursor.visible = uiOpen;
                }
            }
        }

        private void UpdateEyeCameraTransform()
        {
            if (catEyeCamera == null) return;

            Vector3 targetPos = eyeAnchor != null
                ? eyeAnchor.position
                : transform.position + transform.forward * 0.35f + Vector3.up * 0.28f;

            catEyeCamera.transform.position = targetPos;
            catEyeCamera.transform.rotation = hitByCar
                ? transform.rotation * Quaternion.Euler(pitch, 0f, 0f)
                : Quaternion.Euler(pitch, yaw, 0f);
        }

        private void UpdatePlayerControl()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * lookSensitivity;
                pitch = Mathf.Clamp(pitch - delta.y * lookSensitivity, minPitch, maxPitch);
            }

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);

            Vector3 wishDir = (transform.right * x + transform.forward * z);
            if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();

            // Salto con ESPACIO
            if (kb.spaceKey.wasPressedThisFrame && cc.isGrounded)
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

            MoveWithGravity(wishDir * moveSpeed);
        }

        private void UpdateRoamAI()
        {
            roamTimer -= Time.deltaTime;

            Vector3 origin = transform.position + Vector3.up * 0.25f;
            bool blocked = Physics.Raycast(origin, transform.forward, obstacleCheckDist, obstacleMask, QueryTriggerInteraction.Ignore);

            if (blocked || roamTimer <= 0f)
            {
                PickNewRoamDirection();
            }

            Quaternion targetRot = Quaternion.LookRotation(roamDir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, roamTurnSpeed * Time.deltaTime);

            MoveWithGravity(transform.forward * roamSpeed);
        }

        private void PickNewRoamDirection()
        {
            roamTimer = UnityEngine.Random.Range(changeDirEvery * 0.7f, changeDirEvery * 1.4f);
            float angle = UnityEngine.Random.Range(0f, 360f);
            roamDir = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), 0f, Mathf.Sin(angle * Mathf.Deg2Rad)).normalized;
        }

        private void MoveWithGravity(Vector3 horizontalVelocity)
        {
            if (cc.isGrounded && verticalVelocity < 0f)
                verticalVelocity = -2f;
            else
                verticalVelocity += gravity * Time.deltaTime;

            Vector3 motion = new Vector3(horizontalVelocity.x, verticalVelocity, horizontalVelocity.z) * Time.deltaTime;
            cc.Move(motion);
        }

        private void OnDisable()
        {
            SavePosition();
            if (wasPlayerActive)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private string GetPersistenceId() => $"cat_{catIndex}";

        private Vector3 GetHomeFallbackPosition()
        {
            Transform home = GameObject.Find("Casa")?.transform;
            if (home == null)
                return playerSpawnPoint != null ? playerSpawnPoint.position : transform.position;

            Vector3 offset = homeFallbackOffset;
            if (offset == Vector3.zero)
                offset = new Vector3((catIndex - 1) * 1.25f, 0.1f, 0.5f);
            return home.TransformPoint(offset);
        }

        private void SavePosition()
        {
            if (!hitByCar && !carried)
                CatPositionPersistence.Save(GetPersistenceId(), transform.position, transform.eulerAngles.y, transform);
        }

        private void OnApplicationQuit()
        {
            SavePosition();
            CatPositionPersistence.Flush();
        }
    }
}