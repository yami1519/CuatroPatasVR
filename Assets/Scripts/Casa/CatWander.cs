using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using System.Collections.Generic;
using CuatroPatasVR.Comun;

// El gato pasea por los 5 ambientes usando NavMesh (esquiva muebles y pasa por las puertas).
// Si el modelo del gato trae animaciones (Walk / Idle), las reproduce solo.
public class CatWander : MonoBehaviour
{
    public string persistenceId;
    public Transform[] points;
    public NavMeshSurface surface;
    public float speed = 1.5f;
    public float waitMin = 2f, waitMax = 5f;
    public float sleepIntervalMin = 35f, sleepIntervalMax = 75f;
    public float sleepDurationMin = 8f, sleepDurationMax = 18f;
    public float hungerToEat = 70f;
    public float foodAmount = 25f;

    NavMeshAgent agent;
    CharacterController characterController;
    CatModeController modeController;
    Animation anim;
    Animator animator;
    string walkClip, idleClip, sleepClip;
    float wait = 1f;
    float pauseTimer;
    float sleepTimer;
    float nextSleepTime;
    float verticalVelocity;
    float persistTimer;
    Vector3 lookTarget;
    Vector3 target;
    bool hasTarget;
    bool eating;
    bool sleeping;
    readonly List<Vector3> routePoints = new List<Vector3>();

    bool Ready => agent != null && agent.enabled && agent.isOnNavMesh;

    void Awake()
    {
        modeController = GetComponent<CatModeController>();
    }

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        characterController = GetComponent<CharacterController>();
        if (modeController == null)
        {
            Vector3 startPosition = transform.position;
            float startYaw = transform.eulerAngles.y;
            if (CatPositionPersistence.TryLoadGrounded(persistenceId, transform, out Vector3 savedPosition, out float savedYaw))
            {
                startPosition = savedPosition;
                startYaw = savedYaw;
            }

            transform.SetPositionAndRotation(
                CatGroundSnap.SnapToGroundOrHome(startPosition, transform),
                Quaternion.Euler(0f, startYaw, 0f));
        }
        if (agent != null && characterController == null &&
            NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            transform.position = hit.position;
            agent.enabled = true;
            agent.speed = speed;
            agent.angularSpeed = 360f;
            agent.acceleration = 8f;
            agent.stoppingDistance = 0.2f;
        }

