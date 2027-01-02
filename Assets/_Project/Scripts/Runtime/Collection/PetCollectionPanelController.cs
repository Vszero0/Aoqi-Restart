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
    /// Displays the selected form and launches a read-only trial from the right page.
    /// </summary>
    public sealed partial class PetCollectionPanelController : MonoBehaviour
    {
        static readonly string[] ElementOptions = { "全部", "火", "水", "草", "光", "暗", "电", "风", "土", "武", "机械", "龙",
            "普", "冰", "飞行", "美食", "超能", "幻化", "恶魔", "萌", "战神" };
        static readonly string[] RoleOptions = { "全部", "利爪", "平衡", "肉盾", "魔法", "射击", "治疗", "英雄", "召唤师" };
        static readonly string[] AcquireOptions = { "全部", "野外捕捉", "BOSS克星" };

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
        int openFilterMenu = -1; // -1=none, 0=属性, 1=职业, 2=类型
        bool onlyCollected;
        string searchKeyword = "";
        int currentPage;
        int selectedUnitId;
        bool initialized;

        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;

#pragma warning disable CS0067
        public event Action<string, int> OnGoToWildHabitat;
        public event Action<string> OnGoToChallenge;
#pragma warning restore CS0067
        internal Action<int> OpenPartner { get; set; }
        public event Action OnClosed;

        internal void Bind(
            RectTransform stageParent,
            CollectionAssetStore assetStore,
            PetCollectionCatalog collectionCatalog,
            PlayerSaveProfile save)
        {
            store = assetStore;
            PetTrialArt.Bind(store);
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
            CloseTrial();
            if (focusUnitId > 0)
            {
                selectedUnitId = focusUnitId;
                elementIdx = roleIdx = acquireIdx = 0;
                onlyCollected = false;
                searchKeyword = "";
                searchInput.SetTextWithoutNotify("");
                currentPage = Math.Max(0, catalog.Entries.FindIndex(e => e.UnitId == focusUnitId)) / PageSize;
            }
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            Rebuild();
        }

        public void Close()
        {
            CloseTrial();
            openFilterMenu = -1;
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
            var textLbl = store.Label(inputBg.transform, "", 0, 0, input.W, input.H, 23, CollectionAssetStore.Hex(0x3c240e), TextAnchor.MiddleLeft, true);
            textLbl.supportRichText = false;
            textLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            var phLbl = store.Label(inputBg.transform, "输入精灵名/序号", 0, 0, input.W, input.H, 23, CollectionAssetStore.Hex(0x87725e), TextAnchor.MiddleLeft);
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

            // The right page and its trial must refer to one of the nine visible slots.
            int selectedIndex = filtered.FindIndex(e => e.UnitId == selectedUnitId);
            if (filtered.Count > 0 && (selectedIndex < 0 || selectedIndex / PageSize != currentPage))
                selectedUnitId = filtered[currentPage * PageSize].UnitId;

            // Close button
            var closeImg = store.PlaceSprite(coreGroup, "btn_close", true);
            if (closeImg != null) store.BindClick(closeImg, Close);

            // Top 3 official filter buttons -> toggle their official popup selector sub-UI
            PlaceFilterButton("btn_filter_attr", 0, elementIdx > 0 ? store.GetElementIcon(ElementOptions[elementIdx]) : null);
            PlaceFilterButton("btn_filter_role", 1, roleIdx > 0 ? store.GetRoleIcon(RoleOptions[roleIdx]) : null);
            PlaceFilterButton("btn_filter_type", 2, null, acquireIdx > 0);

            // Search trigger & "Only Collected" toggle
            var searchBtn = store.PlaceSprite(coreGroup, "btn_search", true);
            if (searchBtn != null) store.BindClick(searchBtn, () => { currentPage = 0; Rebuild(); });

            var toggleBtn = store.PlaceSprite(coreGroup, onlyCollected ? "btn_online" : "btn_online_off", true);
            if (toggleBtn != null)
                store.BindClick(toggleBtn, () => { onlyCollected = !onlyCollected; currentPage = 0; Rebuild(); });
            var toggle = store.Entry("btn_online");
            store.Label(coreGroup, "只看已收集", toggle.X + toggle.W + 6, toggle.Y, 165, toggle.H, 24,
                CollectionAssetStore.Hex(0x482810), TextAnchor.MiddleLeft, true);

            var filters = new List<string>();
            if (elementIdx != 0) filters.Add(ElementOptions[elementIdx]);
            if (roleIdx != 0) filters.Add(RoleOptions[roleIdx]);
            if (acquireIdx != 0) filters.Add(AcquireOptions[acquireIdx]);
            if (filters.Count > 0)
                store.Label(coreGroup, "当前筛选：" + string.Join(" · ", filters), 1050, 565, 530, 36, 23,
                    CollectionAssetStore.Hex(0x9e3d0a), TextAnchor.MiddleLeft, true);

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
                store.Label(coreGroup, entry.Name, slotRect.X + 4, slotRect.Y + slotRect.H + 8, slotRect.W - 8, 34, 24,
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
            Field("txtPage", $"{currentPage + 1} / {totalPages}", 26, true);

            // Right page: Detailed official dossier + 「去获得」 Go-To button
            var selected = filtered.Find(e => e.UnitId == selectedUnitId);
            if (selected != null) BuildRightPage(selected);
            else store.Label(coreGroup, "未找到符合条件的精灵", 1020, 550, 520, 60, 28, CollectionAssetStore.Hex(0x6b4b2a), TextAnchor.MiddleCenter, true);

            // Official popup filter sub-UI (rendered on top of book contents so it never gets occluded)
            if (openFilterMenu >= 0)
                BuildFilterPopup(openFilterMenu);
        }

        void PlaceFilterButton(string spriteKey, int menuIdx, Sprite activeBadgeIcon = null, bool showActiveDot = false)
        {
            var img = store.PlaceSprite(coreGroup, spriteKey, true);
            if (img == null) return;
            store.BindClick(img, () =>
            {
                openFilterMenu = openFilterMenu == menuIdx ? -1 : menuIdx;
                Rebuild();
            });

            var entry = store.Entry(spriteKey);
            if (entry == null) return;
            if (activeBadgeIcon != null)
            {
                var badgeRt = CollectionAssetStore.Node(coreGroup, spriteKey + "_Badge", entry.X + entry.W - 42, entry.Y + (entry.H - 34) * 0.5f, 34, 34);
                var badgeImg = badgeRt.gameObject.AddComponent<Image>();
                badgeImg.sprite = activeBadgeIcon;
                badgeImg.preserveAspect = true;
                badgeImg.raycastTarget = false;
            }
            else if (showActiveDot)
            {
                store.Label(coreGroup, "●", entry.X + entry.W - 34, entry.Y + 4, 28, entry.H - 8, 18,
                    CollectionAssetStore.Hex(0xd9480f), TextAnchor.MiddleCenter, true);
            }
        }

        void BuildFilterPopup(int menuIdx)
        {
            // Click anywhere outside the popup to dismiss cleanly
            var dismiss = store.PlaceBox(coreGroup, "FilterPopupDismiss", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight, new Color(0, 0, 0, 0.01f), true);
            store.BindClick(dismiss, () =>
            {
                openFilterMenu = -1;
                Rebuild();
            });

            string anchorKey = menuIdx == 0 ? "btn_filter_attr" : menuIdx == 1 ? "btn_filter_role" : "btn_filter_type";
            var anchor = store.Entry(anchorKey);
            float originX = anchor != null ? anchor.X : 284f;
            float originY = anchor != null ? anchor.Y + anchor.H + 4f : 264f;

            string[] options = menuIdx == 0 ? ElementOptions : menuIdx == 1 ? RoleOptions : AcquireOptions;
            int currentIdx = menuIdx == 0 ? elementIdx : menuIdx == 1 ? roleIdx : acquireIdx;
            int cols = menuIdx == 0 ? 3 : menuIdx == 1 ? 2 : 1;
            float cellW = menuIdx == 0 ? 132f : menuIdx == 1 ? 156f : 196f;
            float cellH = 48f;
            float gap = 8f;
            float pad = 14f;
            int rows = (options.Length + cols - 1) / cols;
            float panelW = pad * 2 + cols * cellW + (cols - 1) * gap;
            float panelH = pad * 2 + rows * cellH + (rows - 1) * gap;

            // Keep popup neatly inside the left book page area
            float panelX = Mathf.Clamp(originX, 240f, 940f - panelW);
            float panelY = originY;

            // Outer warm wood border + inner parchment card matching the V1 open-book palette
            var border = store.PlaceBox(coreGroup, "FilterPopupBorder", panelX - 3, panelY - 3, panelW + 6, panelH + 6, CollectionAssetStore.Hex(0x8c5928), true);
            border.raycastTarget = true;
            var card = store.PlaceBox(coreGroup, "FilterPopupCard", panelX, panelY, panelW, panelH, CollectionAssetStore.Hex(0xfff5e0), true);
            card.raycastTarget = true;

            for (int i = 0; i < options.Length; i++)
            {
                int captured = i;
                int col = i % cols;
                int row = i / cols;
                float x = panelX + pad + col * (cellW + gap);
                float y = panelY + pad + row * (cellH + gap);
                bool isSel = i == currentIdx;

                Color bgColor = isSel ? CollectionAssetStore.Hex(0xffd78c) : CollectionAssetStore.Hex(0xf3e2bf);
                var itemBorder = store.PlaceBox(coreGroup, $"FilterOptBorder_{i}", x - 1, y - 1, cellW + 2, cellH + 2,
                    isSel ? CollectionAssetStore.Hex(0xc45314) : CollectionAssetStore.Hex(0xcab084), false);
                itemBorder.raycastTarget = false;

                var itemBg = store.PlaceBox(coreGroup, $"FilterOpt_{i}", x, y, cellW, cellH, bgColor, true);
                store.BindClick(itemBg, () =>
                {
                    if (menuIdx == 0) elementIdx = captured;
                    else if (menuIdx == 1) roleIdx = captured;
                    else acquireIdx = captured;
                    currentPage = 0;
                    openFilterMenu = -1;
                    Rebuild();
                });

                Sprite icon = null;
                if (i > 0)
                    icon = menuIdx == 0 ? store.GetElementIcon(options[i]) : menuIdx == 1 ? store.GetRoleIcon(options[i]) : null;

                if (icon != null)
                {
                    var icRt = CollectionAssetStore.Node(coreGroup, $"FilterOptIcon_{i}", x + 10, y + (cellH - 32) * 0.5f, 32, 32);
                    var icImg = icRt.gameObject.AddComponent<Image>();
                    icImg.sprite = icon;
                    icImg.preserveAspect = true;
                    icImg.raycastTarget = false;

                    store.Label(coreGroup, options[i], x + 46, y, cellW - 52, cellH, 21,
                        isSel ? CollectionAssetStore.Hex(0x9e2d00) : CollectionAssetStore.Hex(0x482810),
                        TextAnchor.MiddleLeft, isSel);
                }
                else
                {
                    store.Label(coreGroup, options[i], x + 6, y, cellW - 12, cellH, 21,
                        isSel ? CollectionAssetStore.Hex(0x9e2d00) : CollectionAssetStore.Hex(0x482810),
                        TextAnchor.MiddleCenter, isSel);
                }
            }
        }

        void Field(string key, string value, int size, bool centered = false, float top = 0, bool bold = true)
        {
            var r = store.Layout.DictAnchors[key];
            var color = key == "txtName" ? Color.white : CollectionAssetStore.Hex(key == "txtZdl" ? 0xab3400 : 0x3b1f0b);
            var label = store.Label(coreGroup, value ?? "", r.X, r.Y + top, r.W, r.H - top, size, color,
                centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, bold);
            label.supportRichText = false;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 19;
            label.resizeTextMaxSize = size;
            label.lineSpacing = 1.15f;
        }

        void PlacePortrait(int unitId)
        {
            var sprite = store.GetPetPortrait(unitId);
            if (sprite == null) return;
            var circle = store.Layout.DictAnchors["stageCircle"];
            var tex = sprite.texture;
            float boxW = circle.W * 0.90f;
            float boxH = circle.H * 0.90f;
            float scale = Mathf.Min(boxW / tex.width, boxH / tex.height);
            float w = tex.width * scale, h = tex.height * scale;
            float px = circle.X + (circle.W - w) * 0.5f;
            float py = circle.Y + (circle.H - h) * 0.5f;

            var rt = CollectionAssetStore.Node(coreGroup, "Portrait", px, py, w, h);
            var image = rt.gameObject.AddComponent<RawImage>();
            image.texture = tex;
            image.uvRect = new Rect(0, 0, 1, 1);
            image.raycastTarget = false;
        }

        void BuildRightPage(PetCollectionEntry entry)
        {
            bool isCollected = activeSave != null && activeSave.CollectedUnitIds.Contains(entry.UnitId);
            var bio = PetAssetCache.GetPetBio(entry.UnitId, entry.OfficialPetId);

            PlacePortrait(entry.UnitId);
            Field("txtName", entry.Name, 27, true);
            Field("txtJob", entry.Role, 26);
            Field("txtAtt", entry.Element, 26);
            Field("txtWeight", bio?.Weight, 24);
            Field("txtHeight", bio?.Height, 24);
            Field("txtHobby", bio?.Favour, 24);
            Field("txtZdl", entry.RecommendedPower.ToString(), 27, true);
            Field("txtGetWay", entry.AcquireLabel, 24);
            // The Flash field includes the baked heading row. Start below that row.
            Field("txtStory", bio?.Desc, 23, top: 40, bold: false);

            var progress = CollectionService.GetCollectionProgress(catalog, activeSave);
            var status = isCollected ? "已收集" : "未收集";
            var ink = CollectionAssetStore.Hex(0x482810);
            store.Label(coreGroup, $"图鉴收集 {progress.Collected}/{progress.Total}", 1048, 528, 185, 42, 23,
                ink, TextAnchor.MiddleLeft, true);
            store.Label(coreGroup, status, 1234, 528, 86, 42, 23, ink, TextAnchor.MiddleCenter, true);
            store.Label(coreGroup, $"No.{entry.OfficialPetId:D4}", 1324, 528, 112, 42, 23,
                ink, TextAnchor.MiddleCenter, true);

            BuildTrialEntry(entry);

            // Evolution entries share the acquisition route of the base form.
            int partner = entry.TargetId == TrainerTrial.Route ? 3 : ChallengeCoreService.XiaoNuoPartnerIndex(entry.UnitId);
            bool canGo = OpenPartner != null && partner is 1 or 2 or 3;
            var goImg = store.PlaceSprite(coreGroup, "btn_go", canGo);
            if (goImg == null) return;
            if (canGo)
                store.BindClick(goImg, () => { Close(); OpenPartner(partner); });
            else
            {
                goImg.color = new Color(0.55f, 0.55f, 0.55f, 0.65f);
                goImg.raycastTarget = false;
            }
        }
    }
}
