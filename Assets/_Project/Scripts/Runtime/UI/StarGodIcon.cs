using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class StarGodIcon : MonoBehaviour
    {
        Image target;
        Sprite fallback;
        PetAssetCache.StarClip clip;
        int lastTick;

        internal static int Recommendation(string attackChannel, int index) => index switch
        {
            0 => attackChannel == "physical" ? 30 : 31,
            1 => 32, // 无双
            _ => 51  // 气吞山河
        };

        internal static void Bind(Image image, PetAssetCache cache, int id, Sprite still)
        {
            if (!image.TryGetComponent<StarGodIcon>(out var player))
                player = image.gameObject.AddComponent<StarGodIcon>();
            player.target = image;
            player.fallback = still;
            player.clip = still ? cache.GetStarClip(id) : null;
            player.enabled = player.clip != null;
            image.enabled = still != null;
            image.sprite = still;
            player.lastTick = -1;
            if (player.isActiveAndEnabled) player.Update();
        }

        void Update()
        {
            int tick = Mathf.FloorToInt(Time.unscaledTime * 25f);
            if (lastTick == tick) return;
            lastTick = tick;
            target.sprite = clip.Sample(tick, fallback);
        }
    }
}
