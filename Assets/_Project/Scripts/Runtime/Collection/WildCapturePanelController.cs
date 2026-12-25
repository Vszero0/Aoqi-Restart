using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.Collection
{
    public sealed class WildCapturePanelController : MonoBehaviour
    {
        CollectionAssetStore store;
        PetCollectionCatalog catalog;
        WildEncounterCatalog wild;
        PlayerSaveProfile save;
        Action saveChanged;
        WildHabitatDef habitat;
        RectTransform root, frame, core, actorLayer, titleLayer, player, playerVisual, hovered;
        Texture2D fistCursorTex, shadowTex;
        Sprite shadowSprite;
        readonly List<RectTransform> actors = new();
        Vector2 position;
        float walkPhase;

        const int GridW = 96, GridH = 56, CellSize = 20, Count = GridW * GridH;
        readonly bool[] walkable = new bool[Count];
        readonly int[] parent = new int[Count], cost = new int[Count];
        readonly List<(int cell, int score)> open = new(128);
        readonly Stack<Vector2> turns = new();
        readonly Queue<Vector2> path = new();
        WildEncounterEntry target;
        bool launching;
        public bool IsOpen => root && root.gameObject.activeSelf;
        public event Action OnClosed;
        public event Action OnReturnToDictionary;

        internal void Bind(RectTransform stage, CollectionAssetStore assets, PetCollectionCatalog collection,
            WildEncounterCatalog encounters, PlayerSaveProfile profile, Action changed)
        {
            store = assets;
            catalog = collection;
            wild = encounters;
            save = profile;
            saveChanged = changed;
            if (root) return;
            root = Node(stage, "WildHabitat", 0, 0, 1920, 1120);
            frame = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            core = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
        }

        public void UpdateSave(PlayerSaveProfile profile)
        {
            save = profile;
            if (IsOpen) OpenHabitat(habitat.Id);
        }

        public void Close()
        {
            bool wasOpen = IsOpen;
            ResetHabitat();
            if (wasOpen) OnClosed?.Invoke();
        }

        // Rebuilding a visible habitat must keep the HUD movement lock.
        void ResetHabitat()
        {
            RestoreCursor();
            StopAllCoroutines();
            path.Clear();
            target = null;
            if (root) root.gameObject.SetActive(false);
        }

        public void OpenHabitat(string id, int focusUnitId = 0)
        {
            if (!root || wild.Habitats.Count == 0) return;
            ResetHabitat();
            habitat = wild.Habitats.Find(h => h.Id == id) ?? wild.Habitats[0];
            ClearChildren(frame);
            ClearChildren(core);
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            var map = Node(frame, "Ground", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            map.sprite = store.LoadExternalMapBg(habitat.MapBgAsset);
            var obs = store.LoadExternalMapBg(habitat.MapBgAsset.Replace(".png", "_obs.png"));
            BuildWalkGrid(obs ? obs.texture : null);
            store.BindClick(map, () =>
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, Input.mousePosition, null, out var local);
                Walk(new Vector2(local.x, -local.y), null);
            }, false);

            EnsureCursor();
            actors.Clear();
            actorLayer = Node(core, "Actors", 0, 0, 1920, 1120);
            titleLayer = Node(core, "Titles", 0, 0, 1920, 1120);
            var spawn = new Vector2(700, 880);
            int start = FindNearestWalkableCell(spawn);
            position = start >= 0 ? Center(start) : spawn;
            player = AddActor("Player", position);
            AddShadow(player, 108, 28);
            string key = save.Gender == 1 ? "avatar_girl_official" : "avatar_boy_official";
            playerVisual = store.PlaceSpriteAt(player, key, 0, 0, 160, 198, preserveAspect: true).rectTransform;
            Ground(playerVisual);
            walkPhase = 0;
            store.Label(player, string.IsNullOrWhiteSpace(save.PlayerName) ? "小奥奇" : save.PlayerName,
                -150, 6, 300, 30, 21, Color.white, bold: true, outlineColor: Hex(0x0a1834));
            // Decode both clips before starting any timeline so rare FX cannot skip the normal reveal.
            foreach (var pet in habitat.Encounters) store.LoadClip("wild_fx", pet.IsRare ? "rare" : "normal");
            foreach (var pet in habitat.Encounters) StartCoroutine(Spawn(pet));
            BuildBar();
            if (!obs) store.Tip(core, "缺少地图遮挡数据", 710, 100, 500, 60);
        }

        void BuildBar()
        {
            store.Tip(core, "返回精灵图鉴", 24, 20, 206, 56, 24, () => { Close(); OnReturnToDictionary?.Invoke(); });
            int x = 242;
            foreach (var h in wild.Habitats)
            {
                store.Tip(core, h.Name, x, 20, 206, 56, 24, () => OpenHabitat(h.Id), h == habitat);
                x += 218;
            }
            x = 1280;
            foreach (var ball in catalog.Balls)
            {
                store.Tip(core, "", x, 20, 142, 56);
                store.PlaceSpriteAt(core, ball.IconKey, x + 12, 24, 48, 48);
                store.Label(core, "×" + save.GetItemCount(ball.ItemId), x + 52, 20, 84, 56, 24, Color.white);
                x += 154;
            }
            int need = wild.PityShardsRequired;
            var pet = habitat.Encounters.Find(e => CollectionService.CanExchangePityPet(save, e.UnitId, need));
            if (pet != null)
                store.Tip(core, $"用{need}枚印记领养{pet.Name}", 912, 20, 348, 56, 23, () =>
                {
                    var result = CollectionService.ExchangePityPet(save, pet,
                        uid => GameFlowManager.Instance.ResolvePetMaxHp(uid, pet.MinLevel), need);
                    if (!result.AlreadyClaimed) saveChanged();
                }, true);
        }

        void EnsureCursor()
        {
            if (fistCursorTex) return;
            string file = Path.Combine(Application.dataPath, "_Project",
                store.Entry("wild_fight_icon").Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(file)) return;
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            try
            {
                if (!source.LoadImage(File.ReadAllBytes(file), markNonReadable: false)) return;
                fistCursorTex = new Texture2D(40, 38, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                float scale = Mathf.Min(40f / source.width, 38f / source.height);
                for (int y = 0; y < 38; y++)
                for (int x = 0; x < 40; x++)
                    fistCursorTex.SetPixel(x, y, source.GetPixelBilinear(
                        .5f + (x - 19.5f) / (source.width * scale),
                        .5f + (y - 18.5f) / (source.height * scale)));
                fistCursorTex.Apply(false, false);
            }
            finally { Destroy(source); }
        }

        RectTransform AddActor(string name, Vector2 feet)
        {
            var actor = Node(actorLayer, name, feet.x, feet.y, 0, 0);
            actors.Add(actor);
            SortActors();
            return actor;
        }

        void AddShadow(RectTransform actor, int width, int height)
        {
            if (!shadowSprite)
            {
                shadowTex = new Texture2D(64, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 32; y++)
                for (int x = 0; x < 64; x++)
                {
                    float r = new Vector2((x - 31.5f) / 32, (y - 15.5f) / 16).magnitude;
                    shadowTex.SetPixel(x, y, new Color(0, 0, 0, Mathf.SmoothStep(.34f, 0f, r)));
                }
                shadowTex.Apply(false, true);
                shadowSprite = Sprite.Create(shadowTex, new Rect(0, 0, 64, 32), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            }
            var shadow = Node(actor, "Shadow", -width / 2f, -height / 2f, width, height).gameObject.AddComponent<Image>();
            shadow.sprite = shadowSprite;
            shadow.raycastTarget = false;
        }

        static void Ground(RectTransform art)
        {
            art.pivot = new Vector2(.5f, 0f);
            art.anchoredPosition = Vector2.zero;
        }

        void SortActors()
        {
            actors.Sort((a, b) => b.anchoredPosition.y.CompareTo(a.anchoredPosition.y));
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].GetSiblingIndex() != i) actors[i].SetSiblingIndex(i);
        }

        static int Level(WildEncounterEntry pet) => (pet.MinLevel + pet.MaxLevel) / 2;

        IEnumerator Spawn(WildEncounterEntry pet)
        {
            var clip = store.LoadClip("wild_fx", pet.IsRare ? "rare" : "normal");
            var feet = AddActor(pet.Name, new Vector2(pet.SpawnX, pet.SpawnY));
            var body = Node(feet, "Body", 0, 0, 0, 0);
            AddShadow(body, 104, 26);
            var art = store.PlacePortraitFit(body, pet.UnitId, 0, 0, 156, 150, true).rectTransform;
            Ground(art);
            var hit = store.PlaceBox(body, "Encounter", -78, -150, 156, 150, Color.clear, true);
            float height = art.sizeDelta.y;
            var labelAnchor = Node(titleLayer, pet.Name, pet.SpawnX, pet.SpawnY, 0, 0);
            var title = store.PlaceSlicedSpriteAt(labelAnchor, "wild_pet_title", -108, -height - 42, 216, 35);
            store.Label(title.transform, $"{pet.Name} Lv{Level(pet)}", 0, 0, 216, 35, 23, Hex(0xffdf78));
            title.gameObject.SetActive(false);
            store.BindClick(hit, () => Walk(new Vector2(pet.SpawnX, pet.SpawnY), pet), false);
            store.BindHover(hit, enter =>
            {
                if (!enter) { if (hovered == title.rectTransform) RestoreCursor(); return; }
                if (launching || !IsOpen || !Application.isFocused) return;
                RestoreCursor();
                hovered = title.rectTransform;
                hovered.gameObject.SetActive(true);
                Cursor.visible = true;
                if (fistCursorTex)
                    Cursor.SetCursor(fistCursorTex, new Vector2(fistCursorTex.width * .5f, fistCursorTex.height * .5f), CursorMode.Auto);
            });
            body.gameObject.SetActive(false);
            var movie = store.Movie(feet, clip, 0, 0);
            double start = Time.realtimeSinceStartupAsDouble;
            for (double t = 0; t < clip.Count; t = (Time.realtimeSinceStartupAsDouble - start) * 24)
            {
                movie.sprite = clip.Frames[(int)t];
                if (t >= clip.Reveal - 1) body.gameObject.SetActive(true);
                yield return null;
            }
            Destroy(movie.gameObject);
            body.gameObject.SetActive(true);
            while (IsOpen)
            {
                float bob = Mathf.Sin(Time.unscaledTime * 2.8f + pet.UnitId);
                art.localScale = new Vector3(1f, 1f + bob * .02f, 1f);
                yield return null;
            }
        }

        void RestoreCursor()
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            if (hovered) hovered.gameObject.SetActive(false);
            hovered = null;
        }

        void OnDisable() => RestoreCursor();
        void OnDestroy()
        {
            RestoreCursor();
            Destroy(fistCursorTex);
            Destroy(shadowSprite);
            Destroy(shadowTex);
        }
        void OnApplicationFocus(bool focused) { if (!focused) RestoreCursor(); }

        static Vector2 Center(int cell) =>
            new Vector2(cell % GridW + .5f, cell / GridW + .5f) * CellSize;

        static int Cell(Vector2 p) => (int)p.y / CellSize * GridW + (int)p.x / CellSize;

        static bool InBounds(Vector2 p) => p.x >= 35 && p.x <= 1885 && p.y >= 90 && p.y <= 1085;

        bool CanStand(Vector2 p) => InBounds(p) && walkable[Cell(p)];

        void BuildWalkGrid(Texture2D mask)
        {
            for (int i = 0; i < Count; i++)
            {
                Vector2 p = Center(i);
                walkable[i] = InBounds(p) && (!mask || mask.GetPixel(
                    (int)(p.x * mask.width / 1920), mask.height - 1 - (int)(p.y * mask.height / 1120)).a < .35f);
            }
        }

        int FindNearestWalkableCell(Vector2 p)
        {
            if (CanStand(p)) return Cell(p);
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                if (!walkable[i]) continue;
                float distance = (Center(i) - p).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = i;
            }
            return nearest;
        }

        static int Estimate(int a, int b)
        {
            int dx = Math.Abs(a % GridW - b % GridW), dy = Math.Abs(a / GridW - b / GridW);
            return 10 * Math.Max(dx, dy) + 4 * Math.Min(dx, dy);
        }

        void Walk(Vector2 goal, WildEncounterEntry pet)
        {
            if (launching) return;
            path.Clear();
            target = null;
            int start = Cell(position), end = FindNearestWalkableCell(goal);
            if (end < 0) return;

            Array.Fill(cost, int.MaxValue);
            cost[start] = 0;
            open.Clear();
            open.Add((start, Estimate(start, end)));
            int best = start;
            while (open.Count > 0)
            {
                int pick = 0;
                for (int i = 1; i < open.Count; i++)
                    if (open[i].score < open[pick].score) pick = i;
                int cell = open[pick].cell;
                open[pick] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                if (cost[cell] < 0) continue;
                int current = cost[cell];
                cost[cell] = -1; // Closed. The octile estimate is consistent.
                if (Estimate(cell, end) < Estimate(best, end)) best = cell;
                if (cell == end) break;

                // The blocked margin keeps all eight neighbors inside the array.
                for (int dy = -GridW; dy <= GridW; dy += GridW)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int next = cell + dx + dy;
                    if (!walkable[next] || !walkable[cell + dx] || !walkable[cell + dy]) continue;
                    int score = current + (dx != 0 && dy != 0 ? 14 : 10);
                    if (score >= cost[next]) continue;
                    cost[next] = score;
                    parent[next] = cell;
                    open.Add((next, score + Estimate(next, end)));
                }
            }

            // Trace backwards, retaining only turns and the final destination.
            int direction = 0;
            for (int cell = best; cell != start; cell = parent[cell])
            {
                int step = cell - parent[cell];
                if (step != direction && direction != 0) turns.Push(Center(cell));
                direction = step;
            }
            while (turns.Count > 0) path.Enqueue(turns.Pop());
            if (best == end)
            {
                target = pet;
                path.Enqueue(CanStand(goal) ? goal : Center(end));
            }
            else if (best != start) path.Enqueue(Center(best));
        }

        void MoveKeyboardStep(Vector2 step)
        {
            var slideX = position + new Vector2(step.x, 0);
            var slideY = position + new Vector2(0, step.y);
            if (CanStand(position + step) && CanStand(slideX) && CanStand(slideY)) position += step;
            else if (CanStand(slideX)) position = slideX;
            else if (CanStand(slideY)) position = slideY;
        }

        void Update()
        {
            if (!IsOpen || launching) return;
            var previous = position;
            var input = new Vector2(Input.GetAxisRaw("Horizontal"), -Input.GetAxisRaw("Vertical"));
            float remaining = 560f * Time.deltaTime;
            if (input != Vector2.zero)
            {
                path.Clear();
                target = null;
                var direction = input.normalized;
                while (remaining > 0)
                {
                    float step = Mathf.Min(remaining, CellSize);
                    MoveKeyboardStep(direction * step);
                    remaining -= step;
                }
            }
            else while (path.Count > 0 && remaining > 0)
            {
                var point = path.Peek();
                var next = Vector2.MoveTowards(position, point, remaining);
                remaining -= Vector2.Distance(position, next);
                position = next;
                if (position != point) break;
                path.Dequeue();
            }

            if (position != previous)
            {
                player.anchoredPosition = new Vector2(position.x, -position.y);
                float dx = position.x - previous.x;
                if (Mathf.Abs(dx) > .01f)
                {
                    float facing = dx < 0f ? -1f : 1f;
                    playerVisual.localScale = new Vector3(facing, 1f, 1f);
                }
                walkPhase += Time.deltaTime * 14f;
                playerVisual.anchoredPosition = new Vector2(0, Mathf.Abs(Mathf.Sin(walkPhase)) * 5f);
                SortActors();
            }
            else
            {
                playerVisual.anchoredPosition = Vector2.MoveTowards(playerVisual.anchoredPosition, Vector2.zero, 60f * Time.deltaTime);
                if (playerVisual.anchoredPosition == Vector2.zero) walkPhase = 0;
            }

            if (target != null && (path.Count == 0 || Vector2.Distance(position, new Vector2(target.SpawnX, target.SpawnY)) <= 85f))
                Launch(target);
        }

        void Launch(WildEncounterEntry pet)
        {
            var flow = GameFlowManager.Instance;
            if (flow != null && !flow.TryValidateActiveFormationForBattle(out var qiqiTip))
            {
                RestoreCursor();
                path.Clear();
                target = null;
                GameFlowManager.NotifyQiqi(qiqiTip);
                var error = store.Tip(core, qiqiTip, 460, 104, 1000, 64);
                if (error != null) Destroy(error.gameObject, 4);
                return;
            }

            launching = true;
            RestoreCursor();
            path.Clear();
            target = null;
            try
            {
                int level = Level(pet);
                var team = new int[PlayerSaveProfile.FormationSlotCount];
                var levels = new int[team.Length];
                pet.EscortUnitIds.CopyTo(0, team, 0, Math.Min(team.Length, pet.EscortUnitIds.Count));
                team[0] = pet.UnitId;
                for (int i = 0; i < team.Length; i++) if (team[i] > 0) levels[i] = level;
                var req = flow.CreateBattleRequestFromSave(pet.Id, $"野外遭遇：{pet.Name}", habitat.Id,
                    pet.FormationId, team, levels, (uint)UnityEngine.Random.Range(1, int.MaxValue),
                    rewardsOnWin: new List<RewardEntry> { RewardEntry.Currency(CurrencyIds.Gold, 150, "金币") });
                req.AllowCapture = true;
                string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                req.ReturnSceneName = string.IsNullOrEmpty(activeScene) ? "CollectionPreview" : activeScene;
                req.ReturnToPanel = "wild";
                req.WildHabitatId = habitat.Id;
                req.WildEncounterId = pet.Id;
                req.WildUnitId = pet.UnitId;
                req.WildLevel = level;
                flow.LaunchBattleScene(req);
            }
            catch (Exception ex)
            {
                launching = false;
                var error = store.Tip(core, ex.Message, 460, 104, 1000, 64);
                Destroy(error.gameObject, 4);
            }
        }
    }
}
