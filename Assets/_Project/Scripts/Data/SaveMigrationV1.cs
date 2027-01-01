using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public sealed class MigrationReportV1
    {
        public string BackupJson { get; internal set; }
        public readonly List<string> Migrated = new(), Returned = new(), Quarantined = new(),
            CompensationReview = new();
        public bool Changed => BackupJson != null;
    }

    public static class SaveMigrationV1
    {
        public static void WriteAtomic(string path, string json)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static MigrationReportV1 Initialize(PlayerSaveProfile save, CultivationV1Catalog data, string path)
        {
            var report = Migrate(save, data);
            // Existing V1 pets cache their personal HP. Refresh only the two corrected forms.
            foreach (var pet in save.OwnedPets.Where(p => p.UnitId is 589 or 600 && p.StorageZone != PetStorageZone.Released))
            {
                if (report.Migrated.Contains(pet.InstanceId)) continue;
                int hp = PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId).Final[6];
                if (pet.MaxHp == hp) continue;
                report.BackupJson ??= JsonConvert.SerializeObject(save);
                report.Migrated.Add(pet.InstanceId);
            }
            if (ChallengeCoreService.HasLittleStrongStarSkill(save) && !save.HasClaimedReward(ChallengeCoreService.LittleStrongStarFlag)
                && ChallengeCoreService.FindLittleStrongPet(save, ChallengeCoreService.LittleStrongPetUnitId) is OwnedPetInstance star)
            {
                report.BackupJson ??= JsonConvert.SerializeObject(save);
                ChallengeCoreService.GrantLittleStrongStar(save, data, star);
            }
            if (!report.Changed) return report;
            foreach (var id in report.Migrated)
            {
                var pet = save.FindPet(id);
                if (pet.Level > data.Pets[pet.UnitId].MaxLevel)
                    throw new InvalidDataException($"Level exceeds template cap on {id}");
                int hp = PetStatCalculatorV1.ComputeFromSave(data, save, id).Final[6];
                PetCultivationServiceV1.SetHp(pet, hp);
            }
            if (File.Exists(path))
                WriteAtomic(path + "." + Guid.NewGuid().ToString("N") + ".v1.bak", report.BackupJson);
            return report;
        }

        public static PlayerSaveProfile LoadSlot(string path, CultivationV1Catalog data)
        {
            var save = PlayerSaveProfile.FromJson(File.ReadAllText(path));
            if (Initialize(save, data, path).Changed) WriteAtomic(path, save.ToJson());
            return save;
        }

        // Plan all assignments before touching live instances. The caller owns disk persistence.
        public static MigrationReportV1 Migrate(PlayerSaveProfile save, CultivationV1Catalog data)
        {
            var report = new MigrationReportV1();
            var pets = save.OwnedPets.ToDictionary(p => p.InstanceId);
            var legacy = pets.Values.Where(p => string.IsNullOrEmpty(p.CultivationRuleVersion)).ToList();
            if (pets.Values.Any(p => !string.IsNullOrEmpty(p.CultivationRuleVersion)
                && p.CultivationRuleVersion != CultivationV1Catalog.Version))
                throw new InvalidDataException("Unsupported cultivationRuleVersion");
            // Early v1 saves could bind a potential from a different pet whose official ID
            // collided with the saved UnitId. Only repair bindings attributable to that bug.
            var collisions = pets.Values.Where(p => p.CultivationRuleVersion == CultivationV1Catalog.Version
                && !p.PotentialSuspended && data.PetsByOfficialId.TryGetValue(p.UnitId, out var previous)
                && data.Pets.TryGetValue(p.UnitId, out var current) && previous != current
                && previous.SuitPotentials.Contains(p.BoundPotentialId)
                && !current.SuitPotentials.Contains(p.BoundPotentialId)).ToList();
            if (legacy.Count == 0 && collisions.Count == 0) return report;

            report.BackupJson = JsonConvert.SerializeObject(save);
            if (legacy.Count > 0) MigrateLegacy(save, data, report, pets, legacy);
            foreach (var pet in collisions)
            {
                pet.BoundPotentialId = data.Pets[pet.UnitId].RecPotential;
                report.Migrated.Add(pet.InstanceId);
            }
            return report;
        }

        static void MigrateLegacy(PlayerSaveProfile save, CultivationV1Catalog data, MigrationReportV1 report,
            Dictionary<string, OwnedPetInstance> pets, List<OwnedPetInstance> legacy)
        {
            var stars = save.OwnedStarGods.ToDictionary(s => s.InstanceId);
            if (stars.Keys.Concat(pets.Keys).Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Missing instance ID");
            var owners = new Dictionary<string, string>();
            var referenced = new HashSet<string>();
            var quarantine = new HashSet<string>();
            var commit = new List<Action>();

            // Protect already migrated pets when a legacy instance is imported later.
            foreach (var pet in pets.Values.Except(legacy))
                foreach (string id in pet.EquippedStarGodIds ?? new List<string>())
                    if (id != null) owners.Add(id, pet.InstanceId);

            foreach (var pet in legacy)
            {
                if (!data.Pets.TryGetValue(pet.UnitId, out var template))
                    throw new InvalidDataException($"Unknown unit {pet.UnitId} on {pet.InstanceId}");
                if (pet.Level > template.MaxLevel || pet.TalentValues?.Any(t => t > 62) == true)
                    report.CompensationReview.Add(pet.InstanceId);
                var normalized = new OwnedPetInstance
                {
                    UnitId = pet.UnitId, InstanceId = pet.InstanceId,
                    TalentTier = pet.TalentTier, TalentBP = pet.TalentBP,
                    TalentValues = pet.TalentValues?.ToArray()
                };
                PetStatCalculator.NormalizeTalent(normalized);
                var configs = new HashSet<int>();
                var old = pet.EquippedStarGodIds ?? new List<string>();
                int limit = template.OpenSlots(pet.Level);
                var slots = new string[Math.Min(limit, old.Count)].ToList();
                for (int i = 0; i < old.Count; i++)
                {
                    string id = old[i];
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!stars.TryGetValue(id, out var star))
                    {
                        report.Quarantined.Add($"Missing star {id} on {pet.InstanceId} slot {i}");
                        continue;
                    }
                    referenced.Add(id);
                    if (i >= limit || owners.ContainsKey(id) || star.Level is < 1 or > 6 ||
                        !data.Stars.ContainsKey(star.ConfigId) || !configs.Add(star.ConfigId)) continue;
                    slots[i] = id;
                    owners.Add(id, pet.InstanceId);
                }
                report.Migrated.Add(pet.InstanceId);
                commit.Add(() =>
                {
                    pet.TalentValues = normalized.TalentValues;
                    pet.TalentTier = normalized.TalentTier;
                    pet.EquippedStarGodIds = slots;
                    pet.BoundPotentialId = template.RecPotential;
                    pet.PotentialLevel = 0;
                    pet.PotentialSuspended = false;
                    pet.CultivationRuleVersion = CultivationV1Catalog.Version;
                });
            }

            foreach (var star in stars.Values)
            {
                string id = star.InstanceId;
                if (star.Level > 6) report.CompensationReview.Add(id);
                if (!data.Stars.ContainsKey(star.ConfigId) && !CultivationConfigs.Equippable(star.ConfigId)
                    && star.ConfigId is not (>= 41 and <= 44))
                {
                    quarantine.Add(id);
                    report.Quarantined.Add($"{id}: unknown config {star.ConfigId}");
                }
                if (!owners.ContainsKey(id) && (referenced.Contains(id) || !string.IsNullOrEmpty(star.EquippedPetInstanceId)))
                    report.Returned.Add(id);
            }
            if (owners.Keys.Any(id => !stars.ContainsKey(id) || quarantine.Contains(id)) ||
                owners.Count + stars.Keys.Count(id => !owners.ContainsKey(id)) != save.OwnedStarGods.Count)
                throw new InvalidDataException("Invalid star ownership partition");

            foreach (var apply in commit) apply();
            foreach (var star in stars.Values)
            {
                star.EquippedPetInstanceId = owners.GetValueOrDefault(star.InstanceId);
                star.CultivationQuarantined = quarantine.Contains(star.InstanceId);
            }
        }
    }
}
