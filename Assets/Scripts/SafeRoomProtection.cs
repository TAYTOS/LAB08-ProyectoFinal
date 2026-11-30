using UnityEngine;

/// <summary>La protección corresponde al volumen real de la habitación marcada como segura.</summary>
internal static class SafeRoomProtection
{
    public static RoomData PlayerRoom
    {
        get
        {
            var anxiety = AnxietyManager.Instance;
            if (anxiety == null) return null;
            RoomData current = anxiety.CurrentRoom;
            Vector3 position = anxiety.transform.position;
            if (current != null && current.archetype == RoomArchetype.SafeRoom && Contains(current, position))
                return current;
            return FindAt(position);
        }
    }

    public static bool ProtectsPlayer => PlayerRoom != null;

    private static bool Contains(RoomData room, Vector3 position)
    {
        // El pivote puede quedar justo fuera del plano de una pared o de la plataforma.
        Bounds bounds = room.SafeBounds;
        bounds.Expand(0.2f);
        return bounds.Contains(position);
    }

    private static RoomData FindAt(Vector3 position)
    {
        var generator = ProceduralLevelGenerator.Instance;
        if (generator == null) return null;
        foreach (RoomData room in generator.allRoomData)
            if (room != null && room.archetype == RoomArchetype.SafeRoom && Contains(room, position))
                return room;
        return null;
    }

    public static bool TryGetRetreatTarget(Vector3 position, out Vector3 target)
    {
        RoomData room = FindAt(position);
        if (room == null)
        {
            room = PlayerRoom;
            if (room == null || room.SafeBounds.SqrDistance(position) > 144f)
            {
                target = position;
                return false;
            }

            Vector3 closestEdge = room.SafeBounds.ClosestPoint(position);
            Vector3 outward = position - closestEdge;
            if (outward.sqrMagnitude > 0.01f)
            {
                target = closestEdge + outward.normalized * 13f;
                return true;
            }
        }

        target = position;
        float nearestExit = float.PositiveInfinity;
        foreach (RoomData neighbor in room.adjacentRooms)
        {
            if (neighbor == null || neighbor.archetype == RoomArchetype.SafeRoom) continue;
            Vector3 destination = neighbor.MovementBounds.center;
            float distance = (destination - position).sqrMagnitude;
            if (distance >= nearestExit) continue;
            target = destination;
            nearestExit = distance;
        }
        if (float.IsPositiveInfinity(nearestExit))
        {
            Vector3 away = position - room.SafeBounds.center;
            target = position + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * 8f;
        }
        return true;
    }
}
