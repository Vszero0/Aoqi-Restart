using UnityEngine;

namespace Aoqi.Runtime.Collection
{
    // References keep the existing Flash exports available in both scenes and in builds.
    internal sealed class PetTrialArt : ScriptableObject
    {
        [SerializeField] Sprite panel = null, slot = null, go = null;

        internal static string Background(int scenario) => scenario switch
        {
            0 => "maps/wild_fallingstargrass.png",
            1 => "maps/ares_hall.png",
            3 => "maps/wild_thundertower.png",
            _ => "ui/battle/bg_default.png"
        };

        internal static void Bind(CollectionAssetStore store)
        {
            var art = Resources.Load<PetTrialArt>("PetTrialArt");
            store.Register("trial_panel", art.panel);
            store.Register("trial_go", art.go);
            store.RegisterSliced("trial_slot", art.slot, new Vector4(24, 24, 24, 24));
            store.RegisterSliced("trial_blue", store.LoadExternalMapBg("quest/ui_extra/btn_blue_hex.png"),
                new Vector4(44, 14, 44, 14));
            store.Register("trial_gold", store.LoadExternalMapBg("ui/kingroad/button.png"));
        }
    }
}
