using UnityEditor;   // ✅ 추가
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Nodes
{
    public class GameObjectNode : Node
    {
        public GameObject Target { get; }
        public Port In { get; private set; }
        public Port Out { get; private set; }

        public GameObjectNode(GameObject go)
        {
            Target = go;
            title = go != null ? go.name : "MissingGameObject";

            In = CreatePort(Direction.Input);
            In.portName = "In";
            inputContainer.Add(In);

            Out = CreatePort(Direction.Output);
            Out.portName = "Out";
            outputContainer.Add(Out);

            // Color/style
            mainContainer.style.backgroundColor = new StyleColor(new Color(0.18f, 0.35f, 0.70f));
            titleContainer.style.backgroundColor = new StyleColor(new Color(0.12f, 0.25f, 0.55f));

            // Convenience: double-click focuses object
            RegisterCallback<MouseDownEvent>(evt =>
            {
                if (evt.clickCount == 2 && Target != null)
                {
                    Selection.activeObject = Target;
                    EditorGUIUtility.PingObject(Target);
                }
            });

            RefreshExpandedState();
            RefreshPorts();
        }

        private Port CreatePort(Direction direction)
        {
            return Port.Create<Edge>(
                orientation: Orientation.Horizontal,
                direction: direction,
                capacity: Port.Capacity.Multi,
                type: typeof(bool)
            );
        }
    }
}
