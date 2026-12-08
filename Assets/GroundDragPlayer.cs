using UnityEngine;

[RequireComponent(typeof(SpriteRenderer), typeof(CapsuleCollider2D))]
public sealed class GroundDragPlayer : MonoBehaviour
{
    [SerializeField] private BoxCollider2D ground;
    [SerializeField] private Camera followCamera;
    [SerializeField, Min(0.01f)] private float cameraSmoothTime = 0.15f;

    [SerializeField, Min(0.01f)] private float wingDashDistance = 2.5f;
    [SerializeField, Min(0.01f)] private float wingDashSpeed = 22f;

    [SerializeField] private bool debugWingDash;
    private CapsuleCollider2D playerCollider;
    private bool wingActive;
    private bool wingSlamming;
    private bool wingPointerHeld;
    private bool wingAirborne;
    private const int WingJumpLimit = 3;
    private int wingJumpsUsed;
    private bool wingHitGround;
    private SpriteRenderer[] wingJumpDots;
    private float verticalSpeed;
    private float dashRemaining;
    private Vector2 dashDirection;

    private bool stoneAnchored;

    public void RelocateByStone(Vector3 position)
    {
        if (IsLevelComplete) return;
        transform.position = position;
        targetX = position.x;
        wingSlamming = false;

        verticalSpeed = 0f;
        dashRemaining = 0f;
        dragging = false;
        wingAirborne = false;
        stoneAnchored = true;
        Physics2D.SyncTransforms();
    }

    public void ReturnToLanding(Vector3 position)
    {
        if (IsLevelComplete) return;
        RelocateByStone(position);
        stoneAnchored = false;
        wingAirborne = false;
        wingPointerHeld = false;
        wingJumpsUsed = 0;
        cameraVelocity = Vector2.zero;
        UpdateCameraPosition(true);
    }

    public void StartFalling()
    {
        if (IsLevelComplete) return;
        stoneAnchored = false;
        wingAirborne = true;
        wingSlamming = false;

        verticalSpeed = 0f;
        dashRemaining = 0f;
        dragging = false;
        wingPointerHeld = false;
        Physics2D.SyncTransforms();
    }

    public bool CanRideWingPlatform => isActiveAndEnabled && !IsLevelComplete && verticalSpeed <= 0f && (dashRemaining <= 0f || dashDirection.y <= 0f);
    public bool IsLevelComplete { get; private set; }
    public void CompleteLevel()
    {
        if (IsLevelComplete) return;
        IsLevelComplete = true;
        SetWingActive(false);
        verticalSpeed = 0f;
        dashRemaining = 0f;
        if (wingJumpDots != null)
            foreach (SpriteRenderer dot in wingJumpDots) if (dot != null) dot.enabled = false;
        foreach (TrajectoryPredictor trajectory in GetComponentsInChildren<TrajectoryPredictor>(true))
            trajectory.Hide();
    }
    public bool IsShowingPillars { get; private set; }
    public Camera FollowCamera => followCamera;

    public void ShowPillarAnimation(Bounds bounds, float duration, System.Action activate)
    {
        if (IsLevelComplete || IsShowingPillars) return;
        StartCoroutine(PresentPillars(bounds, duration, activate));
    }

    private System.Collections.IEnumerator PresentPillars(Bounds bounds, float duration, System.Action activate)
    {
        IsShowingPillars = true;
        dragging = false;
        wingPointerHeld = false;
        Vector3 originalPosition = followCamera.transform.position;
        float originalSize = followCamera.orthographicSize;
        Vector3 destination = new Vector3(bounds.center.x, bounds.center.y, originalPosition.z);
        float viewSize = Mathf.Max(bounds.extents.y + 0.4f,
            (bounds.extents.x + 0.4f) / followCamera.aspect);
        bool activated = false;
        try
        {
            followCamera.transform.position = destination;
            followCamera.orthographicSize = viewSize;
            // Show the complete pillar area before starting the mechanism.
            yield return new WaitForSecondsRealtime(0.2f);

            activated = true;
            activate();
            yield return new WaitForSeconds(Mathf.Max(0f, duration) + 1f);

        }
        finally
        {
            if (!activated) activate();
            IsShowingPillars = false;
            if (followCamera != null)
            {
                followCamera.orthographicSize = originalSize;
                cameraVelocity = Vector2.zero;
                UpdateCameraPosition(true);
            }
        }
    }
    public bool IsWingActive => wingActive;
    public bool CanToggleWing => !dragging && !wingAirborne && dashRemaining == 0f;

