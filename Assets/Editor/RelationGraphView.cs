using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

// GraphView that can render:
// 1) Scene relations: GameObject -> Component(MonoBehaviour) -> referenced objects (GameObject/Component only)
// 2) Script dependencies: Script(Type) -> Script(Type) via field type references
public class RelationGraphView : GraphView
{
    private readonly Dictionary<Type, Nodes.ScriptNode> _scriptNodes = new();
    private readonly Dictionary<GameObject, Nodes.GameObjectNode> _goNodes = new();
    private readonly Dictionary<MonoBehaviour, Nodes.ComponentNode> _compNodes = new();

    // simple layout cursors
    private float _cursorX;
    private float _cursorY;

    public RelationGraphView()
    {
        name = "RelationGraphView";
        style.flexGrow = 1;

        // Basic UX
        SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
        this.AddManipulator(new ContentDragger());
        this.AddManipulator(new SelectionDragger());
        this.AddManipulator(new RectangleSelector());
        this.AddManipulator(new ClickSelector());

        // Grid background
        var grid = new GridBackground();
        Insert(0, grid);
        grid.StretchToParentSize();

        // Some spacing defaults
        _cursorX = 40f;
        _cursorY = 40f;
    }

    public void ClearGraph()
    {
        // Remove all graph elements (nodes/edges/groups/notes)
        DeleteElements(graphElements.ToList());

        _scriptNodes.Clear();
        _goNodes.Clear();
        _compNodes.Clear();

        _cursorX = 40f;
        _cursorY = 40f;
    }

    //public void FrameAll()
    //{
    //    // GraphView has FrameAll() extension in some versions; otherwise use FrameSelection().
    //    // We'll try to frame all nodes by selecting them temporarily.
    //    var nodes = this.nodes.ToList();
    //    if (nodes.Count == 0) return;

    //    ClearSelection();
    //    foreach (var n in nodes) AddToSelection(n);
    //    FrameSelection();
    //    ClearSelection();
    //}

    // ---------------------------------------------------------------------
    // Build: Scene relations (GameObject–Component–SerializedField references)
    // ---------------------------------------------------------------------
    public void BuildSceneRelations()
    {
        ResetLayoutCursor(40f, 40f);

        var monos = FindSceneMonoBehaviours();
        if (monos.Count == 0)
        {
            Debug.LogWarning("[RelationGraph] No scene MonoBehaviours found (or all filtered out).");
            return;
        }

        // 1) Create GO + Component nodes, connect GO -> Component, and Component -> ScriptType node (optional)
        foreach (var mb in monos)
        {
            var go = mb.gameObject;
            var goNode = GetOrCreateGameObjectNode(go);
            var compNode = GetOrCreateComponentNode(mb);

            CreateEdge(goNode.Out, compNode.In, isDashed: false);

            // Connect Component instance to its script type node for a unified view when "Both"
            var scriptNode = GetOrCreateScriptNode(mb.GetType());
            CreateEdge(compNode.Out, scriptNode.In, isDashed: true);
        }

        // 2) For each component, scan serialized references and connect Component -> Target (GO/Component)
        int skippedNonSceneTargets = 0;
        int createdRefEdges = 0;

        foreach (var mb in monos)
        {
            var fromNode = GetOrCreateComponentNode(mb);

            var so = new SerializedObject(mb);
            var it = so.GetIterator();

            // NextVisible(true) includes script field; we skip m_Script and other internal fields.
            while (it.NextVisible(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference)
                    continue;

                // Skip internal script reference
                if (it.name == "m_Script")
                    continue;

                var target = it.objectReferenceValue;
                if (target == null)
                    continue;

                if (TryGetSceneTargetNode(target, out var targetNode))
                {
                    // Edge from component -> referenced target
                    CreateEdge(fromNode.Out, GetInPort(targetNode), isDashed: false);
                    createdRefEdges++;
                }
                else
                {
                    skippedNonSceneTargets++;
                }
            }
        }

        Debug.Log($"[RelationGraph] Scene graph built. Components={monos.Count}, RefEdges={createdRefEdges}, SkippedNonSceneTargets={skippedNonSceneTargets}");
    }

    private static List<MonoBehaviour> FindSceneMonoBehaviours()
    {
        // Resources.FindObjectsOfTypeAll finds assets/prefabs too; filter them out.
        var all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
        var result = new List<MonoBehaviour>(all.Length);

        foreach (var mb in all)
        {
            if (mb == null) continue;

            // Exclude assets/prefabs
            if (EditorUtility.IsPersistent(mb)) continue;

            var go = mb.gameObject;
            if (go == null) continue;

            var scene = go.scene;
            if (!scene.IsValid() || !scene.isLoaded) continue;

            // Exclude objects hidden in hierarchy (optional; comment out if you want them)
            if ((go.hideFlags & HideFlags.HideInHierarchy) != 0) continue;

            result.Add(mb);
        }

        return result;
    }

    private bool TryGetSceneTargetNode(UnityEngine.Object target, out Node node)
    {
        node = null;

        // If reference is a Component, connect to that ComponentNode
        if (target is Component c)
        {
            var mb = c as MonoBehaviour;
            if (mb != null)
            {
                node = GetOrCreateComponentNode(mb);
                return true;
            }

            // Non-MonoBehaviour Component (e.g., Transform): connect to its GameObject instead
            if (c.gameObject != null)
            {
                node = GetOrCreateGameObjectNode(c.gameObject);
                return true;
            }
        }

        // If reference is a GameObject, connect to GameObjectNode
        if (target is GameObject go)
        {
            node = GetOrCreateGameObjectNode(go);
            return true;
        }

        // Everything else (ScriptableObject, Materials, Prefabs, etc.) is out-of-scope for this 3-node set
        return false;
    }

