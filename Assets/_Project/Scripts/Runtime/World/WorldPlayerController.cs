using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Aoqi.Runtime.World
{
    public sealed class WorldPlayerController : MonoBehaviour
    {
        // Exact 1:1 world mapping for 1920x1120 scene at PPU 100 -> [-9.6..9.6] x [-5.6..5.6]
        public const float StageHalfW = WorldGridPathfinder.StageHalfW;
        public const float StageHalfH = WorldGridPathfinder.StageHalfH;

        const int GridW = WorldGridPathfinder.GridW;
        const int GridH = WorldGridPathfinder.GridH;
        const float MinFootY = WorldGridPathfinder.MinFootY;

        [Header("Visuals")]
        [SerializeField] SpriteRenderer avatarRenderer;
        [SerializeField] Sprite boySprite;
        [SerializeField] Sprite girlSprite;
        [SerializeField] TMP_Text nameLabel;

        [Header("Movement")]
        // Dedicated field so legacy scene-serialized moveSpeed=5.6 does not override the tuned 4.0 feel.
        [SerializeField] float baseMoveSpeed = 4.0f;

        bool[,] walkGrid;
        readonly List<WorldPoint> pathPoints = new();
        readonly List<Vector2> waypoints = new();
        int waypointIndex;

        static WorldPoint ToPoint(Vector2 v) => new WorldPoint(v.x, v.y);
        static Vector2 ToVec(WorldPoint p) => new Vector2(p.X, p.Y);
        bool movementLocked;
        Action pendingArrivalCallback;

        GameFlowManager flow;
        PaperdollAssetStore assets;
        MeshRenderer nameMeshRenderer;
        WorldPaperdollView view;
        WorldCompanionLayer companions;
        WorldGroundMoveMarker groundMarker;
        Material nameLabelMaterial;

        bool visible = true, flying;
        bool isMovingThisFrame;
        Vector2 activeMoveDir;
        int aim;
        int castFrame = -1;
        float speedMultiplier = 1f;

        PaperdollAssetStore EnsureAssets() =>
            assets ? assets : (assets = GetComponent<PaperdollAssetStore>() ?? gameObject.AddComponent<PaperdollAssetStore>());

        public bool IsAimingMagic => aim > 0;
        public PaperdollCatalog Catalog => EnsureAssets().Catalog;

        void Awake() => EnsureAssets();

        void Start()
        {
            flow = GameFlowManager.EnsureInstance();
            EnsureAssets();
            EnsurePlayerSortingAndNameStyle();
            if (Catalog == null) return;
            flow.OnSaveUpdated += SaveUpdated;
            RefreshAppearanceFromSave();
        }

        void OnDestroy()
        {
            if (flow) flow.OnSaveUpdated -= SaveUpdated;
            if (companions) Destroy(companions.gameObject);
            if (groundMarker) Destroy(groundMarker.gameObject);
            if (nameLabelMaterial) Destroy(nameLabelMaterial);
        }

        void EnsurePlayerSortingAndNameStyle()
        {
            if (nameLabel == null) return;

            // Position directly beneath the feet & official blue SelectedSymbol ring (matches official Flash Player.as)
            float parentScale = Mathf.Max(0.01f, transform.lossyScale.x);
            var rt = nameLabel.rectTransform;
            rt.localPosition = new Vector3(0f, -0.44f / parentScale, 0f);

            // Official high-contrast style: deep charcoal text + crisp white outline (legible on bright marble & dark grass)
            nameLabel.color = new Color32(22, 24, 30, 255);
            nameLabel.fontStyle |= FontStyles.Bold;
            nameLabel.fontSize = 3.1f;

            nameMeshRenderer = nameLabel.GetComponent<MeshRenderer>();

            if (nameLabelMaterial == null && nameLabel.fontSharedMaterial != null)
            {
                nameLabelMaterial = new Material(nameLabel.fontSharedMaterial) { name = "PlayerNameOutlineMat" };
                nameLabelMaterial.EnableKeyword("OUTLINE_ON");
                if (nameLabelMaterial.HasProperty(ShaderUtilities.ID_OutlineColor))
                    nameLabelMaterial.SetColor(ShaderUtilities.ID_OutlineColor, Color.white);
                if (nameLabelMaterial.HasProperty(ShaderUtilities.ID_OutlineWidth))
                    nameLabelMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.28f);
                if (nameLabelMaterial.HasProperty(ShaderUtilities.ID_FaceDilate))
                    nameLabelMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, 0.08f);
                nameLabel.fontMaterial = nameLabelMaterial;
            }
        }

        void SaveUpdated(PlayerSaveProfile save) => RefreshAppearanceFromSave();

        public void RefreshAppearanceFromSave()
        {
            if (Catalog == null || flow.ActiveSave == null) return;
            EnsurePlayerSortingAndNameStyle();
            var save = flow.ActiveSave;
            var data = save.Paperdoll;
            bool persist = PaperdollService.SyncOwnedPetMounts(save, Catalog) > 0;
            persist |= PaperdollService.RemoveBaseItems(data, Catalog);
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
                view = new GameObject("Paperdoll").AddComponent<WorldPaperdollView>();
                view.transform.SetParent(transform, false);
                view.Initialize(assets);

                companions = new GameObject("Companions").AddComponent<WorldCompanionLayer>();
                companions.transform.SetParent(transform.parent, false);
                companions.Initialize(assets, view);

                groundMarker = new GameObject("GroundMoveMarker").AddComponent<WorldGroundMoveMarker>();
                groundMarker.transform.SetParent(transform.parent, false);
                groundMarker.Initialize(assets);

                SetAvatarVisible(visible);
            }
            if (flying != data.IsFlying)
            {
                ClearPath();
                flying = data.IsFlying;
                if (!flying && walkGrid != null && !WorldGridPathfinder.IsWalkable(walkGrid, WorldGridPathfinder.WorldToCell(ToPoint(transform.position))))
                {
                    Vector2 safe = ToVec(WorldGridPathfinder.CellToWorld(
                        WorldGridPathfinder.FindNearestWalkable(walkGrid, WorldGridPathfinder.WorldToCell(ToPoint(transform.position)))));
                    transform.position = new Vector3(safe.x, safe.y, 0f);
                }
            }
            speedMultiplier = Catalog.SpeedMultipliers[flying ? "fly" : data.ActiveMountSkinId > 0 ? "ride" : "walk"];
            view.Apply(data);
            companions.Refresh(save);
            UpdatePlayerDepthSort();
            if (persist) flow.SaveActive();
        }

        void UpdatePlayerDepthSort()
        {
            // Strict official Flash DepthManager rule: ALWAYS sort by ground-projection foot Y
            // (including flying state, where transform.position stays on the ground shadow projection).
            // Pure Renderer.sortingOrder (stride 80 per band, zero SortingGroup) guarantees exact
            // occlusion parity with WildPets, FollowPets, NPCs, and map overlap props.
            int baseOrder = WorldDepthSort.EntityBaseOrder(transform.position.y);
            if (view) view.SetBaseOrder(baseOrder);
            if (avatarRenderer) avatarRenderer.sortingOrder = baseOrder + WorldDepthSort.StandardVisualOffset;
            if (nameMeshRenderer) nameMeshRenderer.sortingOrder = baseOrder + WorldDepthSort.NameLabelOffset;
        }

        void LateUpdate()
        {
            UpdatePlayerDepthSort();
            if (view && visible) view.Tick(isMovingThisFrame, activeMoveDir, Time.deltaTime);
            isMovingThisFrame = false;
        }

        public void EnterShootAimMode(int shootCardId)
        {
            if (!view || !Catalog.ShootCards.Exists(c => c.Id == shootCardId)) return;
            ClearPath();
            aim = shootCardId;
        }

        public void CancelShootAimMode() => aim = 0;

        internal event Action<int, Vector2> MagicLanded;

        public void CastMagicAt(int shootCardId, Vector2 worldTarget)
        {
            var card = Catalog?.ShootCards.Find(c => c.Id == shootCardId);
            if (!view || card == null) return;
            castFrame = Time.frameCount;
            CancelShootAimMode();
            ClearPath();
            // Origin aligned to actual foot-center player coordinate (chest/hand height above feet)
            Vector2 origin = (Vector2)transform.position + Vector2.up * (flying ? 1.40f : 0.92f);
            view.Shoot(worldTarget - (Vector2)transform.position);
            origin.x += view.Right ? 0.45f : -0.45f;
            WorldMagicShootFx.Launch(assets, card, origin, worldTarget, () => MagicLanded?.Invoke(shootCardId, worldTarget));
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
            EnsurePlayerSortingAndNameStyle();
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
            if (!visible)
            {
                CancelShootAimMode();
                if (groundMarker) groundMarker.Dismiss(true);
            }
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

            Vector2 clamped = ToVec(WorldGridPathfinder.ClampStage(ToPoint(targetWorld)));
            ComputePathTo(clamped);

            if (waypoints.Count == 0)
            {
                onArrived?.Invoke();
                return;
            }

            if (groundMarker) groundMarker.ShowTarget(waypoints[waypoints.Count - 1], flying);
            pendingArrivalCallback = onArrived;
        }

        public void CancelPendingArrival()
        {
            pendingArrivalCallback = null;
        }

        public void PlaceInScene(Vector2 preferredPos, Texture2D obsMask)
        {
            BuildWalkGrid(obsMask);
            GridCell startCell = WorldGridPathfinder.FindNearestWalkable(walkGrid, WorldGridPathfinder.WorldToCell(ToPoint(preferredPos)));
            Vector2 startWorld = ToVec(WorldGridPathfinder.CellToWorld(startCell));
            transform.position = new Vector3(startWorld.x, startWorld.y, 0f);
            ClearPath();
            CancelShootAimMode();
            UpdatePlayerDepthSort();
            if (companions) companions.Snap();
        }

        void BuildWalkGrid(Texture2D obsMask)
        {
            walkGrid = new bool[GridW, GridH];
            for (int gx = 0; gx < GridW; gx++)
            {
                for (int gy = 0; gy < GridH; gy++)
                {
                    Vector2 w = ToVec(WorldGridPathfinder.CellToWorld(new GridCell(gx, gy)));
                    if (w.x < -StageHalfW + WorldGridPathfinder.MarginX
                        || w.x > StageHalfW - WorldGridPathfinder.MarginX
                        || w.y < MinFootY
                        || w.y > StageHalfH - WorldGridPathfinder.MarginTop)
                    {
                        walkGrid[gx, gy] = false;
                        continue;
                    }

                    if (obsMask == null)
                    {
                        walkGrid[gx, gy] = true;
                        continue;
                    }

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
                MoveKeyboardStep(dir, baseMoveSpeed * speedMultiplier * Time.deltaTime);
                return;
            }

            // Click-to-walk via official 120x70 A* + CanLine straight-line string-pulling
            if (Input.GetMouseButtonDown(0))
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                    return;

                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 world = cam.ScreenToWorldPoint(Input.mousePosition);
                    Vector2 clickWorld = ToVec(WorldGridPathfinder.ClampStage(new WorldPoint(world.x, world.y)));
                    ComputePathTo(clickWorld);
                    if (waypoints.Count > 0)
                    {
                        if (groundMarker) groundMarker.ShowTarget(waypoints[waypoints.Count - 1], flying);
                        MouseClickRippleEffect.SuppressFrame(Time.frameCount);
                    }
                }
            }

            // Continuous multi-waypoint stepping (zero lost distance or hesitation at corners!)
            if (waypointIndex < waypoints.Count)
            {
                float remaining = baseMoveSpeed * speedMultiplier * Time.deltaTime;
                while (remaining > 0.0001f && waypointIndex < waypoints.Count)
                {
                    Vector2 cur = transform.position;
                    Vector2 target = waypoints[waypointIndex];
                    Vector2 seg = target - cur;
                    float dist = seg.magnitude;
                    if (dist <= remaining + 0.0005f)
                    {
                        transform.position = new Vector3(target.x, target.y, 0f);
                        remaining -= dist;
                        if (dist > 0.0001f)
                        {
                            activeMoveDir = seg;
                            isMovingThisFrame = true;
                            UpdateLegacyFacing(seg.x);
                        }
                        waypointIndex++;
                    }
                    else
                    {
                        Vector2 next = cur + seg * (remaining / dist);
                        transform.position = new Vector3(next.x, next.y, 0f);
                        activeMoveDir = seg;
                        isMovingThisFrame = true;
                        UpdateLegacyFacing(seg.x);
                        remaining = 0f;
                    }
                }

                if (waypointIndex >= waypoints.Count)
                {
                    if (groundMarker) groundMarker.Dismiss();
                    if (pendingArrivalCallback != null)
                    {
                        var cb = pendingArrivalCallback;
                        pendingArrivalCallback = null;
                        cb.Invoke();
                    }
                }
            }
        }

        void MoveKeyboardStep(Vector2 dir, float step)
        {
            Vector2 cur = transform.position;
            Vector2 candidate = ToVec(WorldGridPathfinder.ClampStage(ToPoint(cur + dir * step)));

            if (flying)
            {
                transform.position = new Vector3(candidate.x, candidate.y, 0f);
                activeMoveDir = dir;
                isMovingThisFrame = (candidate - cur).sqrMagnitude > 1e-8f;
                UpdateLegacyFacing(dir.x);
                return;
            }

            // Auto-recover if standing on a blocked boundary cell
            if (!WorldGridPathfinder.IsWorldWalkable(walkGrid, ToPoint(cur)))
            {
                Vector2 safe = ToVec(WorldGridPathfinder.CellToWorld(
                    WorldGridPathfinder.FindNearestWalkable(walkGrid, WorldGridPathfinder.WorldToCell(ToPoint(cur)))));
                Vector2 recover = Vector2.MoveTowards(cur, safe, step);
                Vector2 rdir = recover - cur;
                transform.position = new Vector3(recover.x, recover.y, 0f);
                activeMoveDir = rdir;
                isMovingThisFrame = rdir.sqrMagnitude > 1e-8f;
                UpdateLegacyFacing(rdir.x);
                return;
            }

            if (WorldGridPathfinder.IsWorldWalkable(walkGrid, ToPoint(candidate)))
            {
                transform.position = new Vector3(candidate.x, candidate.y, 0f);
                activeMoveDir = dir;
                isMovingThisFrame = (candidate - cur).sqrMagnitude > 1e-8f;
                UpdateLegacyFacing(dir.x);
                return;
            }
            var slideX = new Vector2(candidate.x, cur.y);
            if (Mathf.Abs(candidate.x - cur.x) > 0.0005f && WorldGridPathfinder.IsWorldWalkable(walkGrid, ToPoint(slideX)))
            {
                transform.position = new Vector3(slideX.x, slideX.y, 0f);
                activeMoveDir = new Vector2(candidate.x - cur.x, 0f);
                isMovingThisFrame = true;
                UpdateLegacyFacing(candidate.x - cur.x);
                return;
            }
            var slideY = new Vector2(cur.x, candidate.y);
            if (Mathf.Abs(candidate.y - cur.y) > 0.0005f && WorldGridPathfinder.IsWorldWalkable(walkGrid, ToPoint(slideY)))
            {
                transform.position = new Vector3(slideY.x, slideY.y, 0f);
                activeMoveDir = new Vector2(0f, candidate.y - cur.y);
                isMovingThisFrame = true;
            }
        }

        void ComputePathTo(Vector2 goalWorld)
        {
            ClearPath();
            if (flying)
            {
                Vector2 clamped = ToVec(WorldGridPathfinder.ClampStage(ToPoint(goalWorld)));
                if ((clamped - (Vector2)transform.position).sqrMagnitude >= 0.0025f)
                    waypoints.Add(clamped);
                return;
            }
            WorldGridPathfinder.FindPath(walkGrid, ToPoint(transform.position), ToPoint(goalWorld), pathPoints);
            for (int i = 0; i < pathPoints.Count; i++)
                waypoints.Add(ToVec(pathPoints[i]));
        }

        void ClearPath()
        {
            waypoints.Clear();
            waypointIndex = 0;
            pendingArrivalCallback = null;
            if (groundMarker) groundMarker.Dismiss();
        }

        void UpdateLegacyFacing(float dx)
        {
            if (avatarRenderer != null && Mathf.Abs(dx) > 0.001f)
                avatarRenderer.flipX = dx < 0f;
        }
    }
}
