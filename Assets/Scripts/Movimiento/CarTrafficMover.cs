using System;
using System.Collections.Generic;
using UnityEngine;
using CuatroPatasVR.Comun;

public class CarTrafficMover : MonoBehaviour
{
    [Header("Ruta en la pista")]
    [SerializeField] private RoadWaypoint currentWaypoint;
    [SerializeField] private float waypointReachDistance = 1.2f;

    [Header("Velocidad y Giro")]
    [SerializeField] private float minSpeed = 4.5f;
    [SerializeField] private float maxSpeed = 7.5f;
    [SerializeField] private float turnSpeed = 5f;
    [SerializeField] private float acceleration = 4f;

    [Header("Frenado ante obstáculos (otros carros / jugador)")]
    [SerializeField] private float sensorDistance = 4.5f;
    [SerializeField] private float sensorHeight = 0.6f;
    [SerializeField] private LayerMask obstacleLayers = ~0;

    [Header("Animación de Ruedas (Opcional)")]
    [SerializeField] private Transform[] wheels;
    [SerializeField] private float wheelSpinMultiplier = 180f;

    private float targetSpeed;
    private float currentSpeed;
    private float baseY;
    private float bouncePhase;

    private Bounds localCarBounds;
    private bool hitCatTriggered;
    private float hornCooldown;
    private float catScanTimer;
    private readonly List<Transform> trackedCats = new List<Transform>();

    private AudioSource carAudio;
    private static AudioClip sharedHornClip;
    private static AudioClip sharedImpactClip;

    public bool EstaEnMovimiento => currentWaypoint != null && currentSpeed > 0.6f && !hitCatTriggered;

    private void Start()
    {
        baseY = transform.position.y;
        bouncePhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

        if (currentWaypoint == null)
        {
            currentWaypoint = FindNearestWaypoint();
            if (currentWaypoint == null)
                Debug.LogWarning($"CarTrafficMover '{name}' has no RoadWaypoint in its scene and will remain stationary.", this);
        }

        // Cada carro arranca con una velocidad ligeramente distinta para que no vayan en fila robótica
        targetSpeed = UnityEngine.Random.Range(minSpeed, maxSpeed);
        currentSpeed = targetSpeed;

        if (wheels == null || wheels.Length == 0)
            AutoDiscoverWheels();

        if (currentWaypoint != null)
        {
            Vector3 lookPos = new Vector3(currentWaypoint.transform.position.x, baseY, currentWaypoint.transform.position.z);
            transform.LookAt(lookPos);
        }

        ComputeLocalCarBounds();
        SetupCarAudio();
        RefreshTrackedCats();
    }

