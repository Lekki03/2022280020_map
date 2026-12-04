using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 잔디 브러쉬: Scene 뷰에서 바닥 위를 드래그하면 잔디가 심어지는 에디터 도구.
// 메뉴 Tools > 잔디 브러쉬 로 연다. 에디터 전용이라 빌드에는 포함되지 않는다.
public class GrassBrushWindow : EditorWindow
{
    private const string ContainerName = "잔디 (브러쉬)";   // 칠한 잔디가 모이는 부모 오브젝트
    private const string DefaultSourceName = "w (1)";        // 기본으로 본뜰 풀
    private const string DefaultFloorName = "바닥 (1)";      // 기본으로 칠할 바닥
    private const string DefaultFloorParent = "a";

    private GameObject source;        // 본뜰 잔디 (씬 오브젝트 또는 프리팹)
    private Collider floor;           // 칠할 바닥
    private bool brushOn;
    private bool eraseMode;
    private float radius = 1f;        // 브러쉬 반지름 (m)
    private int countPerStamp = 5;    // 한 번 찍을 때 심는 개수
    private float minSpacing = 0.25f; // 잔디끼리 최소 간격 (m)
    private float scaleMin = 0.8f;
    private float scaleMax = 1.2f;
    private bool randomRotation = true;
    private float heightOffset;       // 바닥에서 띄우는 높이 (m)

    private Vector3 lastStamp;
    private bool hasLastStamp;

    [MenuItem("Tools/잔디 브러쉬")]
    private static void Open()
    {
        GetWindow<GrassBrushWindow>("잔디 브러쉬");
    }

