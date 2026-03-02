using UnityEngine;

/// <summary>
/// Represents a single Gaussian FSO link.
/// This script handles the physics (collider) and visuals (line renderer)
/// for one beam, and detects blockage.
/// </summary>
[RequireComponent(typeof(GaussianBeamCollider))]
[RequireComponent(typeof(LineRenderer))]
public class GaussianBeam : MonoBehaviour
{
    [Header("Link Status")]
    [SerializeField] private bool isBlocked = false;
    [SerializeField] private Collider blockingObject = null;

    private Transform receiverRoot;
    private Transform transmitterRoot;
    private GaussianBeamCollider beamCollider;
    private LineRenderer lineRenderer;
    // IMPORTANT:
    // - Creating a new Material per beam (new Material(lineRenderer.material)) leaks native memory
    //   and causes huge frame spikes during large sweeps.
    // - Prefer LineRenderer's per-instance colors or MaterialPropertyBlock.
    private Color defaultStartColor;
    private Color defaultEndColor;

    private float beamWaist_w0;
    private float wavelength_lambda;
    private float linkDistance;

    public LayerMask lensMask;  // Inspector에서 Lens 레이어만 체크

    void Awake()
    {
        // Get the components that MUST exist on this prefab
        beamCollider = GetComponent<GaussianBeamCollider>();
        lineRenderer = GetComponent<LineRenderer>();

        // Cache default colors (per renderer instance, no material instancing)
        defaultStartColor = lineRenderer.startColor;
        defaultEndColor = lineRenderer.endColor;
    }

    /// <summary>
    /// Initializes beam instance with parameters from FSOLinkManager.
    /// </summary>
    public void Initialize(Vector3 startPos, Vector3 endPos, Transform txRoot, Transform rxRoot, float waist, float wavelength)
    {
        this.receiverRoot = rxRoot;
        this.transmitterRoot = txRoot;
        this.beamWaist_w0 = waist;
        this.wavelength_lambda = wavelength;

        // --- 1. Position and Aim the Beam ---
        linkDistance = Vector3.Distance(startPos, endPos);

        transform.position = startPos;
        transform.LookAt(endPos);

        // --- 2. Update the Physics Collider ---
        // This tells the collider to build its custom Gaussian mesh
        beamCollider.UpdateBeamParameters(beamWaist_w0, wavelength_lambda, linkDistance);

        // --- 3. Update the Visuals ---
        // Set positions in *world space* for the LineRenderer
        lineRenderer.useWorldSpace = true;
        lineRenderer.SetPosition(0, startPos); // Start
        lineRenderer.SetPosition(1, endPos); // End

        // We can also set the width to match the Gaussian spread
        float endRadius = beamCollider.GetRadiusAtDistance(linkDistance);
        lineRenderer.startWidth = beamWaist_w0 * 2;
        lineRenderer.endWidth = endRadius * 2;

        ResetStatus();
    }

    public void ResetStatus()
    {
        isBlocked = false;
        blockingObject = null;
        lineRenderer.startColor = defaultStartColor;
        lineRenderer.endColor = defaultEndColor;
    }

    /// <summary>
    /// Detects collisions with obstacles and updates the beam status (e.g., changing color on blockage).
    /// </summary>
    void OnTriggerEnter(Collider other)
    {
        if (((1 << other.gameObject.layer) & lensMask.value) == 0)
            return;

        if (!transmitterRoot) { /* 위에서 말한 stale 처리 */ return; }
        if (other.transform.IsChildOf(transmitterRoot)) return;

        // transmitterRoot가 Destroy된 상태면 이 빔은 "이전 레이아웃의 잔재"임.
        // 더 이상 판정에 의미가 없으니 조용히 비활성화하고 리턴.
        if (!transmitterRoot)
        {
            // Trigger 콜백이 계속 오는 걸 막기 위해 컴포넌트/콜라이더를 끔
            var col = GetComponent<Collider>();
            if (col) col.enabled = false;
            enabled = false;
            return;
        }

        // (선택) receiverRoot도 같은 방식으로 방어
        if (!receiverRoot)
        {
            var col = GetComponent<Collider>();
            if (col) col.enabled = false;
            enabled = false;
            return;
        }

        // If we are already blocked, don't do anything else
        if (isBlocked) return;

        // If we hit ourselves (which can happen at the start), ignore it
        if (other.transform.root == this.transform.root) return;

        // If we hit the transmitter, ignore it
        if (other.transform.IsChildOf(transmitterRoot)) return;

        // Check if the object we hit is our intended receiver
        if (other.transform.IsChildOf(receiverRoot))
        {
            return;
        }

        isBlocked = true;
        blockingObject = other;
        lineRenderer.startColor = Color.black;
        lineRenderer.endColor = Color.black;

        //Debug.Log($"'{name}' was blocked by '{other.transform.parent.parent.parent.name}'!");
    }
}