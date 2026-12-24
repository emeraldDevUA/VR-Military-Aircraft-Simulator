using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class AircraftDestructionTrigger : MonoBehaviour
{
    [Header("Trigger & Reset")]
    [SerializeField] private Key triggerKey = Key.B;
    [SerializeField] private Key resetKey = Key.R;
    [SerializeField] private bool autoResetAfterCleanup = true;
    [SerializeField] private float minCrashSpeed = 8f;
    [SerializeField] private float groundDetectDistance = 3.0f;

    [Header("OpenFracture Shards")]
    [SerializeField] private Transform fragmentsContainer;
    [SerializeField] private GameObject[] extraPartsToHide;
    [SerializeField] private float outwardSpeed = 1.1f;
    [SerializeField] private float tumbleSpeed = 2.8f;
    [SerializeField] private float debrisLifetime = 6f;

    [Header("Boom Sound & Fire")]
    [SerializeField] private AudioClip boomSound;
    [SerializeField] [Range(0f, 1f)] private float boomVolume = 1f;
    [SerializeField] private float fireDuration = 1.4f;
    [SerializeField] private float fireScaleMultiplier = 1.15f;

    private bool hasFractured;
    private Vector3 lastFixedPos;
    private Vector3 trueVelocity;

    private Vector3 initialRootPos;
    private Quaternion initialRootRot;
    private Transform originalFragmentsParent;
    private Vector3 originalFragmentsLocalPos;
    private Quaternion originalFragmentsLocalRot;
    private Vector3 originalFragmentsLocalScale;
    private Vector3[] initialShardLocalPositions;
    private Quaternion[] initialShardLocalRotations;

    private readonly List<Canvas> disabledCanvases = new List<Canvas>();
    private readonly List<Renderer> disabledRenderers = new List<Renderer>();
    private readonly List<MonoBehaviour> disabledHudScripts = new List<MonoBehaviour>();
    private readonly List<GameObject> disabledSceneObjects = new List<GameObject>();
    private DestructionResetRunner resetRunner;

    private void Start()
    {
        Transform root = transform.root;
        lastFixedPos = root.position;
        initialRootPos = root.position;
        initialRootRot = root.rotation;

        RootCollisionRelay relay = root.GetComponent<RootCollisionRelay>();
        if (relay == null) relay = root.gameObject.AddComponent<RootCollisionRelay>();
        relay.trigger = this;

        resetRunner = root.GetComponent<DestructionResetRunner>();
        if (resetRunner == null) resetRunner = root.gameObject.AddComponent<DestructionResetRunner>();
        resetRunner.trigger = this;

        if (fragmentsContainer == null)
        {
            Transform fallback = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == $"{gameObject.name}Fragments")
                {
                    fragmentsContainer = t;
                    break;
                }

                // Aircraft prefab fragment containers may include an airframe suffix
                // and therefore not match the trigger object's name exactly.
                if (fallback == null && t.name.EndsWith("Fragments", System.StringComparison.Ordinal))
                    fallback = t;
            }

            if (fragmentsContainer == null) fragmentsContainer = fallback;
        }

        if (fragmentsContainer != null)
        {
            originalFragmentsParent = fragmentsContainer.parent;
            originalFragmentsLocalPos = fragmentsContainer.localPosition;
            originalFragmentsLocalRot = fragmentsContainer.localRotation;
            originalFragmentsLocalScale = fragmentsContainer.localScale;

            int count = fragmentsContainer.childCount;
            initialShardLocalPositions = new Vector3[count];
            initialShardLocalRotations = new Quaternion[count];

            for (int i = 0; i < count; i++)
            {
                Transform shard = fragmentsContainer.GetChild(i);
                initialShardLocalPositions[i] = shard.localPosition;
                initialShardLocalRotations[i] = shard.localRotation;
            }
        }
    }

    private void FixedUpdate()
    {
        Transform root = transform.root;
        Vector3 delta = root.position - lastFixedPos;
        if (delta.sqrMagnitude > 0.0001f && Time.fixedDeltaTime > 0f)
        {
            trueVelocity = delta / Time.fixedDeltaTime;
        }
        lastFixedPos = root.position;

        if (!hasFractured && trueVelocity.magnitude >= minCrashSpeed)
        {
            Vector3 origin = TryGetComponent<Renderer>(out Renderer r) ? r.bounds.center : root.position;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, groundDetectDistance))
            {
                if (hit.transform.root != root)
                {
                    TriggerDestruction();
                }
            }
        }
    }

    private void Update()
    {
        if (!hasFractured && Keyboard.current != null && Keyboard.current[triggerKey].wasPressedThisFrame)
        {
            TriggerDestruction();
        }
    }

    public bool IsFractured => hasFractured;
    public Key ResetKey => resetKey;

    private void OnCollisionEnter(Collision collision)
    {
        HandleRootCollision(collision);
    }

    public void HandleRootCollision(Collision collision)
    {
        if (hasFractured) return;
        if (collision.transform.root == transform.root) return;

        if (collision.relativeVelocity.magnitude >= minCrashSpeed || trueVelocity.magnitude >= minCrashSpeed)
        {
            TriggerDestruction();
        }
    }

    public void TriggerDestruction()
    {
        if (hasFractured) return;
        hasFractured = true;

        Camera cam = Camera.main;
        Renderer rend = GetComponent<Renderer>();
        Vector3 burstCenter = rend != null ? rend.bounds.center : transform.position;
        float airframeSize = rend != null ? Mathf.Max(4f, rend.bounds.size.magnitude) : 10f;

        Vector3 horizontalVel = trueVelocity;
        horizontalVel.y = Mathf.Max(0f, horizontalVel.y);
        Vector3 baseVelocity = Vector3.ClampMagnitude(horizontalVel, 10f);

        Material baseUrpMat = rend != null ? rend.sharedMaterial : null;

        // 1. Play 2D boom sound at full volume
        if (boomSound != null)
        {
            GameObject audioObj = new GameObject("ExplosionBoomAudio");
            AudioSource src = audioObj.AddComponent<AudioSource>();
            src.clip = boomSound;
            src.volume = boomVolume;
            src.spatialBlend = 0f;
            src.Play();
            Destroy(audioObj, boomSound.length + 0.5f);
        }

        // 2. Spawn your original 3D glowing URP fireball & smoke burst (compact scale, zero square quads)
        SpawnGlowingFireBurst(burstCenter, baseVelocity, baseUrpMat);

        // 3. Activate OpenFracture shards, disable PrefactureInstance freeze scripts, and launch shards
        if (fragmentsContainer != null)
        {
            foreach (MonoBehaviour mb in fragmentsContainer.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb != null) mb.enabled = false;
            }

            fragmentsContainer.gameObject.SetActive(true);
            fragmentsContainer.SetParent(null, true);

            if (resetRunner != null)
            {
                resetRunner.LaunchShards(fragmentsContainer, cam, transform, baseVelocity, airframeSize, outwardSpeed, tumbleSpeed);
            }
        }

        // 4. Disable all extra parts (canopy, cockpit, missiles, HUD, landing gear)
        disabledSceneObjects.Clear();
        disabledCanvases.Clear();
        disabledRenderers.Clear();
        disabledHudScripts.Clear();

        if (extraPartsToHide != null)
        {
            foreach (GameObject part in extraPartsToHide)
            {
                if (part != null && part.activeSelf)
                {
                    part.SetActive(false);
                    disabledSceneObjects.Add(part);
                }
            }
        }

        // 5. Hide Canvas, LineRenderers, CameraPoint overlays, and OnGUI HUD scripts (including green center dot)
        Transform root = transform.root;
        foreach (Canvas c in root.GetComponentsInChildren<Canvas>(true))
        {
            if (c.enabled)
            {
                c.enabled = false;
                disabledCanvases.Add(c);
            }
        }

        foreach (LineRenderer lr in root.GetComponentsInChildren<LineRenderer>(true))
        {
            if (lr.enabled)
            {
                lr.enabled = false;
                disabledRenderers.Add(lr);
            }
        }

        foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || !mb.enabled) continue;
            if (mb == this || mb is DestructionResetRunner || mb is RootCollisionRelay) continue;
            if (mb.GetComponent<Camera>() != null) continue;

            mb.enabled = false;
            disabledHudScripts.Add(mb);
        }

        Transform camPoint = root.Find("CameraPoint");
        if (camPoint != null)
        {
            foreach (Transform child in camPoint.GetComponentsInChildren<Transform>(true))
            {
                if (child == camPoint || child.GetComponent<Camera>() != null) continue;
                if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                    disabledSceneObjects.Add(child.gameObject);
                }
            }
        }

        // Freeze root aircraft physics cleanly while destroyed
        if (root.TryGetComponent<Rigidbody>(out Rigidbody rootRb))
        {
            rootRb.linearVelocity = Vector3.zero;
            rootRb.angularVelocity = Vector3.zero;
            rootRb.isKinematic = true;
        }

        if (autoResetAfterCleanup && resetRunner != null)
        {
            resetRunner.ScheduleReset(debrisLifetime);
        }

        gameObject.SetActive(false);
    }

    public void ResetAircraft()
    {
        hasFractured = false;
        gameObject.SetActive(true);

        if (fragmentsContainer != null)
        {
            for (int i = 0; i < fragmentsContainer.childCount; i++)
            {
                Transform shard = fragmentsContainer.GetChild(i);
                if (shard.TryGetComponent<Rigidbody>(out Rigidbody rb))
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.isKinematic = true;
                }
                if (initialShardLocalPositions != null && i < initialShardLocalPositions.Length)
                {
                    shard.localPosition = initialShardLocalPositions[i];
                    shard.localRotation = initialShardLocalRotations[i];
                }
            }

            fragmentsContainer.SetParent(originalFragmentsParent, false);
            fragmentsContainer.localPosition = originalFragmentsLocalPos;
            fragmentsContainer.localRotation = originalFragmentsLocalRot;
            fragmentsContainer.localScale = originalFragmentsLocalScale;
            fragmentsContainer.gameObject.SetActive(false);
        }

        Transform root = transform.root;
        root.position = initialRootPos;
        root.rotation = initialRootRot;
        lastFixedPos = initialRootPos;
        trueVelocity = Vector3.zero;

        if (root.TryGetComponent<Rigidbody>(out Rigidbody rootRb))
        {
            rootRb.isKinematic = false;
            rootRb.linearVelocity = Vector3.zero;
            rootRb.angularVelocity = Vector3.zero;
        }

        foreach (GameObject obj in disabledSceneObjects)
        {
            if (obj != null) obj.SetActive(true);
        }
        disabledSceneObjects.Clear();

        foreach (Canvas c in disabledCanvases)
        {
            if (c != null) c.enabled = true;
        }
        disabledCanvases.Clear();

        foreach (Renderer r in disabledRenderers)
        {
            if (r != null) r.enabled = true;
        }
        disabledRenderers.Clear();

        foreach (MonoBehaviour mb in disabledHudScripts)
        {
            if (mb != null) mb.enabled = true;
        }
        disabledHudScripts.Clear();
    }

    private void SpawnGlowingFireBurst(Vector3 center, Vector3 velocity, Material templateMat)
    {
        Shader urpLit = templateMat != null ? templateMat.shader : Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        GameObject cloudRoot = new GameObject("ExplosionFireBurst");
        cloudRoot.transform.position = center;

        Color[] fireColors =
        {
            new Color(1f, 0.92f, 0.25f, 1f),
            new Color(1f, 0.45f, 0.05f, 1f),
            new Color(0.85f, 0.16f, 0.02f, 1f),
            new Color(0.22f, 0.22f, 0.22f, 1f)
        };

        for (int i = 0; i < 18; i++)
        {
            GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            puff.transform.SetParent(cloudRoot.transform);
            puff.transform.position = center + Random.insideUnitSphere * 1.1f;
            puff.transform.localScale = Vector3.one * Random.Range(0.75f, 1.45f) * fireScaleMultiplier;
            Destroy(puff.GetComponent<Collider>());

            if (puff.TryGetComponent<Renderer>(out Renderer r))
            {
                Material mat = new Material(urpLit);
                Color c = fireColors[i % fireColors.Length];
                mat.SetColor("_BaseColor", c);
                if (i % fireColors.Length != 3)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * 3.8f);
                }
                r.material = mat;
            }

            ExplosionPuffAnim anim = puff.AddComponent<ExplosionPuffAnim>();
            anim.velocity = velocity * 0.45f + Random.insideUnitSphere * 2.4f;
            anim.lifetime = fireDuration;
        }

        Destroy(cloudRoot, fireDuration);
    }
}

