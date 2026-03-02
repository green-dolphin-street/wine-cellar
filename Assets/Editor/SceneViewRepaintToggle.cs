#if UNITY_EDITOR
using UnityEditor;

[InitializeOnLoad]
public static class SceneViewRepaintToggle
{
    const string PrefKey = "SWEEP_DISABLE_SCENEVIEW_AUTOREPAINT";
    const string MenuRoot = "Tools/Perf/Scene View/";

    static bool Disabled
    {
        get => EditorPrefs.GetBool(PrefKey, false);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static double _nextApply;

    static SceneViewRepaintToggle()
    {
        EditorApplication.update += OnUpdate;
        Apply();
    }

    [MenuItem(MenuRoot + "Disable Auto Repaint")]
    static void Disable() { Disabled = true; Apply(); }

    [MenuItem(MenuRoot + "Enable Auto Repaint")]
    static void Enable() { Disabled = false; Apply(); }

    [MenuItem(MenuRoot + "Repaint Now %#r")] // Ctrl/Cmd+Shift+R
    static void RepaintNow() => SceneView.RepaintAll();

    static void OnUpdate()
    {
        // 도킹/포커스 변화로 SceneView 인스턴스가 바뀌는 경우가 있어 주기적으로 재적용
        if (EditorApplication.timeSinceStartup < _nextApply) return;
        _nextApply = EditorApplication.timeSinceStartup + 1.0;
        Apply();
    }

    static void Apply()
    {
        foreach (SceneView sv in SceneView.sceneViews)
        {
            if (sv == null) continue;

            // 핵심: 씬 변경에 의해 Scene 뷰가 자동으로 매 프레임 갱신되는 것을 차단
            sv.autoRepaintOnSceneChange = !Disabled;
        }
    }
}
#endif
