using System.Collections;
using UnityEngine;

public abstract class LayoutApplierBase : MonoBehaviour
{
    public abstract IEnumerator ApplyLayout(float ceilingHeight, float aisleWidth);
}
