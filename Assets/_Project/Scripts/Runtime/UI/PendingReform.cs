using System.Reflection;
using Aoqi.Data;

namespace Aoqi.Runtime.UI
{
    // Save adapter for the legacy PetCultivationService. Its internal PendingTalent field is
    // JsonIgnore, so paid rolls are mirrored in the pet's serialized extensions and rehydrated
    // before any potion use. The v1 talent panel uses the serialized PendingTalentCandidate instead.
    internal static class PendingReform
    {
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