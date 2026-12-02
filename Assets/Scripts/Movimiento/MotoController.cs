using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using CuatroPatasVR.Comun;

[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
[DisallowMultipleComponent]
public sealed class MotoController : MonoBehaviour
{
    private struct CachedRendererState
    {
        public Renderer renderer;
        public bool wasEnabled;
    }

    [Header("Jugador persona")]
    [SerializeField] private Transform playerRoot;
    [SerializeField] private PCWalkController pcWalkController;
    [SerializeField] private DesktopWalkCamera desktopWalkCamera;
    [SerializeField] private HouseInteractor houseInteractor;
    [SerializeField] private CharacterController playerCharacterController;
    [SerializeField] private Camera firstPersonCamera;
    [SerializeField] private AudioListener firstPersonAudioListener;

    [Header("Montaje")]
    [SerializeField] private Transform seatAnchor;
    [SerializeField] private GameObject riderVisual;
    [SerializeField] private Vector3 dismountOffset = new Vector3(1.35f, 1.6f, 0f);

    [Header("Cámara de conducción")]
    [SerializeField] private Camera thirdPersonCamera;
    [SerializeField] private AudioListener thirdPersonAudioListener;
    [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 2.2f, -4.5f);
    [SerializeField] private Vector3 cameraLookOffset = new Vector3(0f, 0.9f, 0f);
    [SerializeField] private float cameraLerpSpeed = 5f;
    [SerializeField] private float cameraCollisionRadius = 0.2f;

    [Header("HUD")]
    [SerializeField] private GameObject drivingHud;
    [SerializeField] private TextMeshProUGUI drivingHudText;

    [Header("Conducción")]
    [SerializeField] private float maxSpeed = 12f;
    [SerializeField] private float acceleration = 7f;
    [SerializeField] private float brakeAcceleration = 14f;
    [SerializeField] private float lateralGrip = 4f;
    [SerializeField] private float maxTurnRate = 90f;
    [SerializeField] private float minTurnRate = 35f;

    [Header("Conducción en primera persona (Opción B)")]
    [SerializeField] private bool firstPersonRiding = true;
    [SerializeField] private float rideCameraHeight = 0.62f;
    [SerializeField] private float rideCameraForward = 0.1f;
    [SerializeField] private float rideLookSensitivity = 0.12f;
    [SerializeField] private float rideMinPitch = -85f;
    [SerializeField] private float rideMaxPitch = 85f;

    private Rigidbody body;
    private Image crosshair;
    private PhysicsMaterial runtimeSlipMaterial;
    private Transform visualModelTransform;
    private Quaternion visualModelBaseLocalRot = Quaternion.identity;
    private readonly List<CachedRendererState> cachedPlayerRenderers = new List<CachedRendererState>();

    private Light headlight;
    private CicloDiaNoche cicloDiaNoche;
    private AudioSource engineAudio;
    private static AudioClip sharedEngineClip;
    private static AudioClip sharedBumpClip;
    private float bumpSoundCooldown;
    private float hudUpdateTimer;
    private int lastHudKmh = -1;

    private bool riding;
    private bool pcWalkWasEnabled;
    private bool desktopCameraWasEnabled;
    private bool interactorWasEnabled;
    private bool characterControllerWasEnabled;
    private bool firstPersonCameraWasEnabled;
    private bool firstPersonListenerWasEnabled;
    private bool crosshairWasActive;
    private bool riderVisualWasActive;
    private float throttleInput;
    private float brakeInput;
    private bool handbrakeInput;
    private float steeringInput;
    private float currentForwardSpeed;
    private Vector3 camLocalPosBeforeRide;
    private Quaternion camLocalRotBeforeRide;
    private float rideYaw;
    private float ridePitch;

    public bool IsMounted => riding;
    public bool IsFirstPersonRiding => firstPersonRiding;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        EnsureSmoothPhysicsCollider();

        visualModelTransform = transform.Find("Modelo_Moto");
        visualModelBaseLocalRot = visualModelTransform != null ? visualModelTransform.localRotation : Quaternion.identity;
        cicloDiaNoche = FindAnyObjectByType<CicloDiaNoche>();
        SetupHeadlightAndAudio();

        if (drivingHudText != null)
            drivingHudText.text = "0 km/h · W/S acelerar/reversa · A/D girar · Espacio freno · V cámara · M reparto · F bajar";

        if (riderVisual != null)
            riderVisual.SetActive(false);
        if (drivingHud != null)
            drivingHud.SetActive(false);
        if (thirdPersonCamera != null)
            thirdPersonCamera.gameObject.SetActive(false);

        if (!ReferencesAreValid())
            enabled = false;
    }

    private void Start()
    {
        if (!riding)
            enabled = false;
    }

    private void OnDestroy()
    {
        if (runtimeSlipMaterial != null)
        {
            Destroy(runtimeSlipMaterial);
            runtimeSlipMaterial = null;
        }
    }

    /// <summary>
    /// Asegura una cápsula sin fricción alineada en Z para no trabarse contra bordillos ni frenarse al acelerar.
    /// </summary>
    private void EnsureSmoothPhysicsCollider()
    {
        if (runtimeSlipMaterial == null)
        {
            runtimeSlipMaterial = new PhysicsMaterial("MotoZeroFrictionRuntime")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
        }

        foreach (BoxCollider box in GetComponents<BoxCollider>())
        {
            box.enabled = false;
            box.sharedMaterial = runtimeSlipMaterial;
        }

        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule == null)
        {
            capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = 2;
            capsule.radius = 0.35f;
            capsule.height = 2.16f;
            capsule.center = new Vector3(0.03f, -0.17f, -0.1f);
        }

        capsule.enabled = true;
        capsule.sharedMaterial = runtimeSlipMaterial;

        body.useGravity = true;
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        body.linearDamping = 0.15f;
        body.angularDamping = 5f;
    }

    public void ToggleMount()
    {
        if (riding)
        {
            Dismount();
            return;
        }

        if (!ReferencesAreValid())
            return;

        Mount();
    }

    public void SwitchCameraMode(bool useFirstPerson)
    {
        firstPersonRiding = useFirstPerson;
        if (riding)
            ApplyCameraMode(useFirstPerson);
    }

    private void Update()
    {
        if (!riding)
            return;

        if (bumpSoundCooldown > 0f)
            bumpSoundCooldown -= Time.deltaTime;

        playerRoot.SetPositionAndRotation(seatAnchor.position, transform.rotation);

        var hm = HouseManager.Instance;
        if (hm != null && hm.IsUIOpen)
        {
            throttleInput = 0f;
            brakeInput = 0f;
            handbrakeInput = false;
            steeringInput = 0f;
            if (engineAudio != null)
            {
                engineAudio.pitch = 0.78f;
                engineAudio.volume = 0.03f;
            }
            return;
        }

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.fKey.wasPressedThisFrame)
            {
                Dismount();
                return;
            }

            if (keyboard.vKey.wasPressedThisFrame)
                SwitchCameraMode(!firstPersonRiding);

            throttleInput = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) ? 1f : 0f;
            brakeInput = (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) ? 1f : 0f;
            handbrakeInput = keyboard.spaceKey.isPressed;
            steeringInput = ((keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) ? 1f : 0f) -
                            ((keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) ? 1f : 0f);
        }
        else
        {
            throttleInput = 0f;
            brakeInput = 0f;
            handbrakeInput = false;
            steeringInput = 0f;
        }

        if (firstPersonRiding && firstPersonCamera != null)
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }

                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    rideYaw += delta.x * rideLookSensitivity;
                    ridePitch = Mathf.Clamp(ridePitch - delta.y * rideLookSensitivity, rideMinPitch, rideMaxPitch);
                }
            }

            ridePitch = Mathf.Clamp(ridePitch, rideMinPitch, rideMaxPitch);
            Transform camT = firstPersonCamera.transform;
            camT.localPosition = new Vector3(0f, rideCameraHeight, rideCameraForward);
            camT.localRotation = Quaternion.Euler(ridePitch, rideYaw, 0f);
        }

        float effMax = Mathf.Max(maxSpeed, 18f);
        float speedFactor = Mathf.Clamp01(Mathf.Abs(currentForwardSpeed) / effMax);

        if (visualModelTransform != null)
        {
            float targetRoll = -steeringInput * Mathf.Lerp(4f, 14f, speedFactor);
            float targetPitch = (brakeInput - throttleInput) * 2.5f + Mathf.Sin(Time.time * 32f) * 0.25f;
            Quaternion targetLocalRot = visualModelBaseLocalRot * Quaternion.Euler(targetPitch, 0f, targetRoll);
            float blend = 1f - Mathf.Exp(-10f * Time.deltaTime);
            visualModelTransform.localRotation = Quaternion.Slerp(visualModelTransform.localRotation, targetLocalRot, blend);
        }

        if (engineAudio != null)
        {
            engineAudio.pitch = Mathf.Lerp(0.78f, 1.85f, speedFactor);
            engineAudio.volume = Mathf.Lerp(0.08f, 0.16f, speedFactor);
        }

        if (headlight != null)
        {
            float targetLight = IsHeadlightNeeded() ? 5.5f : 0f;
            headlight.intensity = Mathf.MoveTowards(headlight.intensity, targetLight, Time.deltaTime * 18f);
        }

        if (drivingHudText != null)
        {
            hudUpdateTimer -= Time.deltaTime;
            int kmh = Mathf.RoundToInt(Mathf.Abs(currentForwardSpeed) * 3.6f);
            if (hudUpdateTimer <= 0f || kmh != lastHudKmh)
            {
                hudUpdateTimer = 0.1f;
                lastHudKmh = kmh;
                drivingHudText.text = $"{kmh} km/h · W/S acelerar/reversa · A/D girar · Espacio freno · V cámara · M reparto · F bajar";
            }
        }
    }

    private void FixedUpdate()
    {
        if (!riding || body == null)
            return;

        float dt = Time.fixedDeltaTime;
        float effMaxSpeed = Mathf.Max(maxSpeed, 18f);
        float effAccel = Mathf.Max(acceleration, 18f);
        float effBrake = Mathf.Max(brakeAcceleration, 24f);
        const float maxReverseSpeed = 6.5f;
        const float coastDecel = 5.5f;

        if (throttleInput > 0f || brakeInput > 0f || handbrakeInput || Mathf.Abs(steeringInput) > 0.001f)
            body.WakeUp();

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.forward;
        else
            forward.Normalize();

        Vector3 vel = body.linearVelocity;
        float vy = vel.y;
        Vector3 velXZ = new Vector3(vel.x, 0f, vel.z);
        float forwardSpeed = Vector3.Dot(velXZ, forward);
        Vector3 lateralVel = velXZ - forward * forwardSpeed;

        if (handbrakeInput)
        {
            forwardSpeed = Mathf.MoveTowards(forwardSpeed, 0f, effBrake * 1.5f * dt);
        }
        else if (throttleInput > 0f)
        {
            if (forwardSpeed < -0.25f)
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, 0f, effBrake * dt);
            else
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, effMaxSpeed, effAccel * dt);
        }
        else if (brakeInput > 0f)
        {
            if (forwardSpeed > 0.35f)
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, 0f, effBrake * dt);
            else
                forwardSpeed = Mathf.MoveTowards(forwardSpeed, -maxReverseSpeed, effAccel * 0.65f * dt);
        }
        else
        {
            forwardSpeed = Mathf.MoveTowards(forwardSpeed, 0f, coastDecel * dt);
        }

        lateralVel = Vector3.MoveTowards(lateralVel, Vector3.zero, Mathf.Max(lateralGrip, 4f) * 4.5f * dt);

        if ((throttleInput > 0f || (brakeInput > 0f && forwardSpeed <= 0.1f)) && Mathf.Abs(forwardSpeed) < 2.0f)
        {
            Vector3 travelDir = throttleInput > 0f ? forward : -forward;
            bool lowHit = HasNonSelfSolidHit(transform.position + Vector3.up * (-0.36f), travelDir, 1.35f);
            bool highHit = HasNonSelfSolidHit(transform.position + Vector3.up * 0.08f, travelDir, 1.50f);
            if (lowHit && !highHit)
                vy = Mathf.Max(vy, 2.2f);
        }

        vy = Mathf.Clamp(vy, -25f, 3.5f);
        body.linearVelocity = forward * forwardSpeed + lateralVel + Vector3.up * vy;
        currentForwardSpeed = forwardSpeed;
        body.angularVelocity = Vector3.zero;

        if (Mathf.Abs(steeringInput) > 0.001f)
        {
            float speedRatio = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / effMaxSpeed);
            float turnRate = Mathf.Lerp(maxTurnRate, minTurnRate, speedRatio);
            float travelDirSign = forwardSpeed < -0.2f ? -1f : 1f;
            body.MoveRotation(body.rotation * Quaternion.Euler(0f, steeringInput * turnRate * travelDirSign * dt, 0f));
        }
    }

    private void LateUpdate()
    {
        if (!riding || firstPersonRiding || thirdPersonCamera == null)
            return;

        Transform cameraTransform = thirdPersonCamera.transform;
        Vector3 lookTarget = transform.TransformPoint(cameraLookOffset);
        Vector3 desiredPosition = FindCameraPosition(lookTarget, transform.TransformPoint(cameraOffset));
        float blend = 1f - Mathf.Exp(-cameraLerpSpeed * Time.deltaTime);

        cameraTransform.position = Vector3.Lerp(cameraTransform.position, desiredPosition, blend);
        Quaternion desiredRotation = Quaternion.LookRotation(lookTarget - cameraTransform.position, Vector3.up);
        cameraTransform.rotation = Quaternion.Slerp(cameraTransform.rotation, desiredRotation, blend);
    }

    private void Mount()
    {
        EnsureSmoothPhysicsCollider();

        pcWalkWasEnabled = pcWalkController.enabled;
        desktopCameraWasEnabled = desktopWalkCamera.enabled;
        interactorWasEnabled = houseInteractor.enabled;
        characterControllerWasEnabled = playerCharacterController.enabled;
        firstPersonCameraWasEnabled = firstPersonCamera.enabled;
        firstPersonListenerWasEnabled = firstPersonAudioListener.enabled;
        riderVisualWasActive = riderVisual != null && riderVisual.activeSelf;

        camLocalPosBeforeRide = firstPersonCamera.transform.localPosition;
        camLocalRotBeforeRide = firstPersonCamera.transform.localRotation;

        crosshair = houseInteractor.crosshair;
        crosshairWasActive = crosshair != null && crosshair.gameObject.activeSelf;

        pcWalkController.enabled = false;
        desktopWalkCamera.enabled = false;
        houseInteractor.enabled = false;
        playerCharacterController.enabled = false;

        HidePlayerRenderers();

        if (crosshair != null)
            crosshair.gameObject.SetActive(false);

        playerRoot.SetParent(null);
        riding = true;
        currentForwardSpeed = 0f;
        playerRoot.SetPositionAndRotation(seatAnchor.position, transform.rotation);

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.WakeUp();
        enabled = true;

        lastHudKmh = -1;
        if (drivingHudText != null)
            drivingHudText.text = "0 km/h · W/S acelerar/reversa · A/D girar · Espacio freno · V cámara · M reparto · F bajar";
        drivingHud.SetActive(true);

        if (engineAudio != null)
        {
            engineAudio.pitch = 0.78f;
            engineAudio.volume = 0.08f;
            engineAudio.Play();
        }
        if (headlight != null)
            headlight.intensity = IsHeadlightNeeded() ? 5.5f : 0f;

        ApplyCameraMode(firstPersonRiding);

        if (HouseManager.Instance != null)
            HouseManager.Instance.SetPrompt("");
    }

    private void ApplyCameraMode(bool useFirstPerson)
    {
        if (useFirstPerson)
        {
            firstPersonCamera.gameObject.SetActive(true);
            firstPersonCamera.enabled = true;
            if (firstPersonAudioListener != null)
                firstPersonAudioListener.enabled = true;

            if (thirdPersonCamera != null)
            {
                thirdPersonCamera.enabled = false;
                thirdPersonCamera.gameObject.SetActive(false);
            }
            if (thirdPersonAudioListener != null)
                thirdPersonAudioListener.enabled = false;

            if (riderVisual != null)
                riderVisual.SetActive(false);

            rideYaw = 0f;
            ridePitch = 0f;
            firstPersonCamera.transform.localPosition = new Vector3(0f, rideCameraHeight, rideCameraForward);
            firstPersonCamera.transform.localRotation = Quaternion.Euler(ridePitch, rideYaw, 0f);

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            firstPersonCamera.enabled = false;
            if (firstPersonAudioListener != null)
                firstPersonAudioListener.enabled = false;

            if (riderVisual != null)
                riderVisual.SetActive(true);

            if (thirdPersonCamera != null)
            {
                thirdPersonCamera.gameObject.SetActive(true);
                thirdPersonCamera.enabled = true;
                Vector3 lookTarget = transform.TransformPoint(cameraLookOffset);
                thirdPersonCamera.transform.position = FindCameraPosition(lookTarget, transform.TransformPoint(cameraOffset));
                thirdPersonCamera.transform.rotation = Quaternion.LookRotation(lookTarget - thirdPersonCamera.transform.position, Vector3.up);
            }

            if (thirdPersonAudioListener != null)
                thirdPersonAudioListener.enabled = true;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void Dismount()
    {
        riding = false;
        throttleInput = 0f;
        brakeInput = 0f;
        handbrakeInput = false;
        steeringInput = 0f;
        currentForwardSpeed = 0f;

        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        drivingHud.SetActive(false);

        if (thirdPersonCamera != null)
        {
            thirdPersonCamera.enabled = false;
            thirdPersonCamera.gameObject.SetActive(false);
        }
        if (thirdPersonAudioListener != null)
            thirdPersonAudioListener.enabled = false;

        if (riderVisual != null)
            riderVisual.SetActive(riderVisualWasActive);

        if (visualModelTransform != null)
            visualModelTransform.localRotation = visualModelBaseLocalRot;

        if (engineAudio != null)
        {
            engineAudio.Stop();
            engineAudio.volume = 0f;
        }
        if (headlight != null)
            headlight.intensity = IsHeadlightNeeded() ? 1.2f : 0f;

        RestorePlayerRenderers();

        if (firstPersonCamera != null)
        {
            firstPersonCamera.transform.localPosition = camLocalPosBeforeRide;
            firstPersonCamera.transform.localRotation = camLocalRotBeforeRide;
            firstPersonCamera.enabled = firstPersonCameraWasEnabled;
        }
        if (firstPersonAudioListener != null)
            firstPersonAudioListener.enabled = firstPersonListenerWasEnabled;

        float sideDist = Mathf.Abs(dismountOffset.x) > 0.1f ? dismountOffset.x : 1.35f;
        Vector3 rightCandidate = transform.position + transform.right * sideDist;
        Vector3 leftCandidate = transform.position - transform.right * sideDist;
        rightCandidate.y = Mathf.Max(transform.position.y, 0.1f);
        leftCandidate.y = rightCandidate.y;

        Vector3 dismountPosition = rightCandidate;
        if (IsDismountBlocked(rightCandidate) && !IsDismountBlocked(leftCandidate))
            dismountPosition = leftCandidate;

        playerRoot.SetPositionAndRotation(dismountPosition, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));

        houseInteractor.enabled = interactorWasEnabled;
        desktopWalkCamera.enabled = desktopCameraWasEnabled;
        pcWalkController.enabled = pcWalkWasEnabled;
        if (pcWalkWasEnabled)
            pcWalkController.SyncYaw();

        var sabrinaWalk = playerRoot.GetComponent<SabrinaWalkAndHeadLook>();
        if (sabrinaWalk != null)
            sabrinaWalk.SyncYaw();

        if (crosshair != null)
            crosshair.gameObject.SetActive(crosshairWasActive);

        playerCharacterController.enabled = characterControllerWasEnabled;

        if (HouseManager.Instance == null || !HouseManager.Instance.IsUIOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        enabled = false;
    }

    private void HidePlayerRenderers()
    {
        cachedPlayerRenderers.Clear();
        if (playerRoot == null)
            return;

        foreach (Renderer rend in playerRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (rend == null)
                continue;
            cachedPlayerRenderers.Add(new CachedRendererState { renderer = rend, wasEnabled = rend.enabled });
            rend.enabled = false;
        }
    }

    private void RestorePlayerRenderers()
    {
        foreach (CachedRendererState state in cachedPlayerRenderers)
        {
            if (state.renderer != null)
                state.renderer.enabled = state.wasEnabled;
        }
        cachedPlayerRenderers.Clear();
    }

    private bool HasNonSelfSolidHit(Vector3 origin, Vector3 direction, float maxDistance)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            Transform hitTransform = hit.transform;
            if (hitTransform == null)
                continue;
            if (hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;
            if (playerRoot != null && (hitTransform == playerRoot || hitTransform.IsChildOf(playerRoot)))
                continue;
            return true;
        }
        return false;
    }

    private bool IsDismountBlocked(Vector3 candidate)
    {
        Vector3 checkPos = candidate + Vector3.up * 0.9f;
        foreach (Collider col in Physics.OverlapSphere(checkPos, 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            Transform colTf = col.transform;
            if (colTf == transform || colTf.IsChildOf(transform))
                continue;
            if (playerRoot != null && (colTf == playerRoot || colTf.IsChildOf(playerRoot)))
                continue;
            return true;
        }
        return false;
    }

    private Vector3 FindCameraPosition(Vector3 lookTarget, Vector3 desiredPosition)
    {
        Vector3 offset = desiredPosition - lookTarget;
        float distance = offset.magnitude;
        if (distance <= 0.01f)
            return desiredPosition;

        Vector3 direction = offset / distance;
        float nearestDistance = distance;
        foreach (RaycastHit hit in Physics.SphereCastAll(
                     lookTarget, cameraCollisionRadius, direction, distance, Physics.DefaultRaycastLayers,
                     QueryTriggerInteraction.Ignore))
        {
            Transform hitTransform = hit.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;
            nearestDistance = Mathf.Min(nearestDistance, Mathf.Max(0.5f, hit.distance - cameraCollisionRadius));
        }

        return lookTarget + direction * nearestDistance;
    }

    private bool ReferencesAreValid()
    {
        if (body != null && playerRoot != null && pcWalkController != null && desktopWalkCamera != null &&
            houseInteractor != null && playerCharacterController != null && firstPersonCamera != null &&
            firstPersonAudioListener != null && seatAnchor != null && riderVisual != null &&
            thirdPersonCamera != null && drivingHud != null && drivingHudText != null)
            return true;

        Debug.LogError($"MotoController on '{name}' is missing one or more required scene references.", this);
        return false;
    }

    private void SetupHeadlightAndAudio()
    {
        var lightGo = new GameObject("FaroMoto");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.55f, 0.85f);
        headlight = lightGo.AddComponent<Light>();
        headlight.type = LightType.Spot;
        headlight.spotAngle = 62f;
        headlight.range = 28f;
        headlight.color = new Color(1f, 0.96f, 0.86f);
        headlight.shadows = LightShadows.None;
        headlight.intensity = 0f;

        if (sharedEngineClip == null)
            sharedEngineClip = GenerateEngineClip();
        if (sharedBumpClip == null)
            sharedBumpClip = GenerateBumpClip();

        engineAudio = GetComponent<AudioSource>();
        if (engineAudio == null)
            engineAudio = gameObject.AddComponent<AudioSource>();
        engineAudio.clip = sharedEngineClip;
        engineAudio.loop = true;
        engineAudio.playOnAwake = false;
        engineAudio.spatialBlend = 0.6f;
        engineAudio.volume = 0f;
    }

    private bool IsHeadlightNeeded()
    {
        bool night = cicloDiaNoche != null && cicloDiaNoche.EsDeNoche;
        bool storm = ClimaLluviaAnimado.Instance != null && ClimaLluviaAnimado.Instance.EstadoActual == EstadoClima.Tormenta;
        return night || storm;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!riding || bumpSoundCooldown > 0f || engineAudio == null || sharedBumpClip == null)
            return;

        if (collision.impulse.magnitude > 220f)
        {
            engineAudio.PlayOneShot(sharedBumpClip, 0.45f);
            bumpSoundCooldown = 0.45f;
        }
    }

    private static AudioClip GenerateEngineClip()
    {
        const int sampleRate = 44100;
        const int length = sampleRate * 2;
        const int crossfade = 1024;

        float[] data = new float[length];
        float[] extraTail = new float[crossfade];
        var rng = new System.Random(2025);
        float rumble = 0f;

        for (int i = 0; i < length + crossfade; i++)
        {
            float t = (float)i / sampleRate;
            float baseTone = Mathf.Sin(2f * Mathf.PI * 65f * t) * 0.55f +
                             Mathf.Sin(2f * Mathf.PI * 130f * t) * 0.25f +
                             Mathf.Sin(2f * Mathf.PI * 195f * t) * 0.12f;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            rumble = rumble * 0.9f + white * 0.1f;
            float sample = Mathf.Clamp((baseTone + rumble * 0.35f) * 0.4f, -0.7f, 0.7f);

            if (i < length)
                data[i] = sample;
            else
                extraTail[i - length] = sample;
        }

        for (int i = 0; i < crossfade; i++)
        {
            float alpha = (float)i / crossfade;
            data[i] = Mathf.Lerp(extraTail[i], data[i], alpha);
        }

        var clip = AudioClip.Create("Audio_MotorMotoRuntime", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip GenerateBumpClip()
    {
        const int sampleRate = 44100;
        const int length = (int)(sampleRate * 0.18f);
        float[] data = new float[length];

        for (int i = 0; i < length; i++)
        {
            float t = (float)i / sampleRate;
            float env = Mathf.Exp(-24f * t);
            float freq = Mathf.Lerp(110f, 45f, Mathf.Clamp01(t / 0.15f));
            data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.75f, -0.85f, 0.85f);
        }

        var clip = AudioClip.Create("Audio_GolpeMotoRuntime", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}