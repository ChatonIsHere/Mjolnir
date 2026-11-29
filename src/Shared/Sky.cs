using UnityEngine;

namespace Mjolnir;

// Whether lightning could come down onto a point: nothing solid straight above it. Players and items (held, worn or
// lying about, the hammer itself too) don't count, so a hand or a hat in the way doesn't stop it. Both builds use it:
// the server to allow binding and Thor's charge, the client for the bolts it draws. A fixed buffer, nothing kept.
internal static class Sky
{
    private const float Height = 300f;
    private static readonly RaycastHit[] Hits = new RaycastHit[32];
    private static int _mask = -1;

    // Whatever an ordinary (Default layer) thing would bump into.
    private static int Mask
    {
        get
        {
            if (_mask != -1) return _mask;
            int mask = 0;
            for (int l = 0; l < 32; l++)
                if (!Physics.GetIgnoreLayerCollision(0, l)) mask |= 1 << l;
            return _mask = mask;
        }
    }

    public static bool Open(Vector3 from)
    {
        int n = Physics.RaycastNonAlloc(from, Vector3.up, Hits, Height, Mask, QueryTriggerInteraction.Ignore);
        bool open = true;
        for (int i = 0; i < n; i++)
        {
            var c = Hits[i].collider;
            Hits[i] = default;
            if (!open || c == null) continue;
            if (c.GetComponentInParent<PlayerController>() != null) continue;
            var body = c.attachedRigidbody;
            if (body != null && body.GetComponent<Pickup>() != null) continue;
            if (c.GetComponentInParent<Pickup>() != null) continue;
            open = false;
        }
        return open;
    }
}
