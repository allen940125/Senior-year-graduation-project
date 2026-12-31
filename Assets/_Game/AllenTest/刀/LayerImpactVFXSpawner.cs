using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 獨立的 Layer 撞擊特效生成器（不依賴 RammingWeaponBehavior3D）。
/// 可針對不同 Layer 分別設定火花 Prefab、程序化刀光材質、速度門檻與朝向方式。
/// </summary>
public class LayerImpactVFXSpawner : MonoBehaviour
{
    public enum VFXOrientation
    {
        [Tooltip("面向攝影機並對齊揮擊方向（適合 2D/NPR 刀光）")]
        FaceCameraAlongSwing,

        [Tooltip("Z 軸對齊撞擊點表面法線往外噴出（適合粒子火花）")]
        AlignToSurfaceNormal,

        [Tooltip("Z 軸對齊入射速度的鏡面反射方向（適合擦出火星）")]
        AlignToReflection,

        [Tooltip("維持世界預設旋轉（適合無方向性的爆閃或光環）")]
        WorldIdentity
    }

    [Serializable]
    public class LayerImpactRule
    {
        [Tooltip("僅供 Inspector 辨識用的規則名稱（例如：敵人刀光、牆壁火花）")]
        public string ruleName = "Impact Rule";

        [Header("★ 觸發條件")]
        public LayerMask targetLayers;
        public bool triggerOnCollision = true;
        public bool triggerOnTrigger = true;

        [Tooltip("最小撞擊速度門檻（0 = 只要碰到就觸發；建議 1.5 ~ 3 避免輕靠狂噴）")]
        [Min(0f)] public float minImpactSpeed = 1.5f;

        [Tooltip("此規則的獨立冷卻時間（秒），避免單次滑擦或多重 Collider 連噴")]
        [Min(0f)] public float cooldown = 0.08f;

        [Header("★ 特效 A：自訂 Prefab（火花粒子 / 斬擊 Prefab）")]
        public GameObject vfxPrefab;
        public VFXOrientation prefabOrientation = VFXOrientation.AlignToSurfaceNormal;
        [Min(0.05f)] public float prefabLifetime = 1.5f;

        [Header("★ 特效 B：內建程序化刀光（選用，套用 Custom/URP/HitSlash_NPR）")]
        [Tooltip("可單獨使用，也可與上方火花 Prefab 同時疊加觸發")]
        public Material slashMaterial;
        [Min(0.1f)] public float slashLength = 4.5f;
        [Min(0.1f)] public float slashWidth = 1.6f;
        [Min(0.05f)] public float slashDuration = 0.18f;

        [Header("★ 位置與角度微調")]
        [Tooltip("沿法線或朝向鏡頭微偏移，避免特效插進模型被遮擋")]
        public float spawnOffset = 0.15f;
        [Tooltip("隨機旋轉微偏角度（度），讓連擊或連擦更自然")]
        [Range(0f, 180f)] public float randomAngleJitter = 12f;

        [Header("★ 額外事件（選用：接音效 SFX 或震動）")]
        public UnityEvent<Vector3> onImpactTriggered;

        [NonSerialized] public float lastTriggerTime = -999f;
    }

    [Header("★ 來源碰撞體過濾（例如只讓「刀頭 Collider」觸發）")]
    [Tooltip("留空 = 此 Rigidbody 上所有 Collider 都會觸發。\n拖入特定 Collider（例如刀頭）= 實體碰撞時只有指定的 Collider 撞到才會觸發。\n（注意：OnTriggerEnter 因 Unity 限制無法區分哪個子 Collider，若用 Is Trigger 請讓刀頭子物件自帶 Kinematic Rigidbody 並把本腳本掛在該子物件上。）")]
    [SerializeField] private List<Collider> sourceColliders = new List<Collider>();

    [Header("★ 各 Layer 撞擊特效規則")]
    [SerializeField] private List<LayerImpactRule> impactRules = new List<LayerImpactRule>();

    [Header("★ 除錯")]
    [SerializeField] private bool enableDebugLog = false;

    private Rigidbody _rb;
    private Vector3 _prevPosition;
    private Vector3 _trackedVelocity;

