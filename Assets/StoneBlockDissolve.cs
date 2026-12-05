using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class StoneBlockDissolve : MonoBehaviour
{
    private const float ChipLifetime = 0.7f;
    private const int RowCount = 8;

    private struct Row
    {
        public SpriteRenderer visual;
        public Sprite sprite;
        public float centerY;
        public float height;
        public float erosionOffset;
    }

    private struct Chip
    {
        public SpriteRenderer visual;
        public Vector3 origin;
        public Vector3 velocity;
        public float emittedAt;
    }

    private Chip[] chips;
    private SpriteRenderer block;
    private BoxCollider2D surface;
    private Row[] rows;
    private Bounds intactBounds;
    private float startedAt;
    private float stopAt;
    private float nextEmission;
    private float interval;
    private float size;
    private float speed;
    private int nextChip;

    public static Transform Begin(SpriteRenderer block, BoxCollider2D surface, float lifetime,
        float size, float speed, int chipsPerSecond)
    {
        var effect = new GameObject("Stone Block Debris");
        SceneManager.MoveGameObjectToScene(effect, block.gameObject.scene);
        effect.transform.position = block.transform.position;
        var debris = effect.AddComponent<StoneBlockDissolve>();
        debris.block = block;
        debris.surface = surface;
        debris.intactBounds = block.sprite.bounds;
        debris.size = size;
        debris.speed = speed;
        debris.startedAt = Time.time;
        debris.stopAt = Time.time + lifetime;
        debris.nextEmission = Time.time;
        int rate = size > 0f ? Mathf.Clamp(chipsPerSecond, 0, 60) : 0;
        debris.interval = rate > 0 ? 1f / rate : float.PositiveInfinity;
        debris.chips = new Chip[rate > 0 ? Mathf.CeilToInt(rate * ChipLifetime) + 1 : 0];
        debris.CreateRows();
        return effect.transform;
    }

    private void CreateRows()
    {
        Sprite source = block.sprite;
        Rect textureRect = source.textureRect;
        rows = new Row[Mathf.Min(RowCount, Mathf.RoundToInt(textureRect.height))];
        for (int i = 0; i < rows.Length; i++)
        {
            int bottom = Mathf.RoundToInt(textureRect.height * i / rows.Length);
            int top = Mathf.RoundToInt(textureRect.height * (i + 1) / rows.Length);
            Rect slice = new Rect(textureRect.x, textureRect.y + bottom, textureRect.width, top - bottom);
            var visual = new GameObject("Stone Erosion Row").AddComponent<SpriteRenderer>();
            visual.transform.SetParent(block.transform, false);
            visual.sprite = Sprite.Create(source.texture, slice, new Vector2(0f, 0.5f),
                source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            visual.sharedMaterial = block.sharedMaterial;
            visual.sortingLayerID = block.sortingLayerID;
            visual.sortingOrder = block.sortingOrder;
            float height = (top - bottom) / source.pixelsPerUnit;
            float centerY = intactBounds.min.y + bottom / source.pixelsPerUnit + height * 0.5f;
            visual.transform.localPosition = new Vector3(intactBounds.min.x, centerY, 0f);
            rows[i] = new Row { visual = visual, sprite = visual.sprite, centerY = centerY, height = height,
                erosionOffset = Random.Range(-0.075f, 0.075f) };
        }
        block.enabled = false;
    }

    private float Progress(float time) => Mathf.InverseLerp(startedAt, stopAt, time);

    private static float RemainingWidth(Row row, float progress)
    {
        return 1f - progress + row.erosionOffset * (4f * progress * (1f - progress));
    }

    private void ShrinkBlock(float progress)
    {
        // The block's local +X points away from the surface it hit.
        foreach (Row row in rows)
            row.visual.transform.localScale = new Vector3(RemainingWidth(row, progress), 1f, 1f);

        Vector2 colliderSize = intactBounds.size;
        colliderSize.x *= 1f - progress;
        surface.size = colliderSize;
        surface.offset = new Vector2(intactBounds.min.x + colliderSize.x * 0.5f, intactBounds.center.y);
    }

    private void Update()
    {
        float now = Time.time;
        if (now >= stopAt + ChipLifetime)
        {
            Destroy(gameObject);
            return;
        }

        if (block != null && block.gameObject.activeInHierarchy && now < stopAt)
        {
            ShrinkBlock(Progress(now));
            // Skip emissions too old to be visible after a long frame.
            nextEmission = Mathf.Max(nextEmission, now - ChipLifetime);
            while (chips.Length > 0 && nextEmission <= now && nextEmission < stopAt)
            {
                Emit(ref chips[nextChip], nextEmission);
                nextChip = (nextChip + 1) % chips.Length;
                nextEmission += interval;
            }
        }

        for (int i = 0; i < chips.Length; i++)
        {
            ref Chip chip = ref chips[i];
            if (chip.visual == null || !chip.visual.enabled) continue;
            float age = now - chip.emittedAt;
            chip.visual.transform.position = chip.origin + chip.velocity * age;
            chip.visual.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - age / ChipLifetime));
            chip.visual.enabled = age < ChipLifetime;
        }
    }

    private void Emit(ref Chip chip, float emittedAt)
    {
        if (chip.visual == null)
        {
            chip.visual = new GameObject("Stone Chip").AddComponent<SpriteRenderer>();
            chip.visual.transform.SetParent(transform, false);
            chip.visual.sprite = block.sprite;
            chip.visual.sharedMaterial = block.sharedMaterial;
            chip.visual.sortingLayerID = block.sortingLayerID;
            chip.visual.sortingOrder = block.sortingOrder;
        }

        Bounds bounds = block.sprite.bounds;
        Row row = rows[Random.Range(0, rows.Length)];
        float edge = bounds.min.x + bounds.size.x * RemainingWidth(row, Progress(emittedAt));
        Vector3 point = new Vector3(edge, row.centerY + Random.Range(-0.5f, 0.5f) * row.height, 0f);
        chip.origin = block.transform.TransformPoint(point);
        chip.velocity = new Vector3(Random.Range(-0.2f, 0.2f), -speed * Random.Range(0.75f, 1.25f), 0f);
        chip.emittedAt = emittedAt;
        float spriteWidth = Mathf.Max(bounds.size.x, bounds.size.y);
        chip.visual.transform.localScale = Vector3.one * (size * Random.Range(0.55f, 1.45f) / spriteWidth);
        chip.visual.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        chip.visual.enabled = true;
    }

    private void OnDestroy()
    {
        if (rows == null) return;
        foreach (Row row in rows)
        {
            if (row.visual != null) Destroy(row.visual.gameObject);
            if (row.sprite != null) Destroy(row.sprite);
        }
    }
}
