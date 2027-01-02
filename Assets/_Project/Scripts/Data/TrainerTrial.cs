using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Data
{
    // Substeps span several scenes. Never infer the result of task battle 47 from the player's collection.
    public enum TrainerStep
    {
        Swordmaster, Heart, Shop, Capture, Power, Shoot, Wisdom, Formation, Wolf, Victory, Reward, Report, Done
    }

    public static class TrainerTrial
    {
        public const string Route = "task148";
        public const string CaptureBattle = "task148_47", WolfBattle = "task148_48";
        const string Key = "task148_step";
        public static TrainerStep Step(PlayerSaveProfile save)
        {
            if (QuestService.IsSideQuestCompleted(save, ChallengeCoreService.TrainerTrialQuestId)) return TrainerStep.Done;
            if (save.ExtData != null && save.ExtData.TryGetValue(Key, out var raw) &&
                int.TryParse(raw, out var n) && n > 0 && n < (int)TrainerStep.Done) return (TrainerStep)n;
            return TrainerStep.Swordmaster;
        }

        public static string Destination(PlayerSaveProfile save) => Step(save) switch
        {
            TrainerStep.Shop => "itemshop",
            TrainerStep.Swordmaster or TrainerStep.Report or TrainerStep.Done => "trainingcamp",
            _ => "practiceroom"
        };

        public static WildEncounterEntry Spark => new()
        {
            Id = CaptureBattle, Name = "小斯巴克", UnitId = 170, Element = "风", Role = "肉盾",
            MinLevel = 10, MaxLevel = 10
        };

        public static bool HasTeam(PlayerSaveProfile save) => save.GetFormationSlots().Distinct()
            .Count(id => !string.IsNullOrEmpty(id) && save.FindPet(id) is { } pet &&
                PlayerSaveProfile.IsActiveBagZone(pet.StorageZone)) >= 4;

        public static bool Advance(PlayerSaveProfile save, TrainerStep from)
        {
            if (from is TrainerStep.Done or TrainerStep.Victory or TrainerStep.Shop or TrainerStep.Shoot
                or TrainerStep.Capture or TrainerStep.Wolf) return false;
            if (from == TrainerStep.Formation && !HasTeam(save)) return false;
            return Commit(save, from);
        }

        public static bool Purchased(PlayerSaveProfile save, string itemId) =>
            (itemId is "ball_1" or "ball_2") && save.GetItemCount(itemId) > 0 && Commit(save, TrainerStep.Shop);
        const string EquippedKey = "task148_equipped";
        public static string Equipped(PlayerSaveProfile save) =>
            Step(save) == TrainerStep.Capture && save.ExtData.TryGetValue(EquippedKey, out var item) &&
            (item is "ball_1" or "ball_2") && save.GetItemCount(item) > 0 ? item : null;

        public static bool Equip(PlayerSaveProfile save, string item)
        {
            if (Step(save) != TrainerStep.Capture || item is not ("ball_1" or "ball_2") || save.GetItemCount(item) < 1)
                return false;
            save.ExtData[EquippedKey] = item;
            return true;
        }

        internal static void OnPetCaptured(PlayerSaveProfile save, string encounterId, int unitId)
        {
            // Throwing the last equipped ball can leave the stack empty before pickup.
            if (encounterId == CaptureBattle && unitId == 170 && Commit(save, TrainerStep.Capture))
                save.ExtData.Remove(EquippedKey);
        }

        public static bool HitCrystal(PlayerSaveProfile save, int cardId) =>
            cardId == 1 && Commit(save, TrainerStep.Shoot);
        public static bool WonBattle(PlayerSaveProfile save, string battleId, bool victory) =>
            victory && battleId == WolfBattle && Commit(save, TrainerStep.Wolf);

        internal static bool Commit(PlayerSaveProfile save, TrainerStep from)
        {
            if (Step(save) != from) return false;
            if (from == TrainerStep.Report)
            {
                save.MainQuest.CompletedQuestIds.Add(QuestService.SideQuestKey(ChallengeCoreService.TrainerTrialQuestId));
                save.ExtData.Remove(Key);
            }
            else
            {
                save.ExtData ??= new Dictionary<string,string>();
                save.ExtData[Key] = ((int)from + 1).ToString();
            }
            return true;
        }
    }

    public sealed partial class PetCultivationServiceV1
    {
        public OwnedPetInstance ClaimTrainerTiger()
        {
            if (TrainerTrial.Step(save) != TrainerStep.Victory) return null;
            var pet = AcquirePet(339, PetSourceV1.Story, 50, Enumerable.Repeat(PetStatCalculator.PotionFloor(5), 8).ToArray());
            if (pet == null) return null;
            save.RecordCollectedUnit(339);
            TrainerTrial.Commit(save, TrainerStep.Victory);
            return pet;
        }
    }
}
