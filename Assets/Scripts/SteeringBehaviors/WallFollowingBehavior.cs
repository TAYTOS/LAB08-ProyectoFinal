using UnityEngine;
public class WallFollowingBehavior : SteeringBehavior
{
    [Min(0.1f)] public float wallDistance = 1.2f;
    public float rayLength = 2.5f;
    public LayerMask wallLayer = (1 << 6) | (1 << 7);
    private readonly Vector3[] probes = new Vector3[4];

    public override Vector3 CalculateForce()
    {
        float safeWallDist = Mathf.Max(0.1f, wallDistance);
        Vector3 force = Vector3.zero;
        if (agent.ConfinedToRoom && agent.HomeRoom != null)
        {
            Bounds bounds = agent.HomeRoom.MovementBounds;
            Vector3 p = transform.position;
            float padding = Mathf.Max(0.1f, safeWallDist + agent.Radius);
            force.x += Mathf.Clamp01((bounds.min.x + padding - p.x) / padding);
            force.x -= Mathf.Clamp01((p.x - bounds.max.x + padding) / padding);
            force.z += Mathf.Clamp01((bounds.min.z + padding - p.z) / padding);
            force.z -= Mathf.Clamp01((p.z - bounds.max.z + padding) / padding);
            force *= agent.maxSpeed;
        }
        Vector3 desiredRoute = agent.GetRouteDesiredVelocity();
        Vector3 forward = desiredRoute.sqrMagnitude > 0.01f ? desiredRoute : transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return force;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        probes[0] = right;
        probes[1] = -right;
        probes[2] = (forward + right).normalized;
        probes[3] = (forward - right).normalized;
        Vector3 origin = transform.position + Vector3.up * 0.7f;
        for (int i = 0; i < 4; i++)
        {
            if (!Physics.Raycast(origin, probes[i], out RaycastHit hit, rayLength, wallLayer, QueryTriggerInteraction.Ignore)) continue;
            if (hit.transform.IsChildOf(transform) || hit.transform == transform || hit.normal.y > 0.7f) continue;
            Vector3 normal = hit.normal; normal.y = 0f;
            if (normal.sqrMagnitude < 0.001f) continue;
            normal.Normalize();
            Vector3 tangent = Vector3.Cross(normal, Vector3.up).normalized;
            if (Vector3.Dot(tangent, forward) < 0f) tangent = -tangent;
            float correction = Mathf.Clamp((safeWallDist - hit.distance) / safeWallDist, -0.5f, 1f);
            force += ((tangent + normal * correction).normalized * agent.maxSpeed - agent.velocity) * 0.5f;
            break;
        }
        return force;
    }
}
