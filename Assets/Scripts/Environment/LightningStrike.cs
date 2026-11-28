using UnityEngine;

/// <summary>
/// 雷暴落雷（B3 规则 3）。
///
/// 节奏：每 interval（15 秒）为"一个时间单位" —— 在地面随机位置生成一个预警标记，
/// 标记持续 warnDuration（5 秒）后闪电劈下；落点半径 strikeRadius 内的玩家立即死亡。
/// 只在雷暴天气运行，其他天气由 WeatherManager 关掉并清掉未完成的预警。
/// </summary>
public class LightningStrike : MonoBehaviour
{
    [Header("节奏")]
    public float interval = 15f;        // 一个时间单位 = 15 秒
    public float warnDuration = 5f;     // 预警标记存在 5 秒

    [Header("落雷")]
    public float strikeRadius = 2.4f;   // 落雷判定半径
    public float arenaRadius = 16f;     // 落点随机范围（地面 50×50 的中心圆内）
    public float damage = 9999f;        // 一击必死（走角色正常死亡流程）

    bool running;
    bool warningActive;

    /// <summary>是否正处于"已出现预警、还没劈下"的状态（HUD 用）</summary>
    public bool WarningActive => warningActive;

    /// <summary>距离落雷还有几秒（没预警时返回 0）</summary>
    public float WarningSeconds => warningActive ? Mathf.Max(0f, strikeTime - Time.time) : 0f;

    float nextStrikeTime;
    float strikeTime;
    Vector3 strikePoint;

    Transform marker;
    Material markerMaterial;
    Transform beacon;
    Material beaconMaterial;

    GameObject boltRoot;
    Light flashLight;
    float hideBoltAt = -1f;

    static readonly Color warnColorA = new Color(1f, 0.30f, 0.05f);
    static readonly Color warnColorB = new Color(1f, 0.92f, 0.25f);

    void Awake()
    {
        BuildMarker();
        BuildBeacon();
    }

    /// <summary>由 WeatherManager 调用：进入 / 离开雷暴</summary>
    public void SetRunning(bool value)
    {
        running = value;

        if (running)
        {
            nextStrikeTime = Time.time + interval;   // 进入雷暴后给一个完整的时间单位缓冲
        }
        else
        {
            CancelCurrentStrike();
            HideBolt();
        }
    }

    /// <summary>切场景时作废当前预警（落点是旧场景的坐标，不能留到新关）</summary>
    public void CancelCurrentStrike()
    {
        warningActive = false;
        if (marker != null) marker.gameObject.SetActive(false);
        if (beacon != null) beacon.gameObject.SetActive(false);
        nextStrikeTime = Time.time + interval;
    }

    void Update()
    {
        if (!running) return;

        PushMarkerPulse();
        if (hideBoltAt > 0f && Time.time >= hideBoltAt) HideBolt();

        if (!warningActive && Time.time >= nextStrikeTime) BeginWarning();
        else if (warningActive && Time.time >= strikeTime) Strike();
    }

    // ============================================================ 预警
    void BeginWarning()
    {
        Vector2 random = Random.insideUnitCircle * arenaRadius;
        strikePoint = new Vector3(random.x, 0f, random.y);

        // 随机落点，刻意避开"永远劈在玩家脚下"，这样玩家还有 5 秒可以跑
        marker.position = strikePoint + Vector3.up * 0.05f;
        marker.gameObject.SetActive(true);

        beacon.position = strikePoint + Vector3.up * 6f;
        beacon.gameObject.SetActive(true);

        strikeTime = Time.time + warnDuration;
        warningActive = true;

        Debug.Log($"[Lightning] 预警：{strikePoint}  {warnDuration} 秒后落雷");
    }

    void PushMarkerPulse()
    {
        if (markerMaterial == null) return;

        float t = Mathf.PingPong(Time.time * 2.2f, 1f);
        Color c = Color.Lerp(warnColorA, warnColorB, t);
        if (markerMaterial.HasProperty("_BaseColor")) markerMaterial.SetColor("_BaseColor", c);
        if (markerMaterial.HasProperty("_Color")) markerMaterial.SetColor("_Color", c);

        // 越接近落雷，光圈收得越紧（视觉上是"倒计时"）
        if (warningActive)
        {
            float k = Mathf.Clamp01((strikeTime - Time.time) / Mathf.Max(0.01f, warnDuration));
            float scale = strikeRadius * 2f * Mathf.Lerp(0.75f, 1f, k);
            marker.localScale = new Vector3(scale, 0.01f, scale);
        }
    }

