using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    internal static class BlindBoxDecorCatalog
    {
        public static void Populate(PaperdollAssetStore store)
        {
            var catalog = store?.Catalog;
            if (catalog == null) return;
            var config = Resources.Load<TextAsset>("BlindBoxRarities");
            if (config) catalog.BlindBoxRarities = CosmeticBlindBoxService.ReadRarities(config.text);
            catalog.Decorations.Clear();

            void Add(BlindBoxRewardKind kind, int id, string name, string preview)
            {
                if (id <= 1 || !File.Exists(preview)) return;
                catalog.Decorations.Add(new BlindBoxDecorDef
                    { Kind = kind, Id = id, Name = name, PreviewPath = preview });
            }

            foreach (var poster in PreBattleLoadoutService.GetInstalledPosters())
                if (File.Exists(poster.VideoFullPath) && File.Exists(poster.FallbackFullPath))
                    Add(BlindBoxRewardKind.LoadingPoster, PreBattleLoadoutService.StyleNumber(poster.id, true),
                        poster.name, poster.ThumbFullPath);
            foreach (var bg in PreBattleLoadoutService.GetInstalledBattleBackgrounds())
                if (File.Exists(bg.ImageFullPath))
                    Add(BlindBoxRewardKind.BattleBackground, PreBattleLoadoutService.StyleNumber(bg.id, false),
                        bg.name, bg.ThumbFullPath);
            foreach (var theme in UserCardSkinPack.LoadRegistry(store))
                if (UserCardSkinPack.IsInstalled(store, theme.Id))
                    Add(BlindBoxRewardKind.UserCardSkin, theme.Id, theme.Name,
                        Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "paperdoll", "ui", "usercard",
                            "skins", $"skin_{theme.Id}", "stage_bg.png"));
        }
    }
}
