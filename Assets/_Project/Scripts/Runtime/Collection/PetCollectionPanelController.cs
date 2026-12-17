using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Collection
{
    /// <summary>
    /// 1:1 Official Classic V1 Pet Dictionary (petcollection_res.swf / PetCollectionPanel).
    /// Serves as the unified entry hub for both Wild Capture and Boss Challenge gameplay via the official 「去获得」 button.
    /// </summary>
    public sealed class PetCollectionPanelController : MonoBehaviour
    {
        static readonly string[] ElementOptions = { "全部", "火", "水", "草", "光", "暗", "电", "风", "土", "武", "机械", "龙" };
        static readonly string[] RoleOptions = { "全部", "利爪", "平衡", "肉盾", "魔法", "射击", "治疗" };
        static readonly string[] AcquireOptions = { "全部", "野外捕捉", "精灵挑战", "初始/进化" };

        const int PageSize = 9;

        CollectionAssetStore store;
        PetCollectionCatalog catalog;
        PlayerSaveProfile activeSave;

        RectTransform panelRoot;
        RectTransform staticGroup;
        RectTransform coreGroup;
        RectTransform optionalGroup;
        InputField searchInput;

        int elementIdx;
        int roleIdx;
        int acquireIdx;
        bool onlyCollected;
        string searchKeyword = "";
        int currentPage;
        int selectedUnitId;
        bool initialized;

        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;

        public event Action<string, int> OnGoToWildHabitat;
        public event Action<string> OnGoToChallenge;
        public event Action OnClosed;

        internal void Bind(
            RectTransform stageParent,
            CollectionAssetStore assetStore,
            PetCollectionCatalog collectionCatalog,
            PlayerSaveProfile save)
        {
            store = assetStore;
            catalog = collectionCatalog;
            activeSave = save;
            EnsureBound(stageParent);
        }

        public void UpdateSave(PlayerSaveProfile save)
        {
            activeSave = save;
            if (IsOpen) Rebuild();
        }

        public void Open(int focusUnitId = 0)
        {
            if (!initialized) return;
            if (focusUnitId > 0) selectedUnitId = focusUnitId;
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            Rebuild();
        }

        public void Close()
        {
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        void EnsureBound(RectTransform stageParent)
        {
            if (initialized) return;
            initialized = true;

            panelRoot = CollectionAssetStore.Node(stageParent, "PetCollectionV1Panel", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            staticGroup = CollectionAssetStore.Node(panelRoot, "01_Frame_Static", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            coreGroup = CollectionAssetStore.Node(panelRoot, "02_Core_Classic", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            optionalGroup = CollectionAssetStore.Node(panelRoot, "03_Modern_Optional", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);

            // 01_Frame_Static: Dimmer + Official V1 Open Book + Right-page Magic Circle
            store.PlaceBox(staticGroup, "BackdropDimmer", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight, new Color(0, 0, 0, 0.56f), true);
            store.PlaceSprite(staticGroup, "book_bg");
            store.PlaceSprite(staticGroup, "stage_circle");

            var input = store.Layout.DictAnchors["txtInput"];
            var inputBg = store.PlaceBox(staticGroup, "SearchInputBox", input.X, input.Y, input.W, input.H, Color.clear, true);
            inputBg.gameObject.AddComponent<RectMask2D>();
            searchInput = inputBg.gameObject.AddComponent<InputField>();
            var textLbl = store.Label(inputBg.transform, "", 0, 0, input.W, input.H, 20, CollectionAssetStore.Hex(0x3c240e), TextAnchor.MiddleLeft);
            textLbl.supportRichText = false;
            textLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            var phLbl = store.Label(inputBg.transform, "输入精灵名/序号", 0, 0, input.W, input.H, 20, CollectionAssetStore.Hex(0x87725e), TextAnchor.MiddleLeft);
            searchInput.textComponent = textLbl;
            searchInput.placeholder = phLbl;
            searchInput.onValueChanged.AddListener(val =>
            {
                searchKeyword = val ?? "";
                currentPage = 0;
                Rebuild();
            });

            panelRoot.gameObject.SetActive(false);
        }

        void Rebuild()
        {
            CollectionAssetStore.ClearChildren(coreGroup);
            if (catalog == null) return;

            var filtered = CollectionService.FilterCatalog(
                catalog, activeSave,
                ElementOptions[elementIdx],
                RoleOptions[roleIdx],
                AcquireOptions[acquireIdx],
                searchKeyword,
                onlyCollected);

            int totalPages = Mathf.Max(1, (filtered.Count + PageSize - 1) / PageSize);
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);

            if (filtered.Count > 0 && !filtered.Exists(e => e.UnitId == selectedUnitId))
                selectedUnitId = filtered[0].UnitId;

            // Close button
            var closeImg = store.PlaceSprite(coreGroup, "btn_close", true);
            if (closeImg != null) store.BindClick(closeImg, Close);

            // Top 3 official filter buttons
            PlaceFilterButton("btn_filter_attr", () =>
            {
                elementIdx = (elementIdx + 1) % ElementOptions.Length;
                currentPage = 0;
                Rebuild();
            });
            PlaceFilterButton("btn_filter_role", () =>
            {
                roleIdx = (roleIdx + 1) % RoleOptions.Length;
                currentPage = 0;
                Rebuild();
            });
            PlaceFilterButton("btn_filter_type", () =>
            {
                acquireIdx = (acquireIdx + 1) % AcquireOptions.Length;
                currentPage = 0;
                Rebuild();
            });

            // Search trigger & "Only Collected" toggle
            var searchBtn = store.PlaceSprite(coreGroup, "btn_search", true);
            if (searchBtn != null) store.BindClick(searchBtn, () => { currentPage = 0; Rebuild(); });

            var toggleBtn = store.PlaceSprite(coreGroup, onlyCollected ? "btn_online" : "btn_online_off", true);
            if (toggleBtn != null)
                store.BindClick(toggleBtn, () => { onlyCollected = !onlyCollected; currentPage = 0; Rebuild(); });
            var toggle = store.Entry("btn_online");
            store.Label(coreGroup, "只看已收集", toggle.X + toggle.W + 6, toggle.Y, 155, toggle.H, 22,
                CollectionAssetStore.Hex(0x482810), TextAnchor.MiddleLeft);

            var filters = new List<string>();
            if (elementIdx != 0) filters.Add(ElementOptions[elementIdx]);
            if (roleIdx != 0) filters.Add(RoleOptions[roleIdx]);
            if (acquireIdx != 0) filters.Add(AcquireOptions[acquireIdx]);
            if (filters.Count > 0)
                store.Label(coreGroup, "筛选    " + string.Join(" · ", filters), 1050, 722, 520, 30, 20,
                    CollectionAssetStore.Hex(0x854318), TextAnchor.MiddleLeft);

            // Left page 3x3 official pet slots
            int startIdx = currentPage * PageSize;
            for (int i = 0; i < PageSize; i++)
            {
                if (i >= store.Layout.BookSlots.Count) break;
                var slotRect = store.Layout.BookSlots[i];
                var slotImg = store.PlaceSpriteAt(coreGroup, "pet_slot", slotRect.X, slotRect.Y, slotRect.W, slotRect.H, false, false);

                int listIdx = startIdx + i;
                if (listIdx >= filtered.Count) continue;

                var entry = filtered[listIdx];
                bool isCollected = activeSave != null && activeSave.CollectedUnitIds.Contains(entry.UnitId);
                bool isSelected = entry.UnitId == selectedUnitId;

                if (slotImg != null)
                {
                    int capturedId = entry.UnitId;
                    store.BindClick(slotImg, () => { selectedUnitId = capturedId; Rebuild(); });
                }

                // Pet avatar inside slot
                var avatar = store.GetPetAvatar(entry.UnitId);
                if (avatar != null)
                {
                    var avRt = CollectionAssetStore.Node(coreGroup, "Av_" + entry.UnitId, slotRect.X + 17, slotRect.Y + 17, 118, 118);
                    var avImg = avRt.gameObject.AddComponent<Image>();
                    avImg.sprite = avatar;
                    avImg.preserveAspect = true;
                    avImg.raycastTarget = false;
                    if (!isCollected) avImg.color = new Color(0.62f, 0.65f, 0.72f, 0.88f);
                }

                // Element mini icon (top-left)
                var elemSp = store.GetElementIcon(entry.Element);
                if (elemSp != null)
                {
                    var eRt = CollectionAssetStore.Node(coreGroup, "Elem", slotRect.X + 6, slotRect.Y + 6, 30, 30);
                    var eImg = eRt.gameObject.AddComponent<Image>();
                    eImg.sprite = elemSp;
                    eImg.preserveAspect = true;
                    eImg.raycastTarget = false;
                }

                // Collected official ball_1 badge (top-right)
                if (isCollected)
                    store.PlaceSpriteAt(coreGroup, "ball_1", slotRect.X + slotRect.W - 36, slotRect.Y + 6, 30, 30, true, false);

                // Name bar at bottom of slot
                store.Label(coreGroup, entry.Name, slotRect.X + 4, slotRect.Y + slotRect.H + 10, slotRect.W - 8, 30, 21,
                    isSelected ? CollectionAssetStore.Hex(0xb83a00) : CollectionAssetStore.Hex(0x3c240e),
                    TextAnchor.MiddleCenter, true);
            }

            // Pagination buttons
            var prevBtn = store.PlaceSprite(coreGroup, "btn_prev", true);
            if (prevBtn != null)
            {
                prevBtn.color = currentPage > 0 ? Color.white : new Color(1, 1, 1, 0.4f);
                store.BindClick(prevBtn, () => { if (currentPage > 0) { currentPage--; Rebuild(); } });
            }
            var nextBtn = store.PlaceSprite(coreGroup, "btn_next", true);
            if (nextBtn != null)
            {
                nextBtn.color = currentPage < totalPages - 1 ? Color.white : new Color(1, 1, 1, 0.4f);
                store.BindClick(nextBtn, () => { if (currentPage < totalPages - 1) { currentPage++; Rebuild(); } });
            }
            Field("txtPage", $"{currentPage + 1} / {totalPages}", 24, true);

            // Right page: Detailed official dossier + 「去获得」 Go-To button
            var selected = filtered.Find(e => e.UnitId == selectedUnitId);
            if (selected != null) BuildRightPage(selected);
            else store.Label(coreGroup, "未找到符合条件的精灵", 1020, 550, 520, 60, 28, CollectionAssetStore.Hex(0x6b4b2a), TextAnchor.MiddleCenter, true);
        }

        void PlaceFilterButton(string spriteKey, Action onClick)
        {
            var img = store.PlaceSprite(coreGroup, spriteKey, true);
            if (img == null) return;
            store.BindClick(img, onClick);
        }

        void Field(string key, string value, int size, bool centered = false, float top = 0)
        {
            var r = store.Layout.DictAnchors[key];
            var color = key == "txtName" ? Color.white : CollectionAssetStore.Hex(key == "txtZdl" ? 0xab3400 : 0x482810);
            var label = store.Label(coreGroup, value ?? "", r.X, r.Y + top, r.W, r.H - top, size, color,
                centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            label.supportRichText = false;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 15;
            label.resizeTextMaxSize = size;
        }

        void PlacePortrait(int unitId)
        {
            var sprite = store.GetPetPortrait(unitId);
            if (sprite == null) return;
            var circle = store.Layout.DictAnchors["stageCircle"];
            var clip = CollectionAssetStore.Node(coreGroup, "StageCircle", circle.X, circle.Y, circle.W, circle.H);
            clip.gameObject.AddComponent<RectMask2D>();

            // Starter textures have asymmetric transparent padding. Fit only visible pixels
            // into a square inscribed in the ring, converting top-left bounds to Unity UVs.
            var tex = sprite.texture;
            if (!store.Layout.PortraitBounds.TryGetValue(unitId, out var b))
                b = new CollectionRect { W = tex.width, H = tex.height };
            float scale = 0.70f * Mathf.Min(circle.W / b.W, circle.H / b.H);
            float w = b.W * scale, h = b.H * scale;
            var rt = CollectionAssetStore.Node(clip, "Portrait", (circle.W - w) / 2, (circle.H - h) / 2, w, h);
            var image = rt.gameObject.AddComponent<RawImage>();
            image.texture = tex;
            image.uvRect = new Rect(b.X / tex.width, 1 - (b.Y + b.H) / tex.height, b.W / tex.width, b.H / tex.height);
            image.raycastTarget = false;
        }

        void BuildRightPage(PetCollectionEntry entry)
        {
            bool isCollected = activeSave != null && activeSave.CollectedUnitIds.Contains(entry.UnitId);
            var bio = PetAssetCache.GetPetBio(entry.UnitId, entry.OfficialPetId);

            PlacePortrait(entry.UnitId);
            Field("txtName", entry.Name, 23, true);
            Field("txtJob", entry.Role, 22);
            Field("txtAtt", entry.Element, 22);
            Field("txtWeight", bio?.Weight, 20);
            Field("txtHeight", bio?.Height, 20);
            Field("txtHobby", bio?.Favour, 20);
            Field("txtZdl", entry.RecommendedPower.ToString(), 23, true);
            Field("txtGetWay", entry.AcquireLabel, 21);
            // The Flash field includes the baked heading row. Start below that row.
            Field("txtStory", bio?.Desc, 20, top: 36);

            var progress = CollectionService.GetCollectionProgress(catalog, activeSave);
            var status = isCollected ? "已收集" : "未收集";
            var details = new[] {
                $"图鉴收集  {progress.Collected} / {progress.Total}      {status}    No.{entry.OfficialPetId:D4}",
                "时代分类    " + entry.Category,
                "推荐学习力    " + entry.RecommendStudy,
                "推荐星神    " + entry.RecommendStarGods
            };
            for (int i = 0; i < details.Length; i++)
                store.Label(coreGroup, details[i], 1050, 521 + 54 * i, 520, 36, 23,
                    CollectionAssetStore.Hex(0x482810), TextAnchor.MiddleLeft);

            var goImg = store.PlaceSprite(coreGroup, "btn_go", true);
            if (goImg != null)
            {
                store.BindClick(goImg, () =>
                {
                    if (entry.AcquireMode == PetAcquireMode.BossChallenge)
                        OnGoToChallenge?.Invoke(entry.TargetId);
                    else
                        OnGoToWildHabitat?.Invoke(entry.TargetId, entry.UnitId);
                });
            }
        }
    }
}
