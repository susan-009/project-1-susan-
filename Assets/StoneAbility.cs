using System.Collections.Generic;
using UnityEngine;

public sealed class StoneAbility : MonoBehaviour
{
    private enum State { Following, Ready, Flying, Block }
    private State state;
    private bool selected;
    private Transform stone;
    private SpriteRenderer visual;
    private Rigidbody2D body;
    private PlayerSpiritFollowers followers;
    private GroundDragPlayer player;
    private Camera cameraView;
    private Vector2 press;
    private bool pressing;
    private Vector3 direction;
    private float remaining;
    private static readonly Vector2 ProjectileSize = new Vector2(0.7711255f, 0.3503145f);
    private const float BlockDuration = 10f;
    private const float SurfaceInset = 0.08f;
    private Sprite projectileSprite;
    private GameObject activeBlock;
    private readonly List<SpriteRenderer> hiddenStoneSprites = new List<SpriteRenderer>();
    private float blockExpiresAt;
    private readonly HashSet<EarthMechanismController> activatedMechanisms = new HashSet<EarthMechanismController>();
    private SpriteRenderer blockPreview;
    private TrajectoryPredictor preview;


    public bool IsFollowing => state == State.Following;

    public void Initialize(Transform target, PlayerSpiritFollowers owner)
    {
        stone = target;
        followers = owner;
        player = GetComponent<GroundDragPlayer>();
        cameraView = player.FollowCamera;
        visual = stone.GetComponent<SpriteRenderer>();
        projectileSprite = Resources.Load<Sprite>("StoneProjectile");
        body = stone.GetComponent<Rigidbody2D>();
        preview = stone.GetComponent<TrajectoryPredictor>();
        if (stone.TryGetComponent(out EarthSpiritCollisionReturn legacyReturn))
            legacyReturn.enabled = false;
    }

    public bool IsWeightOn(Bounds plate) => false;

    public void SetSelected(bool selected)
    {
        this.selected = selected;
        if (state != State.Block) Recall();
        stone.gameObject.SetActive(selected);
    }

    private bool Hit()
    {
        Vector3 mouse = Input.mousePosition;
        mouse.z = cameraView.WorldToScreenPoint(stone.position).z;
        Vector3 world = cameraView.ScreenToWorldPoint(mouse);
        Bounds bounds = visual.bounds;

        return bounds.SqrDistance(new Vector3(world.x, world.y, bounds.center.z)) < 0.0025f;
    }

    private void LateUpdate()
    {
        if (state == State.Block)
        {
            if (Time.time >= blockExpiresAt)
            {
                RemoveBlock();
                RestoreStoneSprites();
                Recall();
            }
            return;
        }

        if (stone == null || player == null || player.IsLevelComplete || player.IsShowingPillars || cameraView == null || Input.GetMouseButtonDown(1))
        {
            pressing = false;
            HidePreview();
            return;
        }
        if (state == State.Following) return;
        if (state == State.Flying)
        {
            Physics2D.SyncTransforms();
            float step = Mathf.Min(14f * Time.deltaTime, remaining);
            foreach (RaycastHit2D hit in ShotHits(direction, step))
            {
                if (hit.collider.transform.IsChildOf(stone) || hit.collider.transform.IsChildOf(transform))
                    continue;
                ActivateMechanism(hit.collider);
                if (hit.collider.isTrigger)
                    continue;
                BecomeBlock(hit);
                return;
            }
            stone.position += direction * step;
            remaining -= step;
            if (remaining <= 0f) Recall();
            return;
        }

        stone.position = followers.SelectedPosition(stone);
        if (Input.GetMouseButtonDown(0) && Hit())
        {
            press = Input.mousePosition;
            pressing = true;
        }
        if (pressing)
        {
            Vector2 aim = (Vector2)Input.mousePosition - press;
            if (aim.sqrMagnitude >= 64f)
                DrawPreview(aim.normalized);
            else
                HidePreview();
        }
        if (pressing && Input.GetMouseButtonUp(0))
        {
            pressing = false;
            HidePreview();
            Vector2 drag = (Vector2)Input.mousePosition - press;
            if (drag.sqrMagnitude < 64f)
                Recall();
            else
            {
                direction = drag.normalized;
                remaining = VisibleDistance(stone.position, direction, VisibleBounds());
                activatedMechanisms.Clear();
                state = State.Flying;
            }
        }
    }

    private SpriteRenderer CreateBlockVisual(string name)
    {
        GameObject block = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(block, stone.gameObject.scene);
        SpriteRenderer renderer = block.AddComponent<SpriteRenderer>();
        renderer.sprite = projectileSprite != null ? projectileSprite : visual.sprite;
        renderer.sharedMaterial = visual.sharedMaterial;
        renderer.sortingLayerID = visual.sortingLayerID;
        renderer.sortingOrder = visual.sortingOrder;
        Vector2 spriteSize = renderer.sprite.bounds.size;
        block.transform.localScale = new Vector3(ProjectileSize.x / spriteSize.x, ProjectileSize.y / spriteSize.y, 1f);
        return renderer;
    }

    private void PlaceBlock(Transform block, RaycastHit2D hit)
    {
        Vector2 normal = hit.normal.normalized;
        Vector2 center = hit.point + normal * (ProjectileSize.x * 0.5f - SurfaceInset);
        float angle = Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg;
        block.SetPositionAndRotation(new Vector3(center.x, center.y, stone.position.z), Quaternion.Euler(0f, 0f, angle));
    }

