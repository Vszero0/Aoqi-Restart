using System;
using System.Collections.Generic;
using System.Reflection;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class TalentReformPanelController : MonoBehaviour
    {
        [Serializable]
        public struct View
        {
            public Button Close, Prev, Next, Cultivate, Help, HelpClose, CompareClose, Keep, Replace;
            public Button[] Slots;
            public Image[] Avatars, Selections, Stars, Arrows;
            public Image Portrait, Element, Role, Crest, ComparePortrait, PreCrest, NextCrest;
            public TMP_Text Name, JobName, AttrName, Tier, Cost, Gold, Toast, Power, PreTier, NextTier;
            public TMP_Text[] Values, FinalStats, OldValues, NewValues;
            public Sprite[] Elements, Roles, Crests;
            public Sprite Filled, Empty, Up, Down, Same;
            public GameObject CompareModal, HelpModal;
        }

        [SerializeField] View ui;
        [SerializeField] PetAssetCache cache;
        public event Action OnClosed;
        public bool IsOpen => gameObject.activeSelf;

        // Raw talent arrays follow Flash row order. Computed snapshots use Core.Stat indices.
        static readonly Stat[] Rows =
            { Stat.PAtk, Stat.PDef, Stat.MAtk, Stat.MDef, Stat.SAtk, Stat.SDef, Stat.Hp, Stat.Speed };
        const int PageSize = 6;
        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        PetCultivationService cultivation;
        List<OwnedPetInstance> pets;
        OwnedPetInstance selected;
        int first;
        bool bound;
        float toastUntil;

        public void Configure(PetAssetCache assets, View view)
        {
            cache = assets;
            ui = view;
        }

        public void RestorePendingRolls()
        {
            if (Flow != null && Save != null) PendingReform.Restore(Save);
        }

        void Awake() => EnsureBound();

        void EnsureBound()
        {
            if (bound || ui.Close == null) return;
            bound = true;
            ui.Close.onClick.AddListener(Close);
            ui.Prev.onClick.AddListener(() => Select(first - PageSize));
            ui.Next.onClick.AddListener(() => Select(first + PageSize));
            for (int i = 0; i < PageSize; i++)
            {
                int slot = i;
                ui.Slots[i].onClick.AddListener(() => Select(first + slot));
            }
            ui.Cultivate.onClick.AddListener(Roll);
            ui.CompareClose.onClick.AddListener(() => ui.CompareModal.SetActive(false));
            ui.Keep.onClick.AddListener(() => Resolve(false));
            ui.Replace.onClick.AddListener(() => Resolve(true));
            if (ui.Help != null && ui.HelpModal != null && ui.HelpClose != null)
            {
                ui.Help.onClick.AddListener(() => ui.HelpModal.SetActive(true));
                ui.HelpClose.onClick.AddListener(() => ui.HelpModal.SetActive(false));
            }
        }

        public void Open(string preferredPetInstanceId = null)
        {
            EnsureBound();
            RestorePendingRolls();
            cultivation = new PetCultivationService(Save, Flow.FullUnitCatalog, Flow.ProgressionConfig, Flow.Cultivation);
            pets = Save.GetBagPets();
            pets.AddRange(Save.GetWarehousePets());
            gameObject.SetActive(true);
            if (ui.HelpModal != null) ui.HelpModal.SetActive(false);
            Select(Math.Max(0, pets.FindIndex(p => p.InstanceId == preferredPetInstanceId)));
        }

        public void Close()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public void HandleEscape()
        {
            if (ui.CompareModal.activeSelf) ui.CompareModal.SetActive(false);
            else if (ui.HelpModal != null && ui.HelpModal.activeSelf) ui.HelpModal.SetActive(false);
            else Close();
        }

        static void Icon(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
        }

        Sprite Crest(ComputedPetSnapshot snapshot) => ui.Crests[Math.Max(0, snapshot.TalentTierIndex - 1)];
        int Cost(ComputedPetSnapshot snapshot) => Flow.Cultivation.ReformGold[snapshot.TalentTierIndex];

        void Select(int index)
        {
            ui.Toast.gameObject.SetActive(false);
            ui.CompareModal.SetActive(false);
            first = index / PageSize * PageSize;
            ui.Prev.interactable = first > 0;
            ui.Next.interactable = first + PageSize < pets.Count;
            for (int slot = 0; slot < PageSize; slot++)
            {
                int i = first + slot;
                bool occupied = i < pets.Count;
                ui.Slots[slot].interactable = occupied;
                Icon(ui.Avatars[slot], occupied ? cache.GetAvatar(pets[i].UnitId) : null);
                if (ui.Selections[slot] != null) ui.Selections[slot].enabled = occupied && i == index;
            }
            selected = pets.Count == 0 ? null : pets[index];
            Refresh();
            if (selected != null && PendingReform.Get(selected) is int[] pending) Compare(pending);
        }

        void Refresh()
        {
            bool hasPet = selected != null;
            ui.Cultivate.interactable = hasPet;
            ui.Gold.text = $"当前金币：{Save.Gold}";
            var snapshot = hasPet ? cultivation.Snapshot(selected) : null;
            var template = hasPet ? PetAssetCache.GetTemplate(selected.UnitId) : null;
            Icon(ui.Portrait, hasPet ? cache.GetPortrait(selected.UnitId) : null);
            Icon(ui.Element, hasPet ? ui.Elements[(int)template.Element] : null);
            Icon(ui.Role, hasPet ? ui.Roles[(int)template.Role] : null);
            if (ui.JobName != null) ui.JobName.text = hasPet ? template.Role.ToString() : "";
            if (ui.AttrName != null) ui.AttrName.text = hasPet ? template.Element.ToString() : "";
            Icon(ui.Crest, hasPet ? Crest(snapshot) : null);
            ui.Name.text = hasPet ? PetAssetCache.GetPetName(selected) : "暂无精灵";
            ui.Tier.text = hasPet ? snapshot.TalentTier : "";
            ui.Cost.text = hasPet ? $"本次培养消耗：{Cost(snapshot)} 金币  |" : "";
            for (int row = 0; row < Rows.Length; row++)
            {
                ui.Values[row].text = hasPet ? selected.TalentValues[row].ToString() : "";
                int count = hasPet ? snapshot.TalentStars[(int)Rows[row]] : 0;
                for (int star = 0; star < 5; star++)
                    Icon(ui.Stars[row * 5 + star], star < count ? ui.Filled : ui.Empty);
            }
        }

        void Roll()
        {
            if (PendingReform.Get(selected) is int[] pending)
            {
                Compare(pending);
                return;
            }
            int cost = Cost(cultivation.Snapshot(selected));
            if (Save.Gold < cost)
            {
                Toast($"金币不足！本次改造需要 {cost} 金币（当前 {Save.Gold} 金币）");
                return;
            }
            var candidate = cultivation.RollTalentReform(selected);
            if (candidate == null) return;
            PendingReform.Store(selected, candidate);
            Flow.SaveActive();
            Refresh();
            Compare(candidate);
        }

        static Color32 ChangeColor(int delta) => delta > 0 ? new Color32(28, 138, 46, 255) :
            delta < 0 ? new Color32(201, 42, 42, 255) : new Color32(58, 31, 10, 255);

        void Compare(int[] pending)
        {
            var preview = new OwnedPetInstance
            {
                InstanceId = selected.InstanceId, UnitId = selected.UnitId, Level = selected.Level,
                EquippedStarGodIds = selected.EquippedStarGodIds,
                TalentValues = (int[])pending.Clone()
            };
            var before = cultivation.Snapshot(selected);
            var after = cultivation.Snapshot(preview);
            int delta = after.TotalPower - before.TotalPower;
            Icon(ui.ComparePortrait, cache.GetPortrait(selected.UnitId));
            ui.Power.text = $"战力 {before.TotalPower} → {after.TotalPower} ({delta:+0;-0;0})";
            ui.Power.color = ChangeColor(delta);
            ui.PreTier.text = before.TalentTier;
            ui.NextTier.text = after.TalentTier;
            Icon(ui.PreCrest, Crest(before));
            Icon(ui.NextCrest, Crest(after));
            for (int row = 0; row < Rows.Length; row++)
            {
                int old = selected.TalentValues[row], next = pending[row];
                ui.FinalStats[row].text = after.FinalStats[(int)Rows[row]].ToString();
                ui.OldValues[row].text = old.ToString();
                ui.NewValues[row].text = next.ToString();
                ui.NewValues[row].color = ChangeColor(next - old);
                Icon(ui.Arrows[row], next > old ? ui.Up : next < old ? ui.Down : ui.Same);
            }
            ui.CompareModal.SetActive(true);
        }

        void Resolve(bool replace)
        {
            bool resolved = replace ? cultivation.AcceptTalentReform(selected) : cultivation.DiscardTalentReform(selected);
            if (!resolved) return;
            PendingReform.Clear(selected);
            Flow.SaveActive();
            ui.CompareModal.SetActive(false);
            Refresh();
            Toast(replace ? $"天赋改造成功！当前天赋：{ui.Tier.text}！" : $"已保留原天赋（{ui.Tier.text}）。");
        }

        void Toast(string message)
        {
            ui.Toast.text = message;
            ui.Toast.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + 3f;
        }

        void Update()
        {
            if (ui.Toast.gameObject.activeSelf && Time.unscaledTime >= toastUntil)
                ui.Toast.gameObject.SetActive(false);
        }
    }

    internal static class PendingReform
    {
        // The service's internal PendingTalent field is JsonIgnore. Mirror paid rolls in the
        // pet's serialized extensions and rehydrate that same field before any potion use.
        const string PendingKey = "talentReform.pending.v1";
        static readonly FieldInfo PendingField = typeof(OwnedPetInstance).GetField(
            "PendingTalent", BindingFlags.Instance | BindingFlags.NonPublic);

        public static int[] Get(OwnedPetInstance pet) => (int[])PendingField.GetValue(pet);

        public static void Store(OwnedPetInstance pet, int[] candidate) =>
            pet.Extensions[PendingKey] = string.Join(",", candidate);

        public static void Clear(OwnedPetInstance pet) => pet.Extensions.Remove(PendingKey);

        public static void Restore(PlayerSaveProfile save)
        {
            foreach (var pet in save.OwnedPets)
            {
                if (!pet.Extensions.TryGetValue(PendingKey, out string value) || PendingField.GetValue(pet) != null)
                    continue;
                var fields = value.Split(',');
                if (fields.Length != 8) continue;
                var values = new int[8];
                int row = 0;
                while (row < values.Length && int.TryParse(fields[row], out values[row]) &&
                       values[row] >= 0 && values[row] <= 62) row++;
                if (row == values.Length) PendingField.SetValue(pet, values);
            }
        }
    }
}