public class DestructionResetRunner : MonoBehaviour
{
    public AircraftDestructionTrigger trigger;

    public void ScheduleReset(float delay)
    {
        CancelInvoke(nameof(DoReset));
        Invoke(nameof(DoReset), delay);
    }

    public void LaunchShards(Transform container, Camera cam, Transform refTransform, Vector3 baseVelocity, float airframeSize, float outwardSpeed, float tumbleSpeed)
    {
        if (container == null) return;

        Vector3 rightAxis = cam != null ? cam.transform.right : refTransform.right;
        Vector3 upAxis = cam != null ? cam.transform.up : refTransform.up;
        Vector3 forwardAxis = cam != null ? cam.transform.forward : refTransform.forward;

        int total = Mathf.Max(1, container.childCount);
        float scaledScatterSpeed = airframeSize * 0.45f * outwardSpeed;
        List<Collider> shardColliders = new List<Collider>();

        for (int i = 0; i < container.childCount; i++)
        {
            Transform shard = container.GetChild(i);
            shard.gameObject.SetActive(true);

            foreach (MonoBehaviour mb in shard.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb != null) mb.enabled = false;
            }

            foreach (Renderer sr in shard.GetComponentsInChildren<Renderer>(true))
            {
                sr.enabled = true;
            }

            foreach (Collider col in shard.GetComponentsInChildren<Collider>(true))
            {
                if (col is MeshCollider mc) mc.convex = true;
                col.enabled = true;
                shardColliders.Add(col);
            }

            Rigidbody rb = shard.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = shard.gameObject.AddComponent<Rigidbody>();
            }