    private void BecomeBlock(RaycastHit2D hit)
    {
        SpriteRenderer renderer = CreateBlockVisual("Stone Block");
        GameObject block = renderer.gameObject;
        PlaceBlock(block.transform, hit);
        BoxCollider2D collider = block.AddComponent<BoxCollider2D>();
        collider.offset = renderer.sprite.bounds.center;
        collider.size = renderer.sprite.bounds.size;

        Transform fragments = StoneBlockDissolve.Begin(renderer, collider, BlockDuration,
            followers.StoneDebrisSize, followers.StoneDebrisFallSpeed, followers.StoneDebrisPerSecond);
        WingLiftPlatform lift = hit.collider.GetComponentInParent<WingLiftPlatform>();
        if (lift != null) lift.AttachBlock(collider, fragments);
        activeBlock = block;
        stone.position = block.transform.position;
        foreach (SpriteRenderer spriteRenderer in stone.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (spriteRenderer.forceRenderingOff) continue;
            spriteRenderer.forceRenderingOff = true;
            hiddenStoneSprites.Add(spriteRenderer);
        }
        blockExpiresAt = Time.time + BlockDuration;
        state = State.Block;

    }

    private void ActivateMechanism(Collider2D collider)
    {
        EarthMechanismController mechanism = collider.GetComponentInParent<EarthMechanismController>();
        if (mechanism != null && mechanism.isActiveAndEnabled && activatedMechanisms.Add(mechanism))
            mechanism.Activate();
    }

    private RaycastHit2D[] ShotHits(Vector2 aim, float distance)
    {
        float radius = Mathf.Min(visual.bounds.extents.x, visual.bounds.extents.y);
        RaycastHit2D[] hits = Physics2D.CircleCastAll(stone.position, radius, aim, distance);
        System.Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
        return hits;
    }

    private Rect VisibleBounds()
    {
        float depth = cameraView.WorldToViewportPoint(stone.position).z;
        Vector3 lower = cameraView.ViewportToWorldPoint(new Vector3(0f, 0f, depth));
        Vector3 upper = cameraView.ViewportToWorldPoint(new Vector3(1f, 1f, depth));
        // Inset the centerline so the preview stroke stays inside the image.
        return Rect.MinMaxRect(lower.x + 0.05f, lower.y + 0.05f,
            upper.x - 0.05f, upper.y - 0.05f);
    }

    private static float VisibleDistance(Vector2 origin, Vector2 aim, Rect view)
    {
        if (!view.Contains(origin)) return 0f;
        float distance = 10f;
        if (aim.x > 0f) distance = Mathf.Min(distance, (view.xMax - origin.x) / aim.x);
        if (aim.x < 0f) distance = Mathf.Min(distance, (view.xMin - origin.x) / aim.x);
        if (aim.y > 0f) distance = Mathf.Min(distance, (view.yMax - origin.y) / aim.y);
        if (aim.y < 0f) distance = Mathf.Min(distance, (view.yMin - origin.y) / aim.y);
        return Mathf.Max(0f, distance);
    }

    private void DrawPreview(Vector2 aim)
    {
        if (preview == null) return;
        Physics2D.SyncTransforms();
        Rect view = VisibleBounds();
        float distance = VisibleDistance(stone.position, aim, view);
        if (distance <= 0f)
        {
            HidePreview();
            return;
        }
        bool hasImpact = false;
        Vector3 end = stone.position + (Vector3)aim * distance;
        foreach (RaycastHit2D hit in ShotHits(aim, distance))
        {
            if (hit.collider.isTrigger || hit.collider.transform.IsChildOf(stone) || hit.collider.transform.IsChildOf(transform))
                continue;
            hasImpact = true;
            if (blockPreview == null)
            {
                blockPreview = CreateBlockVisual("Stone Block Preview");
                blockPreview.color = new Color(1f, 1f, 1f, 0.45f);
                blockPreview.sortingOrder++;
            }
            PlaceBlock(blockPreview.transform, hit);
            end = new Vector3(hit.point.x, hit.point.y, stone.position.z);
            break;
        }
        if (blockPreview != null) blockPreview.enabled = hasImpact;
        preview.Show();
        preview.line.positionCount = 2;
        preview.line.SetPosition(0, stone.position);
        preview.line.SetPosition(1, end);
    }

    private void HidePreview()
    {
        if (preview != null) preview.Hide();
        if (blockPreview != null) blockPreview.enabled = false;
    }

    private void OnDisable()
    {
        pressing = false;
        HidePreview();
    }

    private void Recall()
    {
        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.simulated = false;
        }

        state = selected ? State.Ready : State.Following;
        if (selected) stone.position = followers.SelectedPosition(stone);
        pressing = false;
        HidePreview();
    }

    private void RemoveBlock()
    {
        if (activeBlock == null) return;
        activeBlock.SetActive(false);
        Destroy(activeBlock);
        activeBlock = null;
    }

    private void RestoreStoneSprites()
    {
        foreach (SpriteRenderer spriteRenderer in hiddenStoneSprites)
        {
            if (spriteRenderer != null) spriteRenderer.forceRenderingOff = false;
        }
        hiddenStoneSprites.Clear();
    }

    private void OnDestroy()
    {
        if (blockPreview != null) Destroy(blockPreview.gameObject);
        RemoveBlock();
        RestoreStoneSprites();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            pressing = false;
            HidePreview();
        }
    }
}
