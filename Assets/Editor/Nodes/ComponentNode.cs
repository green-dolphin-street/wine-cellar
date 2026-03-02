using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Nodes
{
    public class ComponentNode : Node
    {
        public MonoBehaviour Component { get; }
        public Port In { get; private set; }
        public Port Out { get; private set; }

        public ComponentNode(MonoBehaviour mb)
        {
            Component = mb;
            title = mb != null ? mb.GetType().Name : "MissingComponent";

            In = CreatePort(Direction.Input);
            In.portName = "In";
            inputContainer.Add(In);

            Out = CreatePort(Direction.Output);
            Out.portName = "Out";
            outputContainer.Add(Out);

            // Subtitle (GameObject name)
            var subtitle = new Label(mb != null && mb.gameObject != null ? mb.gameObject.name : "(no GameObject)");
            subtitle.style.unityFontStyleAndWeight = FontStyle.Italic;
            extensionContainer.Add(subtitle);

            // Color/style
            mainContainer.style.backgroundColor = new StyleColor(new Color(0.22f, 0.55f, 0.28f));
            titleContainer.style.backgroundColor = new StyleColor(new Color(0.16f, 0.40f, 0.20f));

            RegisterCallback<MouseDownEvent>(evt =>
            {
                if (evt.clickCount == 2 && Component != null)
                {
                    Selection.activeObject = Component;
                    EditorGUIUtility.PingObject(Component);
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