    public void SetWingActive(bool active)
    {
        if (IsLevelComplete && active) return;
        wingActive = active;
        wingSlamming = false;
        wingPointerHeld = false;
        dragging = false;
    }
    private bool dragging;
    private float lastMouseX;
    private float targetX;
    private Vector2 cameraVelocity;

    private void Awake()
    {
        playerCollider = GetComponent<CapsuleCollider2D>();
        // This controller owns displacement, gravity and collision sweeps.
        // A dynamic body would retain falling velocity between air jumps.
        if (TryGetComponent(out Rigidbody2D body))
        {
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        if (followCamera == null)
            followCamera = Camera.main;

        if (ground == null || followCamera == null || !followCamera.orthographic)
        {
            Debug.LogError("Assign a flat ground BoxCollider2D and an orthographic camera.", this);
            enabled = false;
            return;
        }

        targetX = playerCollider.bounds.center.x;
        MoveAlongGround(float.PositiveInfinity);
        UpdateCameraPosition(true);
        CreateWingJumpDots();
        if (GetComponent<PlayerGateSwitch>() == null)
            gameObject.AddComponent<PlayerGateSwitch>();
        if (GetComponent<LandThorns>() == null)
            gameObject.AddComponent<LandThorns>();
        if (GetComponent<PlayerTrapReturn>() == null)
            gameObject.AddComponent<PlayerTrapReturn>();
    }

    private void Update()
    {
        if (debugWingDash && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0)))
        {
            Vector2 mouse = Input.mousePosition;
            Vector2 center = followCamera.WorldToScreenPoint(transform.position);
            string phase = Input.GetMouseButtonDown(0) ? "press" : "release";
            Debug.Log($"[Wing Dash] frame={Time.frameCount} {phase} mouse={mouse} center={center} " +
                $"inside={followCamera.pixelRect.Contains(mouse)} aimDistance={Vector2.Distance(mouse, center):F1}px " +
                $"wing={wingActive} held={wingPointerHeld} charges={WingJumpLimit - wingJumpsUsed} " +
                $"rightClick={Input.GetMouseButtonDown(1)} complete={IsLevelComplete} cutscene={IsShowingPillars} " +
                $"player={transform.position}", this);
        }
        if (IsLevelComplete || IsShowingPillars) return;
        // Ordinary forms use the current scene surfaces, just like a stone landing.
        if (!wingActive)
        {
            Vector3 mousePoint = Input.mousePosition;
            if (Input.GetMouseButtonDown(0))
            {
                mousePoint.z = followCamera.WorldToScreenPoint(transform.position).z;
                PlayerSpiritFollowers followers = GetComponent<PlayerSpiritFollowers>();
                bool aimingFire = followers != null && followers.IsPointerOnReadyFire(mousePoint);
                dragging = !aimingFire && playerCollider.OverlapPoint(followCamera.ScreenToWorldPoint(mousePoint));
                lastMouseX = mousePoint.x;
                targetX = transform.position.x;
            }
            if (!Input.GetMouseButton(0)) dragging = false;
            if (dragging)
            {
                if (mousePoint.x != lastMouseX) stoneAnchored = false;
                targetX += (mousePoint.x - lastMouseX) * 2f * followCamera.orthographicSize / followCamera.pixelHeight;
                lastMouseX = mousePoint.x;
                float step = targetX - transform.position.x;
                if (MoveWingStep(Vector2.right * step)) targetX = transform.position.x;
            }
            if (!stoneAnchored) UpdateWingMovement();
            return;
        }