    private void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        FindDefaults();
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
    }

    // 비어 있는 칸을 이 프로젝트의 기본 오브젝트로 채운다
    private void FindDefaults()
    {
        if (source == null) source = GameObject.Find(DefaultSourceName);

        if (floor == null)
        {
            foreach (Collider c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c.name != DefaultFloorName) continue;
                Transform parent = c.transform.parent;
                if (floor == null || (parent != null && parent.name == DefaultFloorParent))
                    floor = c;   // 같은 이름이 여러 개면 a 아래의 것을 고른다
            }
        }
        UpdateHeightOffset();
    }

    // 본뜰 잔디가 바닥에서 떠 있는 높이를 그대로 따라간다
    private void UpdateHeightOffset()
    {
        if (source == null || floor == null || !source.scene.IsValid()) return;
        Vector3 up = floor.transform.up;
        Ray down = new Ray(source.transform.position + up * 100f, -up);
        if (floor.Raycast(down, out RaycastHit hit, 1000f))
            heightOffset = Vector3.Dot(source.transform.position - hit.point, up);
    }

    private void OnGUI()
    {
        EditorGUI.BeginChangeCheck();
        source = (GameObject)EditorGUILayout.ObjectField("본뜰 잔디", source, typeof(GameObject), true);
        floor = (Collider)EditorGUILayout.ObjectField("칠할 바닥", floor, typeof(Collider), true);
        if (EditorGUI.EndChangeCheck()) UpdateHeightOffset();

        if (GUILayout.Button("선택한 오브젝트를 바닥으로 지정"))
        {
            GameObject sel = Selection.activeGameObject;
            Collider c = (sel != null) ? sel.GetComponent<Collider>() : null;
            if (c != null) { floor = c; UpdateHeightOffset(); }
            else ShowNotification(new GUIContent("콜라이더가 있는 오브젝트를 선택하세요"));
        }

        EditorGUILayout.Space();
        radius = EditorGUILayout.Slider("브러쉬 크기 (m)", radius, 0.1f, 10f);
        countPerStamp = EditorGUILayout.IntSlider("밀도 (한 번에 심는 수)", countPerStamp, 1, 50);
        minSpacing = EditorGUILayout.Slider("최소 간격 (m)", minSpacing, 0f, 2f);
        EditorGUILayout.MinMaxSlider("크기 범위", ref scaleMin, ref scaleMax, 0.2f, 3f);
        EditorGUILayout.LabelField(" ", scaleMin.ToString("0.00") + " ~ " + scaleMax.ToString("0.00") + " 배");
        randomRotation = EditorGUILayout.Toggle("무작위 회전", randomRotation);
        heightOffset = EditorGUILayout.FloatField("바닥에서 띄우기 (m)", heightOffset);

        EditorGUILayout.Space();
        eraseMode = EditorGUILayout.Toggle("지우기 모드", eraseMode);

        bool ready = source != null && floor != null;
        using (new EditorGUI.DisabledScope(!ready))
        {
            Color old = GUI.backgroundColor;
            if (brushOn) GUI.backgroundColor = Color.green;
            if (GUILayout.Button(brushOn ? "브러쉬 켜짐 (눌러서 끄기)" : "브러쉬 켜기", GUILayout.Height(32)))
            {
                brushOn = !brushOn;
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = old;
        }
        if (!ready) brushOn = false;

        EditorGUILayout.HelpBox(
            "브러쉬를 켜고 Scene 뷰에서 바닥 위를 왼쪽 버튼으로 드래그하면 잔디가 심어집니다.\n" +
            "Shift 를 누른 채 드래그하면 지웁니다. (이 브러쉬로 칠한 잔디만 지워집니다)\n" +
            "Ctrl+Z 로 되돌릴 수 있습니다. 칠한 잔디는 \"" + ContainerName + "\" 아래에 모입니다.",
            MessageType.Info);

        Transform container = FindContainer();
        EditorGUILayout.LabelField("칠한 잔디 수", (container != null ? container.childCount : 0).ToString());
    }

    private void OnSceneGUI(SceneView view)
    {
        if (!brushOn || source == null || floor == null) return;

        Event e = Event.current;
        if (e.alt) return;   // Alt 드래그는 화면 회전에 쓰도록 둔다

        // 브러쉬가 켜진 동안에는 클릭으로 오브젝트가 선택되지 않게 한다
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!floor.Raycast(ray, out RaycastHit hit, 100000f)) return;

        bool erasing = eraseMode || e.shift;

        Handles.color = erasing ? new Color(1f, 0.3f, 0.3f) : new Color(0.3f, 1f, 0.3f);
        Handles.DrawWireDisc(hit.point, hit.normal, radius);
        Handles.color = new Color(Handles.color.r, Handles.color.g, Handles.color.b, 0.08f);
        Handles.DrawSolidDisc(hit.point, hit.normal, radius);

        if (e.button == 0 && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
        {
            if (e.type == EventType.MouseDown)
            {
                hasLastStamp = false;
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(erasing ? "잔디 지우기" : "잔디 칠하기");
            }

            // 드래그 중에는 브러쉬가 어느 정도 움직였을 때만 다시 찍는다
            if (!hasLastStamp || Vector3.Distance(lastStamp, hit.point) >= radius * 0.5f)
            {
                if (erasing) Erase(hit.point);
                else Paint(hit);
                lastStamp = hit.point;
                hasLastStamp = true;
                Repaint();
            }
            e.Use();
        }

        if (e.type == EventType.MouseMove) view.Repaint();
    }

    private void Paint(RaycastHit center)
    {
        Transform container = GetOrCreateContainer();
        Vector3 normal = center.normal;
        Vector3 tangent = Vector3.Cross(normal, Vector3.forward);
        if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.Cross(normal, Vector3.right);
        tangent.Normalize();
        Vector3 bitangent = Vector3.Cross(normal, tangent);

        // 간격 검사용: 이미 심어진 잔디 위치
        List<Vector3> placed = new List<Vector3>(container.childCount + countPerStamp);
        foreach (Transform child in container) placed.Add(child.position);

        Vector3 baseScale = source.transform.lossyScale;
        Quaternion baseRotation = source.transform.rotation;
        Vector3 lift = normal * heightOffset;

        for (int i = 0; i < countPerStamp; i++)
        {
            Vector2 r = Random.insideUnitCircle * radius;
            Vector3 above = center.point + tangent * r.x + bitangent * r.y + normal * 1f;

            // 바닥 밖으로 나간 점은 버린다
            if (!floor.Raycast(new Ray(above, -normal), out RaycastHit hit, 5f)) continue;

            Vector3 pos = hit.point + lift;
            if (TooClose(pos, placed)) continue;

            GameObject grass = CreateGrass();
            Undo.RegisterCreatedObjectUndo(grass, "잔디 칠하기");
            grass.name = "잔디";
            grass.SetActive(true);

            Transform t = grass.transform;
            t.SetParent(container, true);
            t.position = pos;
            t.rotation = randomRotation
                ? Quaternion.AngleAxis(Random.Range(0f, 360f), normal) * baseRotation
                : baseRotation;
            t.localScale = baseScale * Random.Range(scaleMin, scaleMax);

            placed.Add(pos);
        }
    }

    private bool TooClose(Vector3 pos, List<Vector3> placed)
    {
        if (minSpacing <= 0f) return false;
        float min2 = minSpacing * minSpacing;
        for (int i = 0; i < placed.Count; i++)
            if ((placed[i] - pos).sqrMagnitude < min2) return true;
        return false;
    }

    private GameObject CreateGrass()
    {
        // 프리팹 에셋이면 프리팹 연결을 유지하고, 씬 오브젝트면 그대로 복제한다
        if (PrefabUtility.IsPartOfPrefabAsset(source))
            return (GameObject)PrefabUtility.InstantiatePrefab(source);
        return Instantiate(source);
    }

    private void Erase(Vector3 center)
    {
        Transform container = FindContainer();
        if (container == null) return;

        float r2 = radius * radius;
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            Transform child = container.GetChild(i);
            if ((child.position - center).sqrMagnitude <= r2)
                Undo.DestroyObjectImmediate(child.gameObject);
        }
    }

    private Transform FindContainer()
    {
        GameObject go = GameObject.Find(ContainerName);
        return (go != null) ? go.transform : null;
    }

    private Transform GetOrCreateContainer()
    {
        Transform t = FindContainer();
        if (t != null) return t;

        GameObject go = new GameObject(ContainerName);
        Undo.RegisterCreatedObjectUndo(go, "잔디 칠하기");
        return go.transform;
    }
}