    // ---------------------------------------------------------------------
    // Build: Script dependencies (Type -> Type via field type references)
    // ---------------------------------------------------------------------
    public void BuildScriptDependencies()
    {
        ResetLayoutCursor(900f, 40f); // separate column from scene nodes

        var scriptTypes = TypeCache.GetTypesDerivedFrom<MonoBehaviour>()
            .Where(t => t != null && !t.IsAbstract)
            .OrderBy(t => t.Name)
            .ToList();

        if (scriptTypes.Count == 0)
        {
            Debug.LogWarning("[RelationGraph] No MonoBehaviour-derived script types found.");
            return;
        }

        // Create nodes first
        foreach (var t in scriptTypes)
            GetOrCreateScriptNode(t);

        int edgeCount = 0;

        // Create edges based on field types (instance fields only)
        foreach (var src in scriptTypes)
        {
            var fields = src.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            foreach (var f in fields)
            {
                var dstType = f.FieldType;
                if (dstType == null) continue;

                // Direct MonoBehaviour field
                if (typeof(MonoBehaviour).IsAssignableFrom(dstType))
                {
                    // Only connect to script types that are MonoBehaviour (and exist as nodes)
                    if (!_scriptNodes.ContainsKey(dstType))
                        continue;

                    var srcNode = GetOrCreateScriptNode(src);
                    var dstNode = GetOrCreateScriptNode(dstType);

                    CreateEdge(srcNode.Out, dstNode.In, isDashed: true);
                    edgeCount++;
                    continue;
                }

                // Array or generic collections (very common in Unity)
                var elementType = TryGetElementType(dstType);
                if (elementType != null && typeof(MonoBehaviour).IsAssignableFrom(elementType))
                {
                    if (!_scriptNodes.ContainsKey(elementType))
                        continue;

                    var srcNode = GetOrCreateScriptNode(src);
                    var dstNode = GetOrCreateScriptNode(elementType);

                    CreateEdge(srcNode.Out, dstNode.In, isDashed: true);
                    edgeCount++;
                }
            }
        }

        Debug.Log($"[RelationGraph] Script dependency graph built. Types={scriptTypes.Count}, Edges={edgeCount}");
    }

    private static Type TryGetElementType(Type t)
    {
        if (t.IsArray) return t.GetElementType();

        if (t.IsGenericType)
        {
            var args = t.GetGenericArguments();
            if (args.Length == 1) return args[0];
        }

        return null;
    }

    // ---------------------------------------------------------------------
    // Node factories + layout
    // ---------------------------------------------------------------------
    private void ResetLayoutCursor(float x, float y)
    {
        _cursorX = x;
        _cursorY = y;
    }

    private Rect NextRect(float width = 260f, float height = 120f)
    {
        var rect = new Rect(_cursorX, _cursorY, width, height);

        // simple flow layout
        _cursorY += height + 30f;
        if (_cursorY > 1200f)
        {
            _cursorY = 40f;
            _cursorX += width + 80f;
        }

        return rect;
    }

    private Nodes.GameObjectNode GetOrCreateGameObjectNode(GameObject go)
    {
        if (_goNodes.TryGetValue(go, out var existing))
            return existing;

        var node = new Nodes.GameObjectNode(go);
        node.SetPosition(NextRect(300f, 120f));
        AddElement(node);

        _goNodes[go] = node;
        return node;
    }

    private Nodes.ComponentNode GetOrCreateComponentNode(MonoBehaviour mb)
    {
        if (_compNodes.TryGetValue(mb, out var existing))
            return existing;

        var node = new Nodes.ComponentNode(mb);
        node.SetPosition(NextRect(320f, 120f));
        AddElement(node);

        _compNodes[mb] = node;
        return node;
    }

    private Nodes.ScriptNode GetOrCreateScriptNode(Type t)
    {
        if (_scriptNodes.TryGetValue(t, out var existing))
            return existing;

        var node = new Nodes.ScriptNode(t);
        node.SetPosition(NextRect(320f, 120f));
        AddElement(node);

        _scriptNodes[t] = node;
        return node;
    }

    private void CreateEdge(Port output, Port input, bool isDashed)
    {
        if (output == null || input == null) return;

        var edge = new Edge
        {
            output = output,
            input = input
        };

        edge.output.Connect(edge);
        edge.input.Connect(edge);

        if (isDashed)
        {
            // GraphView edges are UIElements; dashed is a style trick.
            // Not all Unity versions support border styles consistently, but this works in many.
            edge.AddToClassList("relation-edge-dashed");
        }

        AddElement(edge);
    }

    private static Port GetInPort(Node node)
    {
        return node switch
        {
            Nodes.GameObjectNode go => go.In,
            Nodes.ComponentNode co => co.In,
            Nodes.ScriptNode sc => sc.In,
            _ => null
        };
    }

    private static Port GetOutPort(Node node)
    {
        return node switch
        {
            Nodes.GameObjectNode go => go.Out,
            Nodes.ComponentNode co => co.Out,
            Nodes.ScriptNode sc => sc.Out,
            _ => null
        };
    }

}