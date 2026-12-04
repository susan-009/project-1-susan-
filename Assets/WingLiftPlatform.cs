using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public sealed class WingLiftPlatform : MonoBehaviour
{
    public float lowY = -3.2f;
    public float highY = 0.5f;
    public float travelSeconds = 3.5f;
    public float pauseSeconds = 0.8f;

    private BoxCollider2D platform;
    private GroundDragPlayer player;
    private float elapsed;
    private readonly List<(Collider2D block, Transform fragments)> attachments =
        new List<(Collider2D block, Transform fragments)>();

    public void AttachBlock(Collider2D block, Transform fragments)
    {
        attachments.Add((block, fragments));
    }

    private static bool IsStandingOn(Bounds playerBounds, Bounds surface)
    {
        return playerBounds.max.x > surface.min.x && playerBounds.min.x < surface.max.x &&
            Mathf.Abs(playerBounds.min.y - surface.max.y) < 0.035f;
    }

    private void Start()
    {
        platform = GetComponent<BoxCollider2D>();
        player = FindObjectOfType<GroundDragPlayer>();
    }

    private void Update()
    {
        CapsuleCollider2D ball = null;
        bool canRide = player != null && player.CanRideWingPlatform && player.TryGetComponent(out ball);
        bool carry = canRide && IsStandingOn(ball.bounds, platform.bounds);

        elapsed += Time.deltaTime;
        float travel = Mathf.Max(0.1f, travelSeconds);
        float pause = Mathf.Max(0f, pauseSeconds);
        float phase = elapsed % (2f * (travel + pause));
        float fraction = phase < pause ? 0f :
            phase < pause + travel ? (phase - pause) / travel :
            phase < 2f * pause + travel ? 1f :
            1f - (phase - 2f * pause - travel) / travel;
        Vector3 position = transform.position;
        float deltaY = Mathf.Lerp(lowY, highY, fraction) - position.y;
        position.y += deltaY;
        Vector3 movement = Vector3.up * deltaY;
        for (int i = attachments.Count - 1; i >= 0; i--)
        {
            var attachment = attachments[i];
            if (attachment.block != null && attachment.block.isActiveAndEnabled)
            {
                if (canRide && !carry) carry = IsStandingOn(ball.bounds, attachment.block.bounds);
                attachment.block.transform.position += movement;
            }
            if (attachment.fragments != null) attachment.fragments.position += movement;
            if (attachment.block == null && attachment.fragments == null) attachments.RemoveAt(i);
        }
        transform.position = position;
        if (carry)
            player.transform.position += Vector3.up * deltaY;
        Physics2D.SyncTransforms();
    }
}