    // ============================================================ 落雷
    void Strike()
    {
        warningActive = false;
        nextStrikeTime = Time.time + interval;

        marker.gameObject.SetActive(false);
        beacon.gameObject.SetActive(false);

        ShowBolt(strikePoint);
        DamagePlayerAt(strikePoint);
    }

    void DamagePlayerAt(Vector3 point)
    {
        Player player = Object.FindAnyObjectByType<Player>();
        if (player == null) return;
        if (player.CurrentHealth <= 0f) return;              // 已经死了就不再叠加

        Vector3 a = new Vector3(player.transform.position.x, 0f, player.transform.position.z);
        Vector3 b = new Vector3(point.x, 0f, point.z);
        float dist = Vector3.Distance(a, b);

        Debug.Log($"[Lightning] 落雷！与玩家距离 {dist:F2} m（判定半径 {strikeRadius}）");

        if (dist <= strikeRadius) player.TakeDamage(damage);   // 命中 → 立即死亡
    }

    // ============================================================ 视觉
    void BuildMarker()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "LightningMarker";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);

        markerMaterial = CreateUnlitMaterial(warnColorA, "LightningMarkerMat");
        if (markerMaterial != null) go.GetComponent<MeshRenderer>().material = markerMaterial;

        marker = go.transform;
        marker.localScale = new Vector3(strikeRadius * 2f, 0.01f, strikeRadius * 2f);
        marker.gameObject.SetActive(false);
    }

    /// <summary>一根细光柱，让远处也能看出"那儿要落雷了"</summary>
    void BuildBeacon()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "LightningBeacon";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);

        beaconMaterial = CreateUnlitMaterial(new Color(1f, 0.85f, 0.35f), "LightningBeaconMat");
        if (beaconMaterial != null) go.GetComponent<MeshRenderer>().material = beaconMaterial;

        beacon = go.transform;
        beacon.localScale = new Vector3(0.22f, 6f, 0.22f);   // 高 12 米
        beacon.gameObject.SetActive(false);
    }

    void ShowBolt(Vector3 point)
    {
        HideBolt();

        boltRoot = new GameObject("LightningBolt");
        boltRoot.transform.SetParent(transform, false);

        Material boltMat = CreateUnlitMaterial(new Color(1f, 0.97f, 0.82f), "LightningBoltMat");
        if (boltMat == null) boltMat = markerMaterial;

        // 主雷柱
        AddBoltSegment(boltRoot.transform, point + Vector3.up * 20f, 0.38f, 40f, 0f, boltMat);
        // 两条分叉，让闪电不是一根规整的圆柱
        AddBoltSegment(boltRoot.transform, point + Vector3.up * 32f + Vector3.right * 1.6f, 0.16f, 16f, 22f, boltMat);
        AddBoltSegment(boltRoot.transform, point + Vector3.up * 26f + Vector3.forward * 1.4f, 0.14f, 14f, -26f, boltMat);

        // 落点闪光
        GameObject lightGo = new GameObject("LightningFlash");
        lightGo.transform.SetParent(boltRoot.transform, false);
        lightGo.transform.position = point + Vector3.up * 6f;

        flashLight = lightGo.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.color = new Color(0.86f, 0.92f, 1f);
        flashLight.range = 45f;
        flashLight.intensity = 9f;
        flashLight.shadows = LightShadows.None;

        hideBoltAt = Time.time + 0.22f;
    }

    void AddBoltSegment(Transform parent, Vector3 position, float radius, float height, float tiltDegrees, Material mat)
    {
        GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        seg.name = "BoltSegment";
        Destroy(seg.GetComponent<Collider>());
        seg.transform.SetParent(parent, true);
        seg.transform.position = position;
        seg.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        seg.transform.rotation = Quaternion.Euler(0f, 0f, tiltDegrees);
        if (mat != null) seg.GetComponent<MeshRenderer>().material = mat;
    }

    void HideBolt()
    {
        hideBoltAt = -1f;
        if (boltRoot != null)
        {
            Destroy(boltRoot);
            boltRoot = null;
        }
        flashLight = null;
    }

    Material CreateUnlitMaterial(Color color, string name)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            Debug.LogWarning("[Lightning] 找不到 URP Unlit shader，落雷视觉效果会缺失");
            return null;
        }

        Material m = new Material(shader);
        m.name = name;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
        return m;
    }
}
