using UnityEngine;

[RequireComponent(typeof(Camera))]
public class SimpleRunnerCamera : MonoBehaviour
{
    [Header("Target")]
    public Transform target;
    [Tooltip("Optional: assign the target Rigidbody for speed-based offset")]
    public Rigidbody targetRigidbody;

    [Header("Offset")]
    public Vector3 baseOffset = new Vector3(0f, 4f, -8f);
    [Tooltip("How much the camera pulls back based on forward speed")]
    public float speedOffsetMultiplier = 0.15f;

    [Header("Smoothing")]
    [Tooltip("Time (seconds) it takes to smooth to the target position")]
    public float positionSmoothTime = 0.18f;
    [Tooltip("Rotation smoothing factor (0 = instant, 1 = very slow)")]
    public float rotationSmoothTime = 0.08f;

    [Header("Limits")]
    [Tooltip("Maximum speed used when computing dynamic offset (prevents huge offsets)")]
    public float maxSpeedForOffset = 40f;

    Vector3 currentVelocity;

    void Start()
    {
        if (target == null)
            Debug.LogWarning("SimpleRunnerCamera: target is not assigned.");

        // If user didn't assign Rigidbody, try to find one on the target
        if (targetRigidbody == null && target != null)
            targetRigidbody = target.GetComponent<Rigidbody>();

        // Recommend enabling interpolation on the player's Rigidbody for smoother visuals
        if (targetRigidbody != null && targetRigidbody.interpolation == RigidbodyInterpolation.None)
            Debug.Log("SimpleRunnerCamera: consider enabling Rigidbody.interpolation = Interpolate on the player for smoother camera motion.");
    }

    void LateUpdate()
    {
        if (target == null) return;

        // compute forward speed (use z in local space or magnitude if no rigidbody)
        float forwardSpeed = 0f;
        if (targetRigidbody != null)
        {
            // project velocity onto target forward to get forward speed
            forwardSpeed = Vector3.Dot(targetRigidbody.velocity, target.forward);
        }
        else
        {
            // fallback: approximate speed by distance moved (less accurate)
            // not implemented here to keep code simple; recommend assigning Rigidbody
            forwardSpeed = 0f;
        }

        // clamp speed so offset doesn't explode
        forwardSpeed = Mathf.Clamp(forwardSpeed, -maxSpeedForOffset, maxSpeedForOffset);

        // dynamic offset pulls camera back as speed increases
        Vector3 dynamicOffset = baseOffset - new Vector3(0f, 0f, forwardSpeed * speedOffsetMultiplier);

        // desired world position
        Vector3 desiredPosition = target.position + target.TransformVector(dynamicOffset);

        // smooth position using SmoothDamp
        transform.position = Vector3.SmoothDamp(transform.position, desiredPosition, ref currentVelocity, positionSmoothTime);

        // smooth rotation: look slightly above the target
        Vector3 lookTarget = target.position + Vector3.up * 1.5f;
        Quaternion desiredRot = Quaternion.LookRotation(lookTarget - transform.position, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, Mathf.Clamp01(Time.deltaTime / Mathf.Max(0.0001f, rotationSmoothTime)));
    }
}