        // Animaciones del modelo (si existen)
        anim = GetComponentInChildren<Animation>();
        if (anim != null)
        {
            foreach (AnimationState s in anim)
            {
                string n = s.name.ToLower();
                if (walkClip == null && n.Contains("walk")) walkClip = s.name;
                if (idleClip == null && (n.Contains("idle") || n.Contains("sit"))) idleClip = s.name;
                if (sleepClip == null && (n.Contains("sleep") || n.Contains("lay"))) sleepClip = s.name;
                s.wrapMode = WrapMode.Loop;
            }
        }
        animator = GetComponentInChildren<Animator>();
        BuildRoutePoints();
        nextSleepTime = Time.time + Random.Range(sleepIntervalMin, sleepIntervalMax);
    }

    // Se queda quieto mirando al jugador (cuando lo acarician o le sirven comida)
    public void Pause(float seconds, Vector3 lookAt)
    {
        pauseTimer = Mathf.Max(pauseTimer, seconds);
        lookTarget = lookAt;
        if (Ready) agent.ResetPath();
        wait = seconds;
    }

    public void ResumeRoamingFromCurrentPosition()
    {
        if (Ready) agent.ResetPath();
        hasTarget = false;
        eating = false;
        pauseTimer = 0f;
        wait = 0f;
    }

    void Update()
    {
        if (modeController != null && modeController.IsPlayerControlled)
            return;

        persistTimer -= Time.deltaTime;
        if (persistTimer <= 0f)
        {
            persistTimer = 2f;
            CatPositionPersistence.Save(persistenceId, transform.position, transform.eulerAngles.y, transform);
        }

        var hm = HouseManager.Instance;
        bool ui = hm != null && hm.IsUIOpen;
        if (Ready) agent.isStopped = ui || pauseTimer > 0f;
        if (ui) return;

        var gm = GameManager.Get();
        bool sick = gm != null && gm.data != null && gm.data.catIsSick;
        if (Ready) agent.speed = speed * (sick ? 0.5f : 1f);

        if (pauseTimer > 0f)
        {
            pauseTimer -= Time.deltaTime;
            Vector3 look = lookTarget - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 8f * Time.deltaTime);
            PlayAnim(false);
            return;
        }

        if (sleeping)
        {
            sleepTimer -= Time.deltaTime;
            PlayAnim(false, true);
            if (sleepTimer <= 0f)
            {
                sleeping = false;
                nextSleepTime = Time.time + Random.Range(sleepIntervalMin, sleepIntervalMax);
            }
            return;
        }

        if (eating)
        {
            if (Vector3.Distance(transform.position, target) <= 0.65f)
            {
                if (Ready) agent.isStopped = true;
                wait -= Time.deltaTime;
                PlayAnim(false);
                if (wait <= 0f)
                {
                    hm?.TryAutonomousFeed(foodAmount);
                    eating = false;
                    hasTarget = false;
                    wait = Random.Range(waitMin, waitMax);
                }
                return;
            }

            MoveToTarget(sick);
            return;
        }

        if (TryStartEating(hm))
            return;

        if (Time.time >= nextSleepTime && !hasTarget)
        {
            sleeping = true;
            sleepTimer = Random.Range(sleepDurationMin, sleepDurationMax);
            PlayAnim(false, true);
            return;
        }

        bool moving = MoveToTarget(sick);
        PlayAnim(moving);

        if (!moving)
        {
            wait -= Time.deltaTime;
            if (wait <= 0f)
            {
                PickTarget();
                wait = Random.Range(waitMin, waitMax);
            }
        }
    }

    void PickTarget()
    {
        Vector3 candidate = transform.position;
        if (points != null && points.Length > 0)
        {
            Transform point = points[Random.Range(0, points.Length)];
            if (point != null)
                candidate = point.position;
        }
        else if (routePoints.Count > 0)
        {
            candidate = routePoints[Random.Range(0, routePoints.Count)];
        }
        else
        {
            candidate += new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f));
        }

        target = candidate + new Vector3(Random.Range(-0.25f, 0.25f), 0f, Random.Range(-0.25f, 0.25f));
        if (Ready && NavMesh.SamplePosition(target, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            target = hit.position;
        if (Ready)
            agent.SetDestination(target);
        hasTarget = true;
    }

    bool MoveToTarget(bool sick)
    {
        if (!hasTarget)
            return false;

        if (Ready)
        {
            bool moving = agent.pathPending || (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.05f);
            if (!agent.pathPending && (!agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.05f))
                hasTarget = false;
            return moving;
        }

        Vector3 direction = target - transform.position;
        direction.y = 0f;
        float distance = direction.magnitude;
        if (distance <= 0.15f)
        {
            hasTarget = false;
            return false;
        }

        direction /= distance;
        float moveSpeed = speed * (sick ? 0.5f : 1f);
        Vector3 step = direction * moveSpeed * Time.deltaTime;
        if (characterController != null && characterController.enabled)
        {
            if (characterController.isGrounded && verticalVelocity < 0f)
                verticalVelocity = -2f;
            else
                verticalVelocity += Physics.gravity.y * Time.deltaTime;
            Vector3 positionBeforeMove = transform.position;
            CollisionFlags collisionFlags = characterController.Move(step + Vector3.up * (verticalVelocity * Time.deltaTime));
            Vector3 actualMovement = transform.position - positionBeforeMove;
            actualMovement.y = 0f;
            if ((collisionFlags & CollisionFlags.Sides) != 0 &&
                step.sqrMagnitude > 0.0001f &&
                actualMovement.sqrMagnitude < step.sqrMagnitude * 0.25f)
            {
                hasTarget = false;
                wait = 0f;
                return false;
            }
        }
        else
        {
            Vector3 origin = transform.position + Vector3.up * 0.2f;
            float radius = 0.2f;
            if (Physics.SphereCast(origin, radius, direction, out RaycastHit hit, step.magnitude + 0.25f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.transform != transform && !hit.transform.IsChildOf(transform))
            {
                hasTarget = false;
                wait = 0f;
                return false;
            }
            transform.position += step;
        }

        Quaternion desired = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, desired, 8f * Time.deltaTime);
        return true;
    }

    bool TryStartEating(HouseManager houseManager)
    {
        var gm = GameManager.Get();
        if (houseManager == null || gm == null || gm.data == null ||
            gm.data.hunger >= hungerToEat || gm.data.foodStock <= 0)
            return false;

        Interactable bowl = null;
        float closest = float.MaxValue;
        foreach (Interactable interactable in Interactable.All)
        {
            if (interactable == null || interactable.type != InteractionType.Alimentar)
                continue;
            float distance = (interactable.transform.position - transform.position).sqrMagnitude;
            if (distance < closest)
            {
                closest = distance;
                bowl = interactable;
            }
        }

        if (bowl == null)
            return false;

        target = bowl.transform.position;
        eating = true;
        hasTarget = true;
        wait = 2f;
        if (Ready && NavMesh.SamplePosition(target, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
        {
            target = hit.position;
            agent.SetDestination(target);
        }
        return true;
    }

    void BuildRoutePoints()
    {
        if (points != null && points.Length > 0)
            return;

        foreach (CatWander cat in FindObjectsByType<CatWander>(FindObjectsSortMode.None))
        {
            if (cat == null || cat == this || cat.transform.IsChildOf(transform))
                continue;
            if (cat.transform.parent != null && cat.transform.parent.name == "Casa")
                routePoints.Add(cat.transform.position);
        }

        foreach (CatModeController cat in FindObjectsByType<CatModeController>(FindObjectsSortMode.None))
        {
            if (cat == null || cat.transform.IsChildOf(transform))
                continue;
            if (Vector3.Distance(cat.transform.position, transform.position) < 20f)
                routePoints.Add(cat.transform.position);
        }

        DoorToggle door = FindAnyObjectByType<DoorToggle>();
        if (door != null && door.IsOpen)
            routePoints.Add(door.transform.position + door.transform.forward * 2f);
    }

    void PlayAnim(bool walking, bool sleepingNow = false)
    {
        if (anim != null)
        {
            string c = sleepingNow ? sleepClip : walking ? walkClip : idleClip;
            if (c != null && !anim.IsPlaying(c)) anim.CrossFade(c, 0.2f);
        }
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var p in animator.parameters)
                if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float)
                    animator.SetFloat("Speed", walking ? 1f : 0f);
                else if (p.name == "IsSleeping" && p.type == AnimatorControllerParameterType.Bool)
                    animator.SetBool("IsSleeping", sleepingNow);
        }
    }

    void OnDisable()
    {
        if (modeController == null)
            CatPositionPersistence.Save(persistenceId, transform.position, transform.eulerAngles.y, transform);
    }

    void OnApplicationQuit()
    {
        if (modeController == null)
            CatPositionPersistence.Save(persistenceId, transform.position, transform.eulerAngles.y, transform);
        CatPositionPersistence.Flush();
    }
}