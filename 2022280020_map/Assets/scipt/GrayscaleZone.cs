using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// 플레이어가 이 오브젝트의 박스 안에 들어오면 화면이 흑백으로 바뀌는 구역.
// 이름이 "col_3" 인 오브젝트에는 씬이 열릴 때 자동으로 붙는다.
// 다른 오브젝트에 쓰고 싶으면 인스펙터에서 직접 Add Component 하면 된다.
public class GrayscaleZone : MonoBehaviour
{
    public float fadeTime = 0.25f;   // 흑백으로 바뀌는 데 걸리는 시간(초)
    public bool hideMesh = true;     // 플레이 중 큐브 숨김

    private const string AutoTargetName = "col_3";

    private Transform player;
    private Volume volume;           // 채도를 0 으로 만드는 전역 볼륨
    private VolumeProfile profile;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        GameObject target = GameObject.Find(AutoTargetName);
        if (target != null && target.GetComponent<GrayscaleZone>() == null)
            target.AddComponent<GrayscaleZone>();
    }

    private void Start()
    {
        // 막힌 벽이면 안으로 들어갈 수 없으므로 통과 가능한 트리거로 바꾼다
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;

        MeshRenderer mesh = GetComponent<MeshRenderer>();
        if (hideMesh && mesh != null) mesh.enabled = false;

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p != null) player = p.transform;

        // 흑백 필터: 채도 -100 짜리 전역 볼륨을 만들고 weight 로 켜고 끈다
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        ColorAdjustments color = profile.Add<ColorAdjustments>();
        color.saturation.Override(-100f);

        GameObject go = new GameObject("Grayscale Volume");
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;      // 기존 Global Volume 보다 우선
        volume.weight = 0f;
        volume.profile = profile;

        // 카메라의 Post Processing 이 꺼져 있으면 필터가 보이지 않는다
        if (Camera.main != null)
            Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing = true;
    }

    private void Update()
    {
        float target = PlayerInside() ? 1f : 0f;
        float step = (fadeTime <= 0f) ? 1f : Time.deltaTime / fadeTime;
        volume.weight = Mathf.MoveTowards(volume.weight, target, step);
    }

    // 큐브 기준 좌표에서 -0.5 ~ 0.5 안이면 박스 안쪽 (크기·회전·음수 스케일과 무관)
    private bool PlayerInside()
    {
        if (player == null) return false;
        Vector3 local = transform.InverseTransformPoint(player.position);
        return Mathf.Abs(local.x) <= 0.5f
            && Mathf.Abs(local.y) <= 0.5f
            && Mathf.Abs(local.z) <= 0.5f;
    }

    private void OnDestroy()
    {
        if (profile != null) Destroy(profile);
    }
}
