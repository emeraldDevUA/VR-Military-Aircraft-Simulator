using UnityEngine;
using UnityEngine.InputSystem;

public class AircraftDestructionTrigger : MonoBehaviour
{
    [Header("Trigger")]
    [SerializeField] private Key triggerKey = Key.B;

    [Header("OpenFracture Shards")]
    [SerializeField] private Transform fragmentsContainer;
    [SerializeField] private GameObject[] extraPartsToHide;
    [SerializeField] private float outwardSpeed = 5f;
    [SerializeField] private float tumbleSpeed = 4.5f;
    [SerializeField] private float debrisLifetime = 6f;

    [Header("Boom Sound & Fire")]
    [SerializeField] private AudioClip boomSound;
    [SerializeField] [Range(0f, 1f)] private float boomVolume = 1f;

    private bool hasFractured;
    private Vector3 lastFixedPos;
    private Vector3 trueVelocity;

    private void Start()
    {
        lastFixedPos = transform.root.position;
    }

    private void FixedUpdate()
    {
        Vector3 delta = transform.root.position - lastFixedPos;
        if (delta.sqrMagnitude > 0.0001f && Time.fixedDeltaTime > 0f)
        {
            trueVelocity = delta / Time.fixedDeltaTime;
        }
        lastFixedPos = transform.root.position;
    }

    private void Update()
    {
        if (hasFractured) return;

        if (Keyboard.current != null && Keyboard.current[triggerKey].wasPressedThisFrame)
        {
            TriggerDestruction();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (hasFractured) return;
        if (collision.transform.root == transform.root) return;

        TriggerDestruction();
    }

    public void TriggerDestruction()
    {
        if (hasFractured) return;
        hasFractured = true;

        if (fragmentsContainer == null)
        {
            foreach (Transform t in transform.root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == $"{gameObject.name}Fragments")
                {
                    fragmentsContainer = t;
                    break;
                }
            }
        }

        Camera cam = Camera.main;
        Vector3 burstCenter = TryGetComponent<Renderer>(out Renderer rend)
            ? rend.bounds.center
            : transform.position;

        // Guarantee non-zero forward velocity matching the jet's HUD speed (~260 m/s)
        Vector3 baseVelocity = trueVelocity.sqrMagnitude > 1f
            ? trueVelocity
            : transform.root.forward * 260f;

        Material baseUrpMat = rend != null ? rend.sharedMaterial : null;

        // 1. Play boom audio at camera
        if (boomSound != null)
        {
            Vector3 listenerPos = cam != null ? cam.transform.position : burstCenter;
            AudioSource.PlayClipAtPoint(boomSound, listenerPos, boomVolume);
        }

        // 2. Spawn compact glowing URP fire burst moving at baseVelocity
        SpawnGlowingFireBurst(burstCenter, baseVelocity, cam, baseUrpMat);

        // 3. Activate all 10 OpenFracture shards and keep them flying right in front of the camera
        if (fragmentsContainer != null)
        {
            fragmentsContainer.SetParent(null, true);
            fragmentsContainer.gameObject.SetActive(true);

            Vector3 rightAxis = cam != null ? cam.transform.right : transform.right;
            Vector3 upAxis = cam != null ? cam.transform.up : transform.up;
            Vector3 forwardAxis = cam != null ? cam.transform.forward : transform.forward;

            int index = 0;
            int total = Mathf.Max(1, fragmentsContainer.childCount);

            foreach (Transform shard in fragmentsContainer)
            {
                shard.gameObject.SetActive(true);

                if (shard.TryGetComponent<Collider>(out Collider col))
                {
                    col.enabled = false;
                }

                float angle = (index / (float)total) * Mathf.PI * 2f;
                Vector3 radialDir = (rightAxis * Mathf.Cos(angle) + upAxis * Mathf.Sin(angle)).normalized;
                index++;

                if (shard.TryGetComponent<Rigidbody>(out Rigidbody rb))
                {
                    rb.isKinematic = false;
                    rb.useGravity = false;
                    rb.linearDamping = 0f;
                    rb.angularDamping = 0f;
                    rb.linearVelocity = baseVelocity
                        + forwardAxis * 4f
                        + radialDir * outwardSpeed
                        + Random.insideUnitSphere * 1.2f;
                    rb.angularVelocity = Random.insideUnitSphere * tumbleSpeed;
                }
            }

            Destroy(fragmentsContainer.gameObject, debrisLifetime);
        }

        // 4. Hide canopy, cockpit, rails, and missiles
        if (extraPartsToHide != null)
        {
            foreach (GameObject part in extraPartsToHide)
            {
                if (part != null) part.SetActive(false);
            }
        }

        gameObject.SetActive(false);
    }

    private void SpawnGlowingFireBurst(Vector3 center, Vector3 velocity, Camera cam, Material templateMat)
    {
        Shader urpLit = templateMat != null ? templateMat.shader : Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        GameObject cloudRoot = new GameObject("ExplosionFireBurst");
        cloudRoot.transform.position = center;

        Color[] fireColors =
        {
            new Color(1f, 0.9f, 0.2f, 1f),
            new Color(1f, 0.42f, 0.04f, 1f),
            new Color(0.9f, 0.18f, 0.02f, 1f)
        };

        for (int i = 0; i < 8; i++)
        {
            GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            puff.transform.SetParent(cloudRoot.transform);
            puff.transform.position = center + Random.insideUnitSphere * 1.2f;
            puff.transform.localScale = Vector3.one * Random.Range(0.6f, 1.3f);
            Destroy(puff.GetComponent<Collider>());

            if (puff.TryGetComponent<Renderer>(out Renderer r))
            {
                Material mat = new Material(urpLit);
                Color c = fireColors[i % fireColors.Length];
                mat.SetColor("_BaseColor", c);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * 3.5f);
                r.material = mat;
            }

            ExplosionPuffAnim anim = puff.AddComponent<ExplosionPuffAnim>();
            anim.velocity = velocity + Random.insideUnitSphere * 4f + (cam != null ? cam.transform.forward * 3f : Vector3.zero);
            anim.expandRate = Random.Range(3f, 5f);
        }

        Destroy(cloudRoot, 0.3f);
    }
}

public class ExplosionPuffAnim : MonoBehaviour
{
    public Vector3 velocity;
    public float expandRate = 4f;

    private void Update()
    {
        transform.position += velocity * Time.deltaTime;
        transform.localScale += Vector3.one * (expandRate * Time.deltaTime);
    }
}