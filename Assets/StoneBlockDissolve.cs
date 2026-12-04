using UnityEngine;
using UnityEngine.SceneManagement;

// Each fragment starts with the exact pixels it occupied in the intact sprite.
public sealed class StoneBlockDissolve : MonoBehaviour
{
    private const int Columns = 12;
    private const int Rows = 6;
    private const float DustLifetime = 0.55f;

    private sealed class Fragment
    {
        public SpriteRenderer visual;
        public bool released;
        public Vector3 origin;
        public Vector3 velocity;
        public float release;
    }

    private Fragment[] fragments;
    private float startedAt;
    private float duration;

    public static Transform Begin(SpriteRenderer block, float lifetime)
    {
        GameObject effect = new GameObject("Stone Block Fragments");
        SceneManager.MoveGameObjectToScene(effect, block.gameObject.scene);
        effect.transform.SetPositionAndRotation(block.transform.position, block.transform.rotation);
        effect.transform.localScale = block.transform.lossyScale;
        effect.AddComponent<StoneBlockDissolve>().Build(block, lifetime);
        block.enabled = false;
        return effect.transform;
    }

    private void Build(SpriteRenderer block, float lifetime)
    {
        startedAt = Time.time;
        duration = lifetime;
        Sprite source = block.sprite;
        Rect rect = source.textureRect;
        fragments = new Fragment[Columns * Rows];
        for (int row = 0; row < Rows; row++)
        {
            for (int col = 0; col < Columns; col++)
            {
                int x = Mathf.RoundToInt(rect.width * col / Columns);
                int y = Mathf.RoundToInt(rect.height * row / Rows);
                int w = Mathf.RoundToInt(rect.width * (col + 1) / Columns) - x;
                int h = Mathf.RoundToInt(rect.height * (row + 1) / Rows) - y;
                Rect tile = new Rect(rect.x + x, rect.y + y, w, h);
                Sprite sprite = Sprite.Create(source.texture, tile, Vector2.one * 0.5f,
                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                SpriteRenderer visual = new GameObject("Stone Chip").AddComponent<SpriteRenderer>();
                visual.transform.SetParent(transform, false);
                visual.transform.localPosition = (new Vector2(x + w * 0.5f, y + h * 0.5f) - source.pivot) / source.pixelsPerUnit;
                visual.sprite = sprite;
                visual.sharedMaterial = block.sharedMaterial;
                visual.sortingLayerID = block.sortingLayerID;
                visual.sortingOrder = block.sortingOrder;
                Vector3 outward = (visual.transform.position - transform.position).normalized;
                // PlaceBlock aligns local +X with the outward surface normal.
                float progress = (Columns - 1 - col) / (float)(Columns - 1);
                fragments[row * Columns + col] = new Fragment
                {
                    visual = visual,
                    velocity = outward * Random.Range(0.12f, 0.48f) + Vector3.up * Random.Range(0.08f, 0.32f),
                    release = Mathf.Lerp(0.4f, lifetime, Mathf.Sqrt(progress))
                };
            }
        }
    }

    private void Update()
    {
        float elapsed = Time.time - startedAt;
        if (elapsed >= duration + DustLifetime)
        {
            Destroy(gameObject);
            return;
        }
        foreach (Fragment chip in fragments)
        {
            float age = elapsed - chip.release;
            if (age < 0f || !chip.visual.enabled) continue;
            if (!chip.released)
            {
                chip.origin = chip.visual.transform.position;
                chip.released = true;
            }
            float t = Mathf.Clamp01(age / DustLifetime);
            chip.visual.transform.position = chip.origin + chip.velocity * age + Vector3.down * (1.5f * age * age);
            chip.visual.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.12f, Mathf.Sqrt(t));
            chip.visual.color = new Color(1f, 1f, 1f, 1f - t);
            if (t >= 1f) chip.visual.enabled = false;
        }
    }

    private void OnDestroy()
    {
        if (fragments == null) return;
        foreach (Fragment chip in fragments)
            if (chip != null && chip.visual != null) Destroy(chip.visual.sprite);
    }
}