        UpdateWingMovement();
    }

    private void UpdateWingMovement()
    {
        Vector2 mouse = Input.mousePosition;
        if (wingActive && Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1))
        {
            PlayerSpiritFollowers followers = GetComponent<PlayerSpiritFollowers>();
            if (followers != null && followers.IsPointerOnWing())
            {
                SetWingActive(false);
                if (debugWingDash) Debug.Log("[Wing Dash] click hit wing sprite and exited wing mode", this);
                followers.MarkWingReturnClick();
            }
            else if (followCamera.pixelRect.Contains(mouse))
            {
                wingPointerHeld = true;
            }
        }

        if (wingActive && wingPointerHeld && Input.GetMouseButtonUp(0))
        {
            wingPointerHeld = false;
            Vector2 jet = WingJetDirection();
            if (debugWingDash)
            {
                string outcome = wingJumpsUsed >= WingJumpLimit ? "rejected: no charges" :
                    !followCamera.pixelRect.Contains(mouse) ? "rejected: outside camera viewport" :
                    jet == Vector2.zero ? "rejected: inside 24 px aim dead zone" : "accepted";
                Debug.Log($"[Wing Dash] {outcome}; direction={jet}", this);
            }
            if (wingJumpsUsed < WingJumpLimit)
            {
                if (jet != Vector2.zero)
                {
                    wingJumpsUsed++;
                    stoneAnchored = false;
                    wingAirborne = true;
                    wingSlamming = jet.y < 0f;
                    verticalSpeed = 0f;
                    dashDirection = jet;
                    if (debugWingDash) Debug.Log($"[Wing Dash] started direction={jet} distance={wingDashDistance} speed={wingDashSpeed}", this);
                    dashRemaining = wingDashDistance;
                }
            }
        }


        if (stoneAnchored) return;
        float dt = Time.deltaTime;
        if (dashRemaining > 0f)
        {
            float distance = Mathf.Min(dashRemaining, wingDashSpeed * dt);
            dashRemaining -= distance;
            bool landed = false;
            for (int contact = 0; contact < 2 && distance > 0f; contact++)
            {
                float stepLength = (dashDirection * distance).magnitude;
                if (!MoveWingStep(dashDirection * distance, false, out Vector2 normal, out float traveled))
                    break;

                landed |= wingHitGround;
                distance *= 1f - traveled / stepLength;
                dashDirection -= normal * Mathf.Min(0f, Vector2.Dot(dashDirection, normal));
                if (dashDirection.sqrMagnitude < 0.000001f)
                {
                    dashRemaining = 0f;
                    break;
                }
            }
            if (landed)
            {
                wingAirborne = false;
                wingJumpsUsed = 0;
                wingSlamming = false;
            }
        }
        else
        {
            verticalSpeed -= 20f * dt;
            if (MoveWingStep(Vector2.up * (verticalSpeed * dt)))
            {
                wingAirborne = !wingHitGround;
                if (wingHitGround)
                    wingJumpsUsed = 0;
                wingSlamming = false;
                verticalSpeed = 0f;
            }
            else
                wingAirborne = true;
        }
        if (transform.position.y < ground.bounds.min.y - 8f)
        {
            targetX = ground.bounds.center.x;
            MoveAlongGround(float.PositiveInfinity);
            wingSlamming = false;

            verticalSpeed = 0f;
            dashRemaining = 0f;
            wingAirborne = false;
            wingJumpsUsed = 0;
        }
    }

    private Vector2 WingJetDirection()
    {
        Vector2 mouse = Input.mousePosition;
        if (!followCamera.pixelRect.Contains(mouse)) return Vector2.zero;
        Vector2 center = followCamera.WorldToScreenPoint(transform.position);
        Vector2 offset = mouse - center;
        if (offset.sqrMagnitude < 24f * 24f) return Vector2.zero;
        Vector2 direction = -offset.normalized;
        // Small vertical aim errors can make a grounded dash collide with the floor.
        const float horizontalSnapAngle = 5f;
        if (Mathf.Abs(direction.y) <= Mathf.Sin(horizontalSnapAngle * Mathf.Deg2Rad))
            return new Vector2(Mathf.Sign(direction.x), 0f);

        return direction;
    }

    private Texture2D wingJetIndicator;

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !enabled || !wingActive ||
            followCamera == null || IsShowingPillars) return;

        Vector2 jet = WingJetDirection();
        if (jet == Vector2.zero) return;

        Vector2 mouse = Input.mousePosition;
        Vector2 towardPlayer = (Vector2)followCamera.WorldToScreenPoint(transform.position) - mouse;
        Vector2 direction = new Vector2(jet.x, -jet.y);
        Vector2 baseCenter = new Vector2(mouse.x, Screen.height - mouse.y) + direction * 7f;
        float length = Mathf.Min(44f, towardPlayer.magnitude - 10f);
        const float width = 28f;

        if (wingJetIndicator == null) wingJetIndicator = CreateWingJetIndicator();
        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, baseCenter);
        GUI.color = wingJumpsUsed < WingJumpLimit ? new Color(0.42f, 1f, 1f) : Color.gray;
        GUI.DrawTexture(new Rect(baseCenter.x, baseCenter.y - width * 0.5f, length, width), wingJetIndicator);
        GUI.color = previousColor;
        GUI.matrix = previousMatrix;
    }

    private static Texture2D CreateWingJetIndicator()
    {
        const int length = 128;
        const int width = 80;
        var texture = new Texture2D(length, width, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[length * width];
        for (int x = 0; x < length; x++)
        {
            float progress = (x + 0.5f) / length;
            float halfWidth = (width * 0.5f - 1f) * Mathf.Pow(1f - progress, 1.65f);
            for (int y = 0; y < width; y++)
            {
                float sideInset = halfWidth - Mathf.Abs(y + 0.5f - width * 0.5f);
                float edgeInset = Mathf.Min(sideInset, x);
                float coverage = Mathf.Clamp01(sideInset + 0.5f);
                float alpha = coverage * Mathf.Lerp(0.95f, 0.32f, Mathf.SmoothStep(0f, 1f, edgeInset / 3f));
                pixels[y * length + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDestroy()
    {
        if (wingJetIndicator != null) Destroy(wingJetIndicator);
    }

    private bool MoveWingStep(Vector2 step, bool allowStepUp = true)
    {
        return MoveWingStep(step, allowStepUp, out _, out _);
    }

    private bool MoveWingStep(Vector2 step, bool allowStepUp, out Vector2 blockingNormal, out float allowed)
    {
        wingHitGround = false;
        float distance = step.magnitude;
        allowed = distance;
        blockingNormal = Vector2.zero;
        if (distance == 0f)
            return false;

        Physics2D.SyncTransforms();
        Vector2 direction = step / distance;
        Vector2 center = transform.TransformPoint(playerCollider.offset);
        const float skin = 0.003f;
        float radius = Mathf.Min(playerCollider.bounds.extents.x, playerCollider.bounds.extents.y);
        Collider2D blockingCollider = null;

        RaycastHit2D[] hits = PlayerCapsuleShape.CastAll(playerCollider, center, direction, distance + skin, -skin);
        System.Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == playerCollider || hit.collider.isTrigger ||
                !hit.collider.gameObject.activeInHierarchy)
                continue;

            Vector2 normal = hit.normal;
            if (hit.distance <= 0.0001f)
            {
                // Initial-overlap cast normals can simply be the inverse cast direction.
                Vector2 separation = center - hit.collider.ClosestPoint(center);
                if (separation.sqrMagnitude > 0.000001f)
                    normal = separation.normalized;
            }

            if (Vector2.Dot(normal, direction) >= -0.01f)
                continue;

            float hitDistance = Mathf.Max(0f, hit.distance - skin);
            if (hitDistance > allowed)
                continue;

            if (wingActive && wingSlamming && direction.y < -0.99f &&
                normal.y > 0.01f && TrySmashBuilding(hit.collider))
                continue;

            allowed = hitDistance;
            blockingNormal = normal;
            blockingCollider = hit.collider;
        }

        if (allowStepUp && allowed < distance && Mathf.Abs(direction.x) > 0.99f &&
            TryStepOntoPlatform(blockingCollider, step, radius))
            return false;

        transform.position += (Vector3)(direction * allowed);
        Physics2D.SyncTransforms();
        bool blocked = allowed < distance;
        if (debugWingDash && !allowStepUp && blocked)
            Debug.Log($"[Wing Dash] blocked by '{blockingCollider.name}' direction={direction} " +
                $"normal={blockingNormal} requested={distance:F4} allowed={allowed:F4} player={transform.position}", blockingCollider);
        wingHitGround = blocked && direction.y < 0f && blockingNormal.y >= 0.5f;
        return blocked;
    }


    private static bool TrySmashBuilding(Collider2D collider)
    {
        for (Transform item = collider.transform; item != null; item = item.parent)
        {
            string name = item.name.Trim();
            if (name != "脆弱建筑" && !name.StartsWith("脆弱建筑 ("))
                continue;
            item.gameObject.SetActive(false);
            return true;
        }
        return false;
    }

    private bool TryStepOntoPlatform(Collider2D obstacle, Vector2 step, float radius)
    {
        if (!(obstacle is BoxCollider2D) || verticalSpeed > 0f)
            return false;
        // Limit assistance to a small lip near the ball's feet.
        if (Mathf.Abs(Mathf.DeltaAngle(obstacle.transform.eulerAngles.z, 0f)) > 0.1f)
            return false;

        Bounds bounds = playerCollider.bounds;
        float rise = obstacle.bounds.max.y - bounds.min.y + 0.006f;
        if (rise <= 0f || rise > radius * 0.8f)
            return false;

        Vector2 center = transform.TransformPoint(playerCollider.offset);
        foreach (RaycastHit2D hit in PlayerCapsuleShape.CastAll(playerCollider, center, Vector2.up, rise, -0.003f))
        {
            if (hit.collider == playerCollider || hit.collider == obstacle || hit.collider.isTrigger)
                continue;
            if (Vector2.Dot(hit.normal, Vector2.up) < -0.01f)
                return false;
        }

        Vector2 lifted = center + Vector2.up * rise;
        foreach (RaycastHit2D hit in PlayerCapsuleShape.CastAll(playerCollider, lifted, step.normalized, step.magnitude, -0.003f))
        {
            if (hit.collider == playerCollider || hit.collider.isTrigger) continue;
            if (Vector2.Dot(hit.normal, step.normalized) < -0.01f) return false;
        }

        Vector2 target = lifted + step;
        foreach (Collider2D other in PlayerCapsuleShape.OverlapAll(playerCollider, target, -0.003f))
            if (other != playerCollider && !other.isTrigger)
                return false;

        transform.position += new Vector3(step.x, rise, 0f);
        wingSlamming = false;

        verticalSpeed = 0f;
        Physics2D.SyncTransforms();
        return true;
    }

    private void MoveAlongGround(float maxDistance)
    {
        Bounds floor = ground.bounds;
        Bounds ball = playerCollider.bounds;
        Vector3 position = transform.position;
        float centerOffsetX = ball.center.x - position.x;
        float minX = floor.min.x + ball.extents.x;
        float maxX = floor.max.x - ball.extents.x;
        targetX = minX <= maxX ? Mathf.Clamp(targetX, minX, maxX) : floor.center.x;
        float centerX = Mathf.MoveTowards(ball.center.x, targetX, maxDistance);

        position.x = centerX - centerOffsetX;
        position.y += floor.max.y - ball.min.y;
        transform.position = position;
    }

    private void CreateWingJumpDots()
    {
        SpriteRenderer playerSprite = GetComponent<SpriteRenderer>();
        wingJumpDots = new SpriteRenderer[WingJumpLimit];
        for (int i = 0; i < WingJumpLimit; i++)
        {
            GameObject dot = new GameObject("Wing Jump " + (i + 1));
            dot.transform.SetParent(transform, false);
            SpriteRenderer renderer = dot.AddComponent<SpriteRenderer>();
            renderer.sprite = playerSprite.sprite;
            renderer.sharedMaterial = playerSprite.sharedMaterial;
            renderer.sortingLayerID = playerSprite.sortingLayerID;
            renderer.sortingOrder = playerSprite.sortingOrder + 1;
            Vector3 scale = transform.lossyScale;
            Vector2 size = renderer.sprite.bounds.size;
            dot.transform.localScale = new Vector3(
                0.09f / (size.x * Mathf.Abs(scale.x)),
                0.09f / (size.y * Mathf.Abs(scale.y)), 1f);
            wingJumpDots[i] = renderer;
        }
    }

    private void LateUpdate()
    {
        if (IsLevelComplete) return;
        UpdateCameraPosition(false);
        float top = playerCollider.bounds.max.y + 0.18f;
        for (int i = 0; i < wingJumpDots.Length; i++)
        {
            SpriteRenderer dot = wingJumpDots[i];
            dot.enabled = wingActive;
            dot.transform.position = new Vector3(transform.position.x + (i - 1) * 0.15f,
                top, transform.position.z);
            dot.color = i < WingJumpLimit - wingJumpsUsed
                ? Color.cyan : new Color(0.25f, 0.25f, 0.25f, 1f);
        }
    }
    
    private void UpdateCameraPosition(bool snap)
    {
        if (IsShowingPillars) return;
        Vector3 position = followCamera.transform.position;
        Vector2 target = transform.position;
        Vector2 center = snap ? target : Vector2.SmoothDamp(position, target,
            ref cameraVelocity, cameraSmoothTime);
        position.x = center.x;
        position.y = center.y;
        followCamera.transform.position = position;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            dragging = false;
            wingPointerHeld = false;
        }
    }
}





