    private RoadWaypoint FindNearestWaypoint()
    {
        RoadWaypoint nearest = null;
        float nearestDistance = float.MaxValue;
        Vector3 carPosition = transform.position;
        carPosition.y = 0f;

        foreach (RoadWaypoint waypoint in FindObjectsByType<RoadWaypoint>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (waypoint == null || waypoint.gameObject.scene != gameObject.scene)
                continue;

            Vector3 waypointPosition = waypoint.transform.position;
            waypointPosition.y = 0f;
            float distance = (waypointPosition - carPosition).sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = waypoint;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private void ComputeLocalCarBounds()
    {
        bool initialized = false;
        Bounds combined = default;

        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(false))
        {
            if (mf == null || mf.sharedMesh == null)
                continue;

            Bounds mb = mf.sharedMesh.bounds;
            Vector3 center = mb.center;
            Vector3 ext = mb.extents;

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 localCorner = center + new Vector3(ext.x * sx, ext.y * sy, ext.z * sz);
                        Vector3 worldCorner = mf.transform.TransformPoint(localCorner);
                        Vector3 carLocal = transform.InverseTransformPoint(worldCorner);
                        if (!initialized)
                        {
                            combined = new Bounds(carLocal, Vector3.zero);
                            initialized = true;
                        }
                        else
                        {
                            combined.Encapsulate(carLocal);
                        }
                    }
                }
            }
        }

        if (!initialized || combined.size.sqrMagnitude < 0.25f)
        {
            foreach (Renderer rend in GetComponentsInChildren<Renderer>(false))
            {
                if (rend == null) continue;
                Bounds rb = rend.bounds;
                Vector3 center = rb.center;
                Vector3 ext = rb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 worldCorner = center + new Vector3(ext.x * sx, ext.y * sy, ext.z * sz);
                            Vector3 carLocal = transform.InverseTransformPoint(worldCorner);
                            if (!initialized)
                            {
                                combined = new Bounds(carLocal, Vector3.zero);
                                initialized = true;
                            }
                            else
                            {
                                combined.Encapsulate(carLocal);
                            }
                        }
                    }
                }
            }
        }

        if (!initialized || combined.size.sqrMagnitude < 0.25f)
            combined = new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(1.8f, 1.4f, 4.0f));

        localCarBounds = combined;
    }

    private void SetupCarAudio()
    {
        carAudio = GetComponent<AudioSource>();
        if (carAudio == null)
            carAudio = gameObject.AddComponent<AudioSource>();

        carAudio.playOnAwake = false;
        carAudio.spatialBlend = 1f;
        carAudio.maxDistance = 30f;

        if (sharedHornClip == null)
            sharedHornClip = GenerateHornClip();
        if (sharedImpactClip == null)
            sharedImpactClip = GenerateImpactClip();
    }

    private void RefreshTrackedCats()
    {
        trackedCats.Clear();

        foreach (CatModeController cmc in FindObjectsByType<CatModeController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (cmc != null && !trackedCats.Contains(cmc.transform))
                trackedCats.Add(cmc.transform);
        }

        foreach (CatWander cw in FindObjectsByType<CatWander>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (cw != null && !trackedCats.Contains(cw.transform))
                trackedCats.Add(cw.transform);
        }
    }

    private void AutoDiscoverWheels()
    {
        var found = new List<Transform>();
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child == transform)
                continue;

            string n = child.name;
            if (n.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("rueda", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("llanta", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                found.Add(child);
            }
        }

        if (found.Count > 0)
            wheels = found.ToArray();
    }

    private void Update()
    {
        if (currentWaypoint == null) return;

        var gm = GameManager.Get();
        bool isGameOver = gm != null && gm.data != null && gm.data.IsGameOver;
        if (hitCatTriggered || isGameOver)
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, acceleration * 3f * Time.deltaTime);
            return;
        }

        if (hornCooldown > 0f)
            hornCooldown -= Time.deltaTime;

        catScanTimer -= Time.deltaTime;
        if (catScanTimer <= 0f)
        {
            catScanTimer = 0.5f;
            RefreshTrackedCats();
        }

        // 1. Detectar si hay otro carro delante (ignora gatos para poder atropellarlos si cruzan la pista)
        bool blocked = CheckFrontObstacle();
        float desiredSpeed = blocked ? 0f : targetSpeed;
        currentSpeed = Mathf.MoveTowards(currentSpeed, desiredSpeed, acceleration * Time.deltaTime);

        // 2. Dirección hacia el siguiente waypoint de la pista (manteniendo la altura Y base del carro)
        Vector3 targetPos = new Vector3(currentWaypoint.transform.position.x, baseY, currentWaypoint.transform.position.z);
        Vector3 dir = targetPos - transform.position;
        dir.y = 0f;
        float dist = dir.magnitude;

        if (dist <= waypointReachDistance)
        {
            RoadWaypoint next = currentWaypoint.GetNextWaypoint();
            if (next != null)
            {
                currentWaypoint = next;
                // Cambia sutilmente la velocidad al tomar un nuevo tramo
                targetSpeed = UnityEngine.Random.Range(minSpeed, maxSpeed);
            }
            return;
        }

        // 3. Rotar suavemente hacia el punto de la pista y avanzar
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
        }

        Vector3 nextPos = transform.position + transform.forward * (currentSpeed * Time.deltaTime);
        float speedNorm = maxSpeed > 0.01f ? Mathf.Clamp01(currentSpeed / maxSpeed) : 0f;
        float bob = currentSpeed > 0.25f ? Mathf.Sin(Time.time * 16f + bouncePhase) * 0.012f * speedNorm : 0f;
        nextPos.y = baseY + bob;
        transform.position = nextPos;

        // 4. Girar las ruedas si fueron asignadas o autodetectadas
        if (wheels != null && currentSpeed > 0.05f)
        {
            foreach (var wheel in wheels)
            {
                if (wheel != null)
                    wheel.Rotate(Vector3.right, currentSpeed * wheelSpinMultiplier * Time.deltaTime, Space.Self);
            }
        }

        if (currentSpeed > 0.6f)
            CheckCatCollision();
    }

    private void CheckCatCollision()
    {
        Vector3 c = localCarBounds.center;
        Vector3 e = localCarBounds.extents;

        foreach (Transform catTf in trackedCats)
        {
            if (catTf == null || !catTf.gameObject.activeInHierarchy)
                continue;

            CatModeController cmc = catTf.GetComponent<CatModeController>();
            if (cmc != null && cmc.IsHitByCar)
                continue;

            Vector3 catWorld = catTf.position + Vector3.up * 0.25f;
            Vector3 localCat = transform.InverseTransformPoint(catWorld);

            if (hornCooldown <= 0f &&
                localCat.z > c.z + e.z &&
                localCat.z < c.z + e.z + 7.5f &&
                Mathf.Abs(localCat.x - c.x) <= e.x + 0.9f &&
                Mathf.Abs(localCat.y - c.y) <= e.y + 1.0f)
            {
                if (carAudio != null && sharedHornClip != null)
                    carAudio.PlayOneShot(sharedHornClip, 0.55f);
                hornCooldown = 2.0f;
            }

            bool hitX = Mathf.Abs(localCat.x - c.x) <= e.x + 0.32f;
            bool hitZ = Mathf.Abs(localCat.z - c.z) <= e.z + 0.32f;
            bool hitY = localCat.y >= (c.y - e.y - 0.5f) && localCat.y <= (c.y + e.y + 0.45f);

            if (hitX && hitZ && hitY)
            {
                hitCatTriggered = true;
                currentSpeed = 0f;
                targetSpeed = 0f;

                if (carAudio != null)
                {
                    if (sharedImpactClip != null) carAudio.PlayOneShot(sharedImpactClip, 0.75f);
                    if (sharedHornClip != null) carAudio.PlayOneShot(sharedHornClip, 0.5f);
                }

                if (cmc != null)
                    cmc.MarkHitByCar();

                if (HouseManager.Instance != null)
                {
                    HouseManager.Instance.GameOverPorAtropello(catTf);
                }
                else
                {
                    var gm = GameManager.Get();
                    if (gm != null && gm.data != null)
                        gm.data.catHitByCar = true;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                break;
            }
        }
    }

    private bool CheckFrontObstacle()
    {
        Vector3 origin = transform.position + Vector3.up * sensorHeight + transform.forward * 1.2f;
        foreach (RaycastHit hit in Physics.RaycastAll(origin, transform.forward, sensorDistance, obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform == null || hit.transform.root == transform.root)
                continue;

            if (hit.transform.GetComponentInParent<CatModeController>() != null ||
                hit.transform.GetComponentInParent<CatWander>() != null)
                continue;

            return true;
        }
        return false;
    }

    private static AudioClip GenerateHornClip()
    {
        const int sampleRate = 44100;
        const int length = (int)(sampleRate * 0.35f);
        float[] data = new float[length];

        for (int i = 0; i < length; i++)
        {
            float t = (float)i / sampleRate;
            float fadeIn = Mathf.Clamp01(t / 0.02f);
            float fadeOut = Mathf.Clamp01((0.35f - t) / 0.04f);
            float env = fadeIn * fadeOut;
            float wave = Mathf.Sin(2f * Mathf.PI * 420f * t) * 0.5f +
                         Mathf.Sin(2f * Mathf.PI * 525f * t) * 0.5f;
            data[i] = Mathf.Clamp(wave * env * 0.45f, -0.8f, 0.8f);
        }

        var clip = AudioClip.Create("Audio_ClaxonCarroRuntime", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip GenerateImpactClip()
    {
        const int sampleRate = 44100;
        const int length = (int)(sampleRate * 0.45f);
        float[] data = new float[length];
        var rng = new System.Random(404);

        for (int i = 0; i < length; i++)
        {
            float t = (float)i / sampleRate;
            float thudEnv = Mathf.Exp(-14f * t);
            float thudFreq = Mathf.Lerp(115f, 42f, Mathf.Clamp01(t / 0.18f));
            float thud = Mathf.Sin(2f * Mathf.PI * thudFreq * t) * thudEnv * 0.75f;

            float screechEnv = t < 0.22f ? Mathf.Sin((t / 0.22f) * Mathf.PI) : 0f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float screech = (Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.6f + noise * 0.4f) * screechEnv * 0.22f;

            data[i] = Mathf.Clamp(thud + screech, -0.9f, 0.9f);
        }

        var clip = AudioClip.Create("Audio_ImpactoCarroRuntime", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Vector3 origin = transform.position + Vector3.up * sensorHeight + transform.forward * 1.2f;
        Gizmos.DrawLine(origin, origin + transform.forward * sensorDistance);
    }
}