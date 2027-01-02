using Aoqi.Data;
using UnityEngine;
using System.Collections;

namespace Aoqi.Runtime.World
{
    public sealed class WorldMagicShootFx : MonoBehaviour
    {
        public static void Launch(PaperdollAssetStore store, PaperdollShootCardDef card, Vector2 start, Vector2 target, System.Action onHit = null)
        {
            var fx = new GameObject("Magic_" + card.Id).AddComponent<WorldMagicShootFx>();
            fx.StartCoroutine(fx.Play(store.Frames(card.Beam), store.Frames(card.Bump), start, target, onHit));
        }

        IEnumerator Play(PaperdollAssetStore.Strip beam, PaperdollAssetStore.Strip bump, Vector2 start, Vector2 target, System.Action onHit = null)
        {
            var sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sortingOrder = WorldDepthSort.TopMagicFxOrder;
            var dir = target - start;
            transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            float duration = dir.magnitude / 12f;
            if (beam != null)
                for (float t = 0; t < duration; t += Time.deltaTime)
                {
                    transform.position = Vector2.Lerp(start, target, t / duration);
                    sr.sprite = beam.At(t);
                    yield return null;
                }
            transform.position = target;
            onHit?.Invoke();
            transform.rotation = Quaternion.identity;
            if (bump != null)
                for (float t = 0; t < (float)bump.Frames.Length / bump.Fps; t += Time.deltaTime)
                {
                    sr.sprite = bump.At(t);
                    yield return null;
                }
            Destroy(gameObject);
        }
    }
}