            float angle = (i / (float)total) * Mathf.PI * 2f;
            Vector3 radialDir = (rightAxis * Mathf.Cos(angle) + upAxis * Mathf.Sin(angle)).normalized;
            Vector3 burstDir = (radialDir + forwardAxis * 0.55f + Vector3.up * 0.35f).normalized;

            rb.isKinematic = false;
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.None;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.15f;
            rb.WakeUp();
            rb.linearVelocity = baseVelocity * 0.2f + burstDir * Random.Range(scaledScatterSpeed * 0.75f, scaledScatterSpeed * 1.25f);
            rb.angularVelocity = Random.insideUnitSphere * tumbleSpeed;
        }

        for (int a = 0; a < shardColliders.Count; a++)
        {
            for (int b = a + 1; b < shardColliders.Count; b++)
            {
                Physics.IgnoreCollision(shardColliders[a], shardColliders[b], true);
            }
        }
    }

    private void Update()
    {
        if (trigger != null && trigger.IsFractured && Keyboard.current != null && Keyboard.current[trigger.ResetKey].wasPressedThisFrame)
        {
            CancelInvoke(nameof(DoReset));
            DoReset();
        }
    }

    private void DoReset()
    {
        if (trigger != null)
        {
            trigger.ResetAircraft();
        }
    }
}

public class RootCollisionRelay : MonoBehaviour
{
    public AircraftDestructionTrigger trigger;

    private void OnCollisionEnter(Collision collision)
    {
        if (trigger != null)
        {
            trigger.HandleRootCollision(collision);
        }
    }
}

public class ExplosionPuffAnim : MonoBehaviour
{
    public Vector3 velocity;
    public float lifetime = 1.4f;
    private float elapsed;
    private Vector3 initialScale;

    private void Start()
    {
        initialScale = transform.localScale;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        transform.position += velocity * Time.deltaTime;

        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, lifetime));
        float curve = t < 0.3f
            ? Mathf.Lerp(0.8f, 1.4f, t / 0.3f)
            : Mathf.Lerp(1.4f, 0f, (t - 0.3f) / 0.7f);

        transform.localScale = initialScale * curve;
    }
}
