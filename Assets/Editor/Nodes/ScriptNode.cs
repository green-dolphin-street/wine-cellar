using UnityEditor;   // ✅ 추가
using System;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Nodes
{
    public class ScriptNode : Node
    {
        public Type ScriptType { get; }
        public Port In { get; private set; }
        public Port Out { get; private set; }

        public ScriptNode(Type type)
        {
            ScriptType = type;
            title = type != null ? type.Name : "UnknownScript";

            // Ports
            In = CreatePort(Direction.Input);
            In.portName = "In";
            inputContainer.Add(In);

            Out = CreatePort(Direction.Output);
            Out.portName = "Out";
            outputContainer.Add(Out);

            // Color/style
            mainContainer.style.backgroundColor = new StyleColor(new Color(0.28f, 0.28f, 0.28f));
            titleContainer.style.backgroundColor = new StyleColor(new Color(0.18f, 0.18f, 0.18f));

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
