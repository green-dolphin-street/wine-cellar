using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

/// Applies (ceilingHeight, aisleWidth) across multiple procedural components.
/// - roomGenerator: ceiling height
/// - rackPlacer: sets BOTH coldAisleWidth and hotAisleWidth to the same aisleWidth
/// - rebuild order: room -> racks -> transceivers -> IRS
public class RWineMultiLayoutApplier : LayoutApplierBase
{
    [Header("Targets (scripts/components, not Transforms)")]
    public MonoBehaviour roomGenerator;        // e.g., ProceduralRoomGenerator on MachineRoom
    public MonoBehaviour rackPlacer;           // ProceduralRackPlacer on Racks
    public MonoBehaviour transceiverPlacer;    // ProceduralTransceiverPlacer on Transceivers (optional)
    public MonoBehaviour irsPlacer;            // ProceduralIRSPlacer on IRS_Arrays (optional)

    [Header("Member names (CODE identifiers)")]
    public string ceilingHeightMemberName = "ceilingHeight";

    // Hot/Cold aisles are separate in ProceduralRackPlacer
    public string coldAisleWidthMemberName = "coldAisleWidth";
    public string hotAisleWidthMemberName = "hotAisleWidth";

    [Header("Rebuild method names")]
    public bool callRebuildMethods = true;

    public string roomRebuildMethodName = "Regenerate";     // adjust to your room generator script
    public string rackRebuildMethodName = "GenerateRacks";  // <-- IMPORTANT (matches your code)
    public string transceiverRebuildMethodName = "Regenerate"; // or SetDirty/Generate... depending on your script
    public string irsRebuildMethodName = "Regenerate";         // depends on your IRS placer script

    [Header("Settle / Sync")]
    public int settleFrames = 1;
    public int settleFixedUpdates = 2;

    public override IEnumerator ApplyLayout(float ceilingHeight, float aisleWidth)
    {
        if (roomGenerator == null || rackPlacer == null)
        {
            Debug.LogError("RWineMultiLayoutApplier: roomGenerator and rackPlacer are required.");
            yield break;
        }

        // 1) Set parameters
        SetFloatMember(roomGenerator, ceilingHeightMemberName, ceilingHeight);

        // Set BOTH aisle widths to the same value
        SetFloatMember(rackPlacer, coldAisleWidthMemberName, aisleWidth);
        SetFloatMember(rackPlacer, hotAisleWidthMemberName, aisleWidth);

        // 2) Rebuild
        if (callRebuildMethods)
        {
            InvokeNoArg(roomGenerator, roomRebuildMethodName);
            InvokeNoArg(rackPlacer, rackRebuildMethodName);

            if (transceiverPlacer != null) InvokeNoArg(transceiverPlacer, transceiverRebuildMethodName);
            if (irsPlacer != null) InvokeNoArg(irsPlacer, irsRebuildMethodName);
        }

        // 3) Let Unity/Physics catch up
        for (int i = 0; i < settleFrames; i++) yield return null;

        Physics.SyncTransforms();
        for (int i = 0; i < settleFixedUpdates; i++) yield return new WaitForFixedUpdate();
    }

    // ----------------- Reflection helpers -----------------
    private static void SetFloatMember(MonoBehaviour target, string memberName, float value)
    {
        if (target == null || string.IsNullOrEmpty(memberName)) return;

        const BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var t = target.GetType();

        var f = t.GetField(memberName, bf);
        if (f != null)
        {
            if (f.FieldType == typeof(float)) { f.SetValue(target, value); return; }
            if (f.FieldType == typeof(int)) { f.SetValue(target, Mathf.RoundToInt(value)); return; }
        }

        var p = t.GetProperty(memberName, bf);
        if (p != null && p.CanWrite)
        {
            if (p.PropertyType == typeof(float)) { p.SetValue(target, value); return; }
            if (p.PropertyType == typeof(int)) { p.SetValue(target, Mathf.RoundToInt(value)); return; }
        }

        Debug.LogWarning($"RWineMultiLayoutApplier: member '{memberName}' not found on {t.Name}");
    }

    private static void InvokeNoArg(MonoBehaviour target, string methodName)
    {
        if (target == null || string.IsNullOrEmpty(methodName)) return;

        const BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var t = target.GetType();

        var m = t.GetMethod(methodName, bf, null, Type.EmptyTypes, null);
        if (m == null)
        {
            Debug.LogWarning($"RWineMultiLayoutApplier: method '{methodName}()' not found on {t.Name}");
            return;
        }
        m.Invoke(target, null);
    }
}
