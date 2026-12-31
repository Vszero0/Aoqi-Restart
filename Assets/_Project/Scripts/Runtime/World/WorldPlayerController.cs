using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Aoqi.Runtime.World
{
    public sealed class WorldPlayerController : MonoBehaviour
    {
        // Exact 1:1 world mapping for 1920x1120 scene at PPU 100 -> [-9.6..9.6] x [-5.6..5.6]
        public const float StageHalfW = 9.6f;
        public const float StageHalfH = 5.6f;

        // Downsampled A* navigation grid (1 cell = 20x20 px of 1920x1120 mask -> fast & never gets stuck!)
        const int GridW = 96;
        const int GridH = 56;
        const float MinFootY = -4.60f; // Stay cleanly above bottom Flash ControlBar

        [Header("Visuals")]
        [SerializeField] SpriteRenderer avatarRenderer;
        [SerializeField] Sprite boySprite;
        [SerializeField] Sprite girlSprite;
        [SerializeField] TMP_Text nameLabel;

        [Header("Movement")]
        [SerializeField] float moveSpeed = 5.6f;

        bool[,] walkGrid;
        readonly List<Vector2> waypoints = new();
        int waypointIndex;
        bool movementLocked;
        Action pendingArrivalCallback;

        GameFlowManager flow;
        PaperdollAssetStore assets;
        WorldPaperdollView view;
        WorldCompanionLayer companions;
        Vector2 previous;
        bool visible = true, flying;
        int aim;
        int castFrame = -1;
        float speedMultiplier = 1;
        PaperdollAssetStore EnsureAssets() =>
            assets ? assets : (assets = GetComponent<PaperdollAssetStore>() ?? gameObject.AddComponent<PaperdollAssetStore>());

        public bool IsAimingMagic => aim > 0;
        public PaperdollCatalog Catalog => EnsureAssets().Catalog;

        void Awake() => EnsureAssets();

        void Start()
        {
            flow = GameFlowManager.EnsureInstance();
            EnsureAssets();
            if (Catalog == null) return;
            flow.OnSaveUpdated += SaveUpdated;
            RefreshAppearanceFromSave();
        }

        void OnDestroy()
        {
            if (flow) flow.OnSaveUpdated -= SaveUpdated;
            if (companions) Destroy(companions.gameObject);
        }

        void SaveUpdated(PlayerSaveProfile save) => RefreshAppearanceFromSave();

        public void RefreshAppearanceFromSave()
        {
            if (Catalog == null || flow.ActiveSave == null) return;
            var save = flow.ActiveSave;
            var data = save.Paperdoll;
            bool persist = PaperdollService.SyncOwnedPetMounts(save, Catalog) > 0;
            if (!data.QiqiInitialized && save.PrologueStep >= PrologueStep.HospitalHeal)
            {
                data.QiqiInitialized = data.QiqiFollowing = true;
                if (!data.UnlockedQiqiIds.Contains(30001)) data.UnlockedQiqiIds.Add(30001);
                if (data.ActiveQiqiId <= 0) data.ActiveQiqiId = 30001;
                persist = true;
            }
            if (data.IsFlying && (Catalog.NoFlyMaps.Contains(save.CurrentMapId) ||
                !PaperdollService.HasFlyingGear(save, Catalog)))
            {
                data.IsFlying = false;
                persist = true;
            }

            if (!view)
            {
                int order = avatarRenderer ? avatarRenderer.sortingOrder : 20;
                view = new GameObject("Paperdoll").AddComponent<WorldPaperdollView>();
                view.transform.SetParent(transform, false);
                view.Initialize(assets, order);
                companions = new GameObject("Companions").AddComponent<WorldCompanionLayer>();
                companions.transform.SetParent(transform.parent, false);
                companions.Initialize(assets, view, order);
                SetAvatarVisible(visible);
            }
            if (flying != data.IsFlying)
            {
                ClearPath();
                flying = data.IsFlying;
                if (!flying && walkGrid != null && !IsCellWalkable(WorldToCell(transform.position)))
                    transform.position = CellToWorld(FindNearestWalkableCell(WorldToCell(transform.position)));
                previous = transform.position;
            }
            speedMultiplier = Catalog.SpeedMultipliers[flying ? "fly" : data.ActiveMountSkinId > 0 ? "ride" : "walk"];
            view.Apply(data);
            companions.Refresh(save);
            if (persist) flow.SaveActive();
        }

        void LateUpdate()
        {
            Vector2 position = transform.position;
            if (view && visible) view.Tick(position - previous, Time.deltaTime);
            previous = position;
        }

        public void EnterShootAimMode(int shootCardId)
        {
            if (!view || !Catalog.ShootCards.Exists(c => c.Id == shootCardId)) return;
            ClearPath();
            aim = shootCardId;
        }

        public void CancelShootAimMode() => aim = 0;

        public void CastMagicAt(int shootCardId, Vector2 worldTarget)
        {
            var card = Catalog?.ShootCards.Find(c => c.Id == shootCardId);
            if (!view || card == null) return;
            castFrame = Time.frameCount;
            CancelShootAimMode();
            ClearPath();
            Vector2 origin = (Vector2)transform.position + Vector2.up * (flying ? 1.9f : 1.45f);
            view.Shoot(worldTarget - (Vector2)transform.position);
            origin.x += view.Right ? .45f : -.45f;
            WorldMagicShootFx.Launch(assets, card, origin, worldTarget);
        }

        public void PlayMood(int moodId)
        {
            if (view) view.PlayMood(moodId);
        }

        public bool TryToggleFlying(out string msg)
        {
            msg = "纸片人资源未就绪。";
            if (!view) return false;
            var save = flow.ActiveSave;
            if (!PaperdollService.TrySetFlying(save, Catalog, !save.Paperdoll.IsFlying, save.CurrentMapId, out msg))
                return false;
            flow.SaveActive();
            msg = save.Paperdoll.IsFlying ? "已起飞。" : "已降落。";
            return true;
        }

        public bool TryToggleMount(int mountSkinId, out string msg)
        {
            msg = "纸片人资源未就绪。";
            if (!view) return false;
            var save = flow.ActiveSave;
            int id = save.Paperdoll.ActiveMountSkinId == mountSkinId ? 0 : mountSkinId;
            if (!PaperdollService.TrySetMount(save, Catalog, id, out msg)) return false;
            flow.SaveActive();
            msg = id == 0 ? "已下马。" : "已骑乘。";
            return true;
        }

        public void Configure(SpriteRenderer renderer, Sprite boy, Sprite girl, TMP_Text label)
        {
            avatarRenderer = renderer;
            boySprite = boy;
            girlSprite = girl;
            nameLabel = label;
        }

        public void ApplyCharacter(string displayName, int gender)
        {
            if (nameLabel != null)
                nameLabel.text = string.IsNullOrWhiteSpace(displayName) ? "小奥奇" : displayName;
            if (avatarRenderer != null)
                avatarRenderer.sprite = (gender == 1 && girlSprite != null) ? girlSprite : boySprite;
        }

        public void SetAvatarVisible(bool visible)
        {
            if (avatarRenderer != null)
                avatarRenderer.enabled = visible && !view;
            this.visible = visible;
            if (view) view.gameObject.SetActive(visible);
            if (companions) companions.gameObject.SetActive(visible);
            if (!visible) CancelShootAimMode();
            if (nameLabel != null)
                nameLabel.gameObject.SetActive(visible);
        }

        public void SetMovementLocked(bool locked)
        {
            movementLocked = locked;
            if (locked) ClearPath();
        }

        public void MoveToAndArrive(Vector2 targetWorld, Action onArrived)
        {
            if (movementLocked || walkGrid == null || IsAimingMagic || castFrame == Time.frameCount) return;

            Vector2 clamped = ClampStage(targetWorld);
            ComputePathTo(clamped);

            if (waypoints.Count == 0)
            {
                onArrived?.Invoke();
                return;
            }

            pendingArrivalCallback = onArrived;
        }

        public void CancelPendingArrival()
        {
            pendingArrivalCallback = null;
        }

        public void PlaceInScene(Vector2 preferredPos, Texture2D obsMask)
        {
            BuildWalkGrid(obsMask);
            Vector2Int startCell = FindNearestWalkableCell(WorldToCell(preferredPos));
            Vector2 startWorld = CellToWorld(startCell);
            transform.position = new Vector3(startWorld.x, startWorld.y, 0f);
            ClearPath();
            CancelShootAimMode();
            previous = transform.position;
            if (companions) companions.Snap();
        }

        void BuildWalkGrid(Texture2D obsMask)
        {
            walkGrid = new bool[GridW, GridH];
            for (int gx = 0; gx < GridW; gx++)
            {
                for (int gy = 0; gy < GridH; gy++)
                {
                    Vector2 w = CellToWorld(new Vector2Int(gx, gy));
                    if (w.x < -StageHalfW + 0.35f || w.x > StageHalfW - 0.35f || w.y < MinFootY || w.y > StageHalfH - 0.45f)
                    {
                        walkGrid[gx, gy] = false;
                        continue;
                    }

                    if (obsMask == null)
                    {
                        walkGrid[gx, gy] = true;
                        continue;
                    }

                    // Sample center of cell in obsMask (alpha < 0.35 = walkable ground)
                    int px = Mathf.Clamp(Mathf.RoundToInt((gx + 0.5f) / GridW * (obsMask.width - 1)), 0, obsMask.width - 1);
                    int py = Mathf.Clamp(Mathf.RoundToInt((gy + 0.5f) / GridH * (obsMask.height - 1)), 0, obsMask.height - 1);
                    walkGrid[gx, gy] = obsMask.GetPixel(px, py).a < 0.35f;
                }
            }
        }

        void Update()
        {
            if (IsAimingMagic && (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)))
            {
                CancelShootAimMode();
                return;
            }
            if (movementLocked || walkGrid == null) return;

            if (IsAimingMagic)
            {
                if (Input.GetMouseButtonDown(0) && Camera.main &&
                    (!EventSystem.current || !EventSystem.current.IsPointerOverGameObject()))
                    CastMagicAt(aim, Camera.main.ScreenToWorldPoint(Input.mousePosition));
                return;
            }
            if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Alpha1)) TryToggleFlying(out _);

            // Keyboard movement (WASD / Arrow keys)
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(h) > 0.01f || Mathf.Abs(v) > 0.01f)
            {
                ClearPath();
                Vector2 dir = new Vector2(h, v).normalized;
                MoveKeyboardStep((Vector2)transform.position + dir * (moveSpeed * speedMultiplier * Time.deltaTime));
                return;
            }

            // Click-to-walk via 8-dir A* pathfinding
            if (Input.GetMouseButtonDown(0))
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                    return;

                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 world = cam.ScreenToWorldPoint(Input.mousePosition);
                    Vector2 clickWorld = ClampStage(new Vector2(world.x, world.y));
                    ComputePathTo(clickWorld);
                }
            }

            // Follow waypoints smoothly
            if (waypointIndex < waypoints.Count)
            {
                Vector2 cur = transform.position;
                Vector2 target = waypoints[waypointIndex];
                Vector2 next = Vector2.MoveTowards(cur, target, moveSpeed * speedMultiplier * Time.deltaTime);
                UpdateFacing(next.x - cur.x);
                transform.position = new Vector3(next.x, next.y, 0f);
                if (Vector2.SqrMagnitude(next - target) < 0.0004f)
                {
                    waypointIndex++;
                    if (waypointIndex >= waypoints.Count && pendingArrivalCallback != null)
                    {
                        var cb = pendingArrivalCallback;
                        pendingArrivalCallback = null;
                        cb.Invoke();
                    }
                }
            }
        }

        void MoveKeyboardStep(Vector2 candidate)
        {
            candidate = ClampStage(candidate);
            Vector2 cur = transform.position;

            if (flying)
            {
                transform.position = candidate;
                return;
            }

            // Auto-recover if standing on a blocked boundary cell
            if (!IsCellWalkable(WorldToCell(cur)))
            {
                Vector2 safe = CellToWorld(FindNearestWalkableCell(WorldToCell(cur)));
                Vector2 recover = Vector2.MoveTowards(cur, safe, moveSpeed * speedMultiplier * Time.deltaTime);
                UpdateFacing(recover.x - cur.x);
                transform.position = new Vector3(recover.x, recover.y, 0f);
                return;
            }

            if (IsCellWalkable(WorldToCell(candidate)))
            {
                UpdateFacing(candidate.x - cur.x);
                transform.position = new Vector3(candidate.x, candidate.y, 0f);
                return;
            }
            var slideX = new Vector2(candidate.x, cur.y);
            if (Mathf.Abs(candidate.x - cur.x) > 0.001f && IsCellWalkable(WorldToCell(slideX)))
            {
                UpdateFacing(slideX.x - cur.x);
                transform.position = new Vector3(slideX.x, slideX.y, 0f);
                return;
            }
            var slideY = new Vector2(cur.x, candidate.y);
            if (Mathf.Abs(candidate.y - cur.y) > 0.001f && IsCellWalkable(WorldToCell(slideY)))
            {
                transform.position = new Vector3(slideY.x, slideY.y, 0f);
            }
        }

        void ComputePathTo(Vector2 goalWorld)
        {
            ClearPath();
            if (flying)
            {
                waypoints.Add(ClampStage(goalWorld));
                return;
            }
            Vector2Int start = FindNearestWalkableCell(WorldToCell(transform.position));
            Vector2Int goal = FindNearestWalkableCell(WorldToCell(goalWorld));
            if (start == goal) return;

            int total = GridW * GridH;
            int[] cameFrom = new int[total];
            float[] gScore = new float[total];
            bool[] closed = new bool[total];
            for (int i = 0; i < total; i++)
            {
                cameFrom[i] = -1;
                gScore[i] = float.MaxValue;
            }

            int startIdx = ToIndex(start.x, start.y);
            int goalIdx = ToIndex(goal.x, goal.y);
            gScore[startIdx] = 0f;

            var open = new List<(int idx, float f)>(128) { (startIdx, Heuristic(start.x, start.y, goal.x, goal.y)) };
            int bestIdx = startIdx;
            float bestH = Heuristic(start.x, start.y, goal.x, goal.y);

            int[] dx = { -1, 1, 0, 0, -1, 1, -1, 1 };
            int[] dy = { 0, 0, -1, 1, -1, -1, 1, 1 };
            float[] stepCost = { 1f, 1f, 1f, 1f, 1.4142f, 1.4142f, 1.4142f, 1.4142f };

            while (open.Count > 0)
            {
                int pick = 0;
                float minF = open[0].f;
                for (int i = 1; i < open.Count; i++)
                {
                    if (open[i].f < minF)
                    {
                        minF = open[i].f;
                        pick = i;
                    }
                }
                int curIdx = open[pick].idx;
                open[pick] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);

                if (closed[curIdx]) continue;
                closed[curIdx] = true;

                int cx = curIdx % GridW;
                int cy = curIdx / GridW;
                float ch = Heuristic(cx, cy, goal.x, goal.y);
                if (ch < bestH)
                {
                    bestH = ch;
                    bestIdx = curIdx;
                }

                if (curIdx == goalIdx)
                {
                    bestIdx = goalIdx;
                    break;
                }

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + dx[d];
                    int ny = cy + dy[d];
                    if (!IsCellWalkable(nx, ny)) continue;
                    // Prevent diagonal corner cutting through obstacles
                    if (d >= 4 && (!IsCellWalkable(cx + dx[d], cy) || !IsCellWalkable(cx, cy + dy[d])))
                        continue;

                    int nIdx = ToIndex(nx, ny);
                    if (closed[nIdx]) continue;

                    float ng = gScore[curIdx] + stepCost[d];
                    if (ng < gScore[nIdx])
                    {
                        cameFrom[nIdx] = curIdx;
                        gScore[nIdx] = ng;
                        open.Add((nIdx, ng + Heuristic(nx, ny, goal.x, goal.y)));
                    }
                }
            }

            if (bestIdx == startIdx) return;

            var cellPath = new List<Vector2Int>();
            int trace = bestIdx;
            while (trace != -1 && trace != startIdx)
            {
                cellPath.Add(new Vector2Int(trace % GridW, trace / GridW));
                trace = cameFrom[trace];
            }
            cellPath.Reverse();

            // Convert and simplify collinear waypoints so movement is silky smooth
            for (int i = 0; i < cellPath.Count; i++)
                waypoints.Add(CellToWorld(cellPath[i]));

            if (waypoints.Count > 0 && IsCellWalkable(WorldToCell(goalWorld)) && bestIdx == goalIdx)
                waypoints[waypoints.Count - 1] = goalWorld;
        }

        void ClearPath()
        {
            waypoints.Clear();
            waypointIndex = 0;
            pendingArrivalCallback = null;
        }

        void UpdateFacing(float dx)
        {
            if (avatarRenderer != null && Mathf.Abs(dx) > 0.001f)
                avatarRenderer.flipX = dx < 0f;
        }

        bool IsCellWalkable(Vector2Int c) => IsCellWalkable(c.x, c.y);

        bool IsCellWalkable(int x, int y)
        {
            if (walkGrid == null || x < 0 || x >= GridW || y < 0 || y >= GridH) return false;
            return walkGrid[x, y];
        }

        Vector2Int FindNearestWalkableCell(Vector2Int origin)
        {
            int ox = Mathf.Clamp(origin.x, 0, GridW - 1);
            int oy = Mathf.Clamp(origin.y, 0, GridH - 1);
            if (IsCellWalkable(ox, oy)) return new Vector2Int(ox, oy);

            for (int r = 1; r < Mathf.Max(GridW, GridH); r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (IsCellWalkable(ox + dx, oy - r)) return new Vector2Int(ox + dx, oy - r);
                    if (IsCellWalkable(ox + dx, oy + r)) return new Vector2Int(ox + dx, oy + r);
                }
                for (int dy = -r + 1; dy <= r - 1; dy++)
                {
                    if (IsCellWalkable(ox - r, oy + dy)) return new Vector2Int(ox - r, oy + dy);
                    if (IsCellWalkable(ox + r, oy + dy)) return new Vector2Int(ox + r, oy + dy);
                }
            }
            return new Vector2Int(GridW / 2, GridH / 3);
        }

        static int ToIndex(int x, int y) => y * GridW + x;

        static float Heuristic(int x0, int y0, int x1, int y1)
        {
            int ax = Mathf.Abs(x1 - x0);
            int ay = Mathf.Abs(y1 - y0);
            return (ax + ay) + (1.4142f - 2f) * Mathf.Min(ax, ay);
        }

        static Vector2Int WorldToCell(Vector2 w)
        {
            float u = (w.x + StageHalfW) / (StageHalfW * 2f);
            float v = (w.y + StageHalfH) / (StageHalfH * 2f);
            int x = Mathf.Clamp(Mathf.FloorToInt(u * GridW), 0, GridW - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(v * GridH), 0, GridH - 1);
            return new Vector2Int(x, y);
        }

        static Vector2 CellToWorld(Vector2Int c)
        {
            float u = (c.x + 0.5f) / GridW;
            float v = (c.y + 0.5f) / GridH;
            return new Vector2(u * StageHalfW * 2f - StageHalfW, v * StageHalfH * 2f - StageHalfH);
        }

        static Vector2 ClampStage(Vector2 p)
        {
            return new Vector2(
                Mathf.Clamp(p.x, -StageHalfW + 0.35f, StageHalfW - 0.35f),
                Mathf.Clamp(p.y, MinFootY, StageHalfH - 0.45f));
        }
    }
}
