using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class VerifyFireAimSelection
{
    static VerifyFireAimSelection() { EditorApplication.delayCall += Verify; }

    [MenuItem("Tools/Verify Fire Aim Selection")]
    private static void Verify()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += Verify;
            return;
        }
        if (SessionState.GetBool("FireAimSelection.CheckedV2", false)) return;
        if (Object.FindObjectOfType<PlayerSpiritFollowers>() == null) return;
        try
        {
            Check();
            File.WriteAllText("Library/FireAimSelectionChecks.txt", DateTime.Now.ToString("s") +
                "\nPASS V2: disabled root placeholder with visible child artwork accepts clicks; near misses on all four sides select ready fire at three zoom levels; distant and " +
                "out-of-viewport clicks reject; minimum click area works; following/flying/returning reject expanded selection; " +
                "press immediately shows 20-point trajectory; drag/release launches; flight reaches preview endpoint and returns ready; " +
                "short click cancels as before; focus loss hides preview; completed level rejects input; " +
                "sprite scale and physical collision size unchanged.\n");
            SessionState.SetBool("FireAimSelection.CheckedV2", true);
        }
        catch (Exception exception)
        {
            File.WriteAllText("Library/FireAimSelectionChecks.txt", DateTime.Now.ToString("s") + "\nFAIL: " + exception);
            Debug.LogException(exception);
        }
    }

    private static void Check()
    {
        GameObject p = new GameObject("Fire aim player fixture");
        GameObject f = new GameObject("Fire aim sprite fixture");
        GameObject c = new GameObject("Fire aim camera fixture");
        p.hideFlags = f.hideFlags = c.hideFlags = HideFlags.HideAndDontSave;
        Texture2D texture = new Texture2D(2, 2);
        Sprite sprite = null;
        Material lineMaterial = null;
        try
        {
            GroundDragPlayer player = p.AddComponent<GroundDragPlayer>();
            PlayerSpiritFollowers followers = p.AddComponent<PlayerSpiritFollowers>();
            p.transform.position = new Vector3(16000, 16000, 0);
            f.transform.SetParent(p.transform, false);
            f.transform.localPosition = new Vector3(0.85f, 0.35f, 0);
            f.transform.localScale = new Vector3(0.5f, 0.7f, 1);
            SpriteRenderer placeholder = f.AddComponent<SpriteRenderer>();
            placeholder.enabled = false;
            GameObject artwork = new GameObject("Visible fire artwork fixture");
            artwork.transform.SetParent(f.transform, false);
            SpriteRenderer visual = artwork.AddComponent<SpriteRenderer>();
            sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f, 2);
            visual.sprite = sprite;
            placeholder.sprite = sprite;
            TrajectoryPredictor preview = f.AddComponent<TrajectoryPredictor>();
            Camera camera = c.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.transform.position = p.transform.position + new Vector3(0, 0, -10);
            if (Camera.main != null) camera.transform.localScale = Camera.main.transform.lossyScale;
            camera.pixelRect = new Rect(0, 0, 800, 600);
            camera.aspect = 4f / 3f;
            Set(followers, "player", player);
            Set(followers, "fire", f.transform);
            Set(followers, "fireSprite", placeholder);
            Set(followers, "aimCamera", camera);
            Set(followers, "preview", preview);
            State(followers, "Ready");
            Vector3 scale = f.transform.localScale;
            Vector2 capsuleSize = p.GetComponent<CapsuleCollider2D>().size;
            foreach (float zoom in new[] { 5f, 10f, 20f })
            {
                camera.orthographicSize = zoom;
                Bounds bounds = visual.bounds;
                Vector2 center = camera.WorldToScreenPoint(bounds.center);
                Vector2 max = camera.WorldToScreenPoint(bounds.max);
                Vector2 min = camera.WorldToScreenPoint(bounds.min);
                Vector2[] points = {
                    new Vector2(max.x + 12f, center.y), new Vector2(min.x - 12f, center.y),
                    new Vector2(center.x, max.y + 12f), new Vector2(center.x, min.y - 12f) };
                foreach (Vector2 point in points)
                {
                    Require(!(bool)Invoke(followers, "HitFire", point, false), "Fixture click must miss the old tight target.");
                    Require(followers.IsPointerOnReadyFire(point), "Near clicks must select ready fire at every zoom.");
                }
                Require(!followers.IsPointerOnReadyFire(center + Vector2.right * 150f), "Distant clicks must reject.");
                Require(!followers.IsPointerOnReadyFire(new Vector2(-1, center.y)), "Outside viewport must reject.");
            }
            Vector2 spriteCenter = camera.WorldToScreenPoint(visual.bounds.center);
            Set(followers, "fireClickPadding", 0f);
            Require(followers.IsPointerOnReadyFire(spriteCenter + Vector2.right * 20f) &&
                !followers.IsPointerOnReadyFire(spriteCenter + Vector2.right * 30f), "Minimum 48-pixel hit area must work.");
            Set(followers, "fireClickPadding", 18f);
            foreach (string mode in new[] { "Following", "Flying", "Returning" })
            {
                State(followers, mode);
                Require(!followers.IsPointerOnReadyFire(spriteCenter), "Expanded target must only apply to ready fire.");
            }
            State(followers, "Ready");
            Invoke(followers, "BeginFireAim", spriteCenter + Vector2.right * 20f);
            lineMaterial = preview.line != null ? preview.line.sharedMaterial : null;
            Require((bool)Get(followers, "pressingFire") && preview.line != null && preview.line.enabled &&
                preview.line.positionCount == 20, "Press must show preview before any drag.");
            Require(Vector3.Distance(preview.line.GetPosition(0), f.transform.position) < 0.0001f,
                "Preview must start at the actual fire position.");
            Invoke(followers, "OnApplicationFocus", false);
            Require(!(bool)Get(followers, "pressingFire") && !preview.line.enabled, "Losing focus must cancel aim.");
            camera.orthographicSize = 5f;
            f.transform.position = followers.SelectedPosition(f.transform);
            spriteCenter = camera.WorldToScreenPoint(visual.bounds.center);
            Vector2 press = spriteCenter + Vector2.right * 27f;
            Invoke(followers, "TickFire", true, press, true, false, 1f / 60f);
            Require((bool)Get(followers, "pressingFire") && preview.line.enabled,
                "Real input path must acquire the visible child and start preview.");
            Vector2 drag = press + new Vector2(45f, 30f);
            Invoke(followers, "TickFire", true, drag, false, false, 1f / 60f);
            Vector3 endpoint = preview.line.GetPosition(preview.line.positionCount - 1);
            Vector3 origin = f.transform.position;
            Invoke(followers, "TickFire", true, drag, false, true, 1f / 60f);
            Require(Get(followers, "fireState").ToString() == "Flying" && !preview.line.enabled &&
                ((Vector3)Get(followers, "launchVelocity")).sqrMagnitude > 0f,
                "Releasing a drag must launch and hide preview.");
            Invoke(followers, "TickFire", true, drag, false, false, 0.85f);
            Require(Vector3.Distance(f.transform.position, origin) > 0.5f &&
                Vector3.Distance(f.transform.position, endpoint) < 0.01f &&
                Get(followers, "fireState").ToString() == "Returning",
                "Fire must travel to the same endpoint as its preview.");
            Invoke(followers, "TickFire", true, drag, false, false, 1f);
            Require(Get(followers, "fireState").ToString() == "Ready", "Fire must return ready for another shot.");
            spriteCenter = camera.WorldToScreenPoint(visual.bounds.center);
            Invoke(followers, "TickFire", true, spriteCenter, true, false, 1f / 60f);
            Invoke(followers, "TickFire", true, spriteCenter, false, true, 1f / 60f);
            Require(Get(followers, "fireState").ToString() == "Ready" && !preview.line.enabled,
                "Clicking without a drag must cancel aiming and leave Fire selected.");
            State(followers, "Ready");
            player.CompleteLevel();
            Require(!followers.IsPointerOnReadyFire(spriteCenter), "Completed level must reject fire aiming.");
            Require(f.transform.localScale == scale && p.GetComponent<CapsuleCollider2D>().size == capsuleSize,
                "Click tolerance must not alter visuals or physics.");
        }
        finally
        {
            Object.DestroyImmediate(p); Object.DestroyImmediate(c);
            if (f != null) Object.DestroyImmediate(f);
            if (lineMaterial != null) Object.DestroyImmediate(lineMaterial);
            if (sprite != null) Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    private static FieldInfo Field(object value, string name) => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    private static void Set(object value, string name, object data) => Field(value, name).SetValue(value, data);
    private static object Get(object value, string name) => Field(value, name).GetValue(value);
    private static void State(object value, string name) => Set(value, "fireState", Enum.Parse(Field(value, "fireState").FieldType, name));
    private static object Invoke(object value, string name, params object[] args) =>
        value.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(value, args);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