    private static Mesh _sharedQuadMesh;
    private static readonly int ProgressID = Shader.PropertyToID("_Progress");

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _prevPosition = transform.position;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt > 0.0001f)
        {
            _trackedVelocity = (transform.position - _prevPosition) / dt;
        }
        _prevPosition = transform.position;
    }

    private void OnCollisionEnter(Collision collision)
    {
        GameObject target = collision.collider.gameObject;
        if (target == gameObject) return;

        // 過濾是否為指定的來源碰撞體（例如刀頭 Collider）
        Collider myCollider = collision.contactCount > 0 ? collision.GetContact(0).thisCollider : null;
        if (sourceColliders.Count > 0 && !sourceColliders.Contains(myCollider))
        {
            if (enableDebugLog)
            {
                Debug.Log($"[LayerImpactVFX] 忽略碰撞：撞到的來源 Collider ({(myCollider != null ? myCollider.name : "null")}) 不在 Source Colliders 清單內。");
            }
            return;
        }

        Vector3 hitPoint = collision.contactCount > 0
            ? collision.GetContact(0).point
            : collision.collider.ClosestPoint(transform.position);

        Vector3 hitNormal = collision.contactCount > 0
            ? collision.GetContact(0).normal
            : (transform.position - hitPoint).normalized;

        Vector3 swingDir = GetCurrentVelocity(target.transform.position, collision.relativeVelocity);
        float impactSpeed = Mathf.Max(collision.relativeVelocity.magnitude, swingDir.magnitude);

        ProcessImpact(target, hitPoint, hitNormal, swingDir, impactSpeed, isTrigger: false);
    }

    private void OnTriggerEnter(Collider other)
    {
        GameObject target = other.gameObject;
        if (target == gameObject) return;

        Vector3 hitPoint = other.ClosestPoint(transform.position);
        Vector3 swingDir = GetCurrentVelocity(target.transform.position, Vector3.zero);
        Vector3 hitNormal = transform.position - hitPoint;
        if (hitNormal.sqrMagnitude < 0.0001f)
        {
            hitNormal = -swingDir;
        }
        hitNormal.Normalize();

        ProcessImpact(target, hitPoint, hitNormal, swingDir, swingDir.magnitude, isTrigger: true);
    }

    private void ProcessImpact(
        GameObject target,
        Vector3 hitPoint,
        Vector3 hitNormal,
        Vector3 swingVelocity,
        float impactSpeed,
        bool isTrigger)
    {
        int targetLayerBit = 1 << target.layer;
        float now = Time.time;

        for (int i = 0; i < impactRules.Count; i++)
        {
            LayerImpactRule rule = impactRules[i];
            if (rule == null) continue;
            if ((rule.targetLayers.value & targetLayerBit) == 0) continue;
            if (isTrigger && !rule.triggerOnTrigger) continue;
            if (!isTrigger && !rule.triggerOnCollision) continue;

            if (impactSpeed < rule.minImpactSpeed)
            {
                if (enableDebugLog)
                {
                    Debug.Log($"[LayerImpactVFX] 規則「{rule.ruleName}」速度不足：{impactSpeed:F2} < {rule.minImpactSpeed:F2}（目標：{target.name}）");
                }
                continue;
            }

            if (now - rule.lastTriggerTime < rule.cooldown) continue;

            rule.lastTriggerTime = now;
            if (enableDebugLog)
            {
                Debug.Log($"[LayerImpactVFX] 觸發規則「{rule.ruleName}」→ 目標：{target.name}，速度：{impactSpeed:F2}，位置：{hitPoint}");
            }
            SpawnRuleEffects(rule, hitPoint, hitNormal, swingVelocity);
            rule.onImpactTriggered?.Invoke(hitPoint);
        }
    }

    private void SpawnRuleEffects(LayerImpactRule rule, Vector3 hitPoint, Vector3 hitNormal, Vector3 swingVelocity)
    {
        Camera cam = Camera.main;
        Vector3 camForward = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 safeNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : -camForward;
        Vector3 safeSwing = swingVelocity.sqrMagnitude > 0.0001f ? swingVelocity.normalized : Vector3.right;

        // 特效 A：自訂 Prefab（火花粒子 / 斬擊 Prefab）
        if (rule.vfxPrefab != null)
        {
            Vector3 prefabPos = rule.prefabOrientation == VFXOrientation.FaceCameraAlongSwing
                ? hitPoint - camForward * rule.spawnOffset
                : hitPoint + safeNormal * rule.spawnOffset;

            Quaternion prefabRot = ComputeOrientation(
                rule.prefabOrientation,
                safeNormal,
                safeSwing,
                camForward,
                rule.randomAngleJitter);

            GameObject fx = Instantiate(rule.vfxPrefab, prefabPos, prefabRot);
            Destroy(fx, rule.prefabLifetime);
        }

        // 特效 B：內建程序化刀光
        if (rule.slashMaterial != null)
        {
            Vector3 slashPos = hitPoint - camForward * rule.spawnOffset;
            Quaternion slashRot = ComputeOrientation(
                VFXOrientation.FaceCameraAlongSwing,
                safeNormal,
                safeSwing,
                camForward,
                rule.randomAngleJitter);

            StartCoroutine(PlayProceduralSlashRoutine(rule, slashPos, slashRot));
        }
    }

    private Quaternion ComputeOrientation(
        VFXOrientation mode,
        Vector3 normal,
        Vector3 swingDir,
        Vector3 camForward,
        float jitterDeg)
    {
        float jitter = jitterDeg > 0f ? UnityEngine.Random.Range(-jitterDeg, jitterDeg) : 0f;

        switch (mode)
        {
            case VFXOrientation.AlignToSurfaceNormal:
                return Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, jitter);

            case VFXOrientation.AlignToReflection:
                Vector3 reflected = Vector3.Reflect(swingDir, normal);
                if (reflected.sqrMagnitude < 0.0001f) reflected = normal;
                return Quaternion.LookRotation(reflected.normalized) * Quaternion.Euler(0f, 0f, jitter);

            case VFXOrientation.WorldIdentity:
                return Quaternion.Euler(0f, 0f, jitter);

            case VFXOrientation.FaceCameraAlongSwing:
            default:
                Vector3 projectedDir = Vector3.ProjectOnPlane(swingDir, camForward);
                if (projectedDir.sqrMagnitude < 0.0001f)
                {
                    Camera cam = Camera.main;
                    projectedDir = cam != null ? cam.transform.right : Vector3.right;
                }
                projectedDir.Normalize();

                Quaternion facingCam = Quaternion.LookRotation(camForward, Vector3.Cross(camForward, projectedDir));
                return facingCam * Quaternion.Euler(0f, 0f, jitter);
        }
    }

    private Vector3 GetCurrentVelocity(Vector3 targetPos, Vector3 fallbackRelativeVel)
    {
        if (_rb != null && !_rb.isKinematic && _rb.linearVelocity.sqrMagnitude > 0.01f)
        {
            return _rb.linearVelocity;
        }
        if (_trackedVelocity.sqrMagnitude > 0.01f)
        {
            return _trackedVelocity;
        }
        if (fallbackRelativeVel.sqrMagnitude > 0.01f)
        {
            return fallbackRelativeVel;
        }
        Vector3 toTarget = targetPos - transform.position;
        return toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.right;
    }

    private IEnumerator PlayProceduralSlashRoutine(LayerImpactRule rule, Vector3 pos, Quaternion rot)
    {
        GameObject slashObj = new GameObject($"ImpactSlash_{rule.ruleName}");
        slashObj.transform.SetPositionAndRotation(pos, rot);

        MeshFilter mf = slashObj.AddComponent<MeshFilter>();
        mf.sharedMesh = GetSharedQuadMesh();

        MeshRenderer mr = slashObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = rule.slashMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        float elapsed = 0f;
        float duration = Mathf.Max(0.05f, rule.slashDuration);

        while (elapsed < duration)
        {
            float t = elapsed / duration;
            float lengthScale = Mathf.Lerp(
                rule.slashLength * 0.55f,
                rule.slashLength * 1.15f,
                1f - Mathf.Pow(1f - t, 3f));

            slashObj.transform.localScale = new Vector3(lengthScale, rule.slashWidth, 1f);
            mpb.SetFloat(ProgressID, t);
            mr.SetPropertyBlock(mpb);

            elapsed += Time.deltaTime;
            yield return null;
        }

        Destroy(slashObj);
    }

    private static Mesh GetSharedQuadMesh()
    {
        if (_sharedQuadMesh != null) return _sharedQuadMesh;

        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
        _sharedQuadMesh = temp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(temp);
        return _sharedQuadMesh;
    }
}