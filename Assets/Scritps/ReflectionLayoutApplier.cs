using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

public class ReflectionLayoutApplier : LayoutApplierBase
{
    [Header("Target that owns layout params")]
    public Component target;

    [Tooltip("예: aisleWidth / coldAisleWidth / hotAisleWidth 등 실제 필드명")]
    public string aisleWidthMemberName = "aisleWidth";

    [Tooltip("예: ceilingHeight / roomHeight / Hz 등 실제 필드명")]
    public string ceilingHeightMemberName = "ceilingHeight";

    [Header("Rebuild hook (optional)")]
    public bool callRebuildMethod = true;
    public string rebuildMethodName = "Regenerate";

    [Header("Settle")]
    public int settleFrames = 1;
    public int settleFixedUpdates = 1;

    public override IEnumerator ApplyLayout(float ceilingHeight, float aisleWidth)
    {
        if (target == null)
        {
            Debug.LogError("ReflectionLayoutApplier: target is null");
            yield break;
        }

        SetMember(target, ceilingHeightMemberName, ceilingHeight);
        SetMember(target, aisleWidthMemberName, aisleWidth);

        if (callRebuildMethod && !string.IsNullOrEmpty(rebuildMethodName))
            InvokeNoArgMethod(target, rebuildMethodName);

        for (int i = 0; i < settleFrames; i++) yield return null;
        for (int i = 0; i < settleFixedUpdates; i++) yield return new WaitForFixedUpdate();
    }

    private static void SetMember(Component obj, string name, float value)
    {
        var t = obj.GetType();
        const BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // field
        var f = t.GetField(name, bf);
        if (f != null && (f.FieldType == typeof(float) || f.FieldType == typeof(int)))
        {
            if (f.FieldType == typeof(int)) f.SetValue(obj, Mathf.RoundToInt(value));
            else f.SetValue(obj, value);
            return;
        }

        // property
        var p = t.GetProperty(name, bf);
        if (p != null && p.CanWrite && (p.PropertyType == typeof(float) || p.PropertyType == typeof(int)))
        {
            if (p.PropertyType == typeof(int)) p.SetValue(obj, Mathf.RoundToInt(value));
            else p.SetValue(obj, value);
            return;
        }

        Debug.LogWarning($"ReflectionLayoutApplier: member '{name}' not found on {t.Name}");
    }

    private static void InvokeNoArgMethod(Component obj, string name)
    {
        var t = obj.GetType();
        const BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        var m = t.GetMethod(name, bf, null, Type.EmptyTypes, null);
        if (m == null)
        {
            Debug.LogWarning($"ReflectionLayoutApplier: method '{name}()' not found on {t.Name}");
            return;
        }

        m.Invoke(obj, null);
    }
}
