using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public class RelationGraphWindow : EditorWindow
{
    private RelationGraphView _graphView;
    private Label _status;

    [MenuItem("Tools/Relation Graph")]
    public static void Open()
    {
        var wnd = GetWindow<RelationGraphWindow>();
        wnd.titleContent = new GUIContent("Relation Graph");
        wnd.Show();
    }

    // Unity 2021+ / Unity 6에서 UI Toolkit은 CreateGUI()가 가장 안정적입니다.
    public void CreateGUI()
    {
        rootVisualElement.Clear();
        rootVisualElement.style.flexGrow = 1;

        // --- Top bar (no Toolbar class; pure VisualElement) ---
        var top = new VisualElement();
        top.style.flexDirection = FlexDirection.Row;
        top.style.paddingLeft = 6;
        top.style.paddingRight = 6;
        top.style.paddingTop = 6;
        top.style.paddingBottom = 6;
        top.style.alignItems = Align.Center;

        Button MakeBtn(string text, System.Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.style.marginRight = 6;
            return b;
        }

        _status = new Label("Ready");
        _status.style.unityTextAlign = TextAnchor.MiddleLeft;
        _status.style.flexGrow = 1;

        // GraphView
        _graphView = new RelationGraphView();
        _graphView.StretchToParentSize();

        top.Add(MakeBtn("Clear", () =>
        {
            _graphView.ClearGraph();
            _status.text = "Cleared";
        }));

        top.Add(MakeBtn("Scene Relations", () =>
        {
            _graphView.ClearGraph();
            _graphView.BuildSceneRelations();
            _graphView.FrameAll(); // GraphView 기본 메서드
            _status.text = "Scene relations built (check Console for counts)";
        }));

        top.Add(MakeBtn("Script Dependencies", () =>
        {
            _graphView.ClearGraph();
            _graphView.BuildScriptDependencies();
            _graphView.FrameAll();
            _status.text = "Script dependencies built (check Console for counts)";
        }));

        top.Add(MakeBtn("Both", () =>
        {
            _graphView.ClearGraph();
            _graphView.BuildSceneRelations();
            _graphView.BuildScriptDependencies();
            _graphView.FrameAll();
            _status.text = "Both built (check Console for counts)";
        }));

        top.Add(MakeBtn("Frame All", () =>
        {
            _graphView.FrameAll();
            _status.text = "Framed";
        }));

        top.Add(_status);

        // Layout: top bar + graph view
        rootVisualElement.Add(top);
        rootVisualElement.Add(_graphView);

        // --- Auto build once on open (so user immediately sees something) ---
        // DelayCall로 한 프레임 뒤에 실행 (GraphView 레이아웃 안정화)
        EditorApplication.delayCall += () =>
        {
            if (_graphView == null) return;
            _graphView.ClearGraph();
            _graphView.BuildSceneRelations();
            _graphView.FrameAll();
            _status.text = "Auto-built Scene Relations (check Console)";
        };
    }
}
