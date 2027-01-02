using System.Collections.Generic;
using UnityEngine;

namespace Aoqi.Runtime
{
    // One Flash MultiHitEffectUIRes per target and strike. The outer tween runs once;
    // the child movies and cumulative damage rows restart on each effective hit.
    internal sealed class BattleComboView
    {
        const float Fps = 25f;
        const float NumberX = .2315f; // #459 hitnum and damagespot, in stage units
        const float CountY = .106f;
        readonly BattleStageView stage;
        readonly ExternalAssetProvider assets;
        readonly BattleFeedbackLayout layout;
        readonly List<SpriteRenderer> parts = new();
        readonly List<Sprite[]> countFrames = new();
        readonly MaterialPropertyBlock properties = new();
        readonly Sprite flame, flare;
        readonly Vector2 start;
        Vector2 destination;
        float exitX;
        readonly float title, total;
        internal readonly Transform Root;
        int used, countSize, shieldStart, frame = -1;
        float age, hitAge, scale = 1, lastBlur = -1;
        bool final, exiting;

        internal BattleComboView(BattleStageView stage, ExternalAssetProvider assets, BattleFeedbackLayout layout,
            Transform root, Vector2 start)
        {
            this.stage = stage;
            this.assets = assets;
            this.layout = layout;
            Root = root;
            this.start = start;
            destination = StagePoint(start);
            title = layout.titleScale * .01f;
            total = layout.totalScale * .01f;
            flame = assets.Hud("multihit_word");
            flare = assets.Hud("multihit_flash") ?? flame;
        }

        // Flash clamps the registration point, not the artwork. 100 px per world unit.
        static Vector2 StagePoint(Vector2 point) => new(
            Mathf.Clamp(point.x, -4.8f + 2f, 4.8f),
            Mathf.Clamp(point.y, -2.7f, 2.7f - 1.75f));

        SpriteRenderer Part(string name, Sprite sprite, float size, float x, float y)
        {
            if (used == parts.Count)
                parts.Add(stage.Draw(Root, name, sprite, BattleStageLayers.MultiHitCombo, Vector2.zero, Vector2.one, Color.white));
            var part = parts[used++];
            part.name = name;
            part.sortingOrder = BattleStageLayers.MultiHitCombo + (name == "HitWord" ? 0 : 1);
            part.sprite = sprite;
            part.enabled = true;
            part.transform.localScale = Vector3.one * size;
            part.transform.localPosition = new Vector2(x, y);
            return part;
        }

        internal void Refresh(int hits, int hp, int shield, bool last)
        {
            used = 0;
            final = last;
            if (last)
            {
                // showExitTween records the current X immediately. For a two-hit combo
                // this also changes the destination read by the entry tween after frame 1.
                var exitPoint = StagePoint((Vector2)Root.localPosition + Vector2.left * .20f);
                exitX = exitPoint.x;
                if (age * Fps < 1) destination = exitPoint;
            }
            hitAge = 0;
            frame = -1;
            lastBlur = -1;
            Part("HitWord", flame, title * 2, 0, 0);
            float width = 0, height = 0;
            int index = 0;
            foreach (char digit in hits.ToString())
            {
                string key = "hit_num_" + digit;
                var held = assets.Hud(key);
                if (!held) continue;
                if (index == countFrames.Count) countFrames.Add(new Sprite[5]);
                var frames = countFrames[index++];
                frames[4] = held;
                for (int i = 0; i < 4; i++) frames[i] = assets.Hud(key + "_f" + (i + 1)) ?? held;
                if (width > 0) width -= .10f;
                Part("HitNum", frames[0], title, width, 0);
                width += frames[0].bounds.size.x * title;
                height = Mathf.Max(height, frames[0].bounds.size.y * title);
            }
            countSize = used - 1;
            for (int i = 1; i <= countSize; i++)
                parts[i].transform.localPosition += new Vector3(NumberX - width / 2, CountY + height);

            // NumberUtil centers the inner strip, then the damage unit subtracts another half-width.
            float line = CountY + layout.rowGap * .01f;
            float widest = width / 2;
            if (hp > 0) widest = Mathf.Max(widest, Damage("hp", hp, line));
            shieldStart = used;
            if (shield > 0) widest = Mathf.Max(widest, Damage("sp", shield, line + (hp > 0 ? .45f : 0)));
            for (int i = used; i < parts.Count; i++) parts[i].enabled = false;
            // Keep the 1:1 Flash geometry unless the configured width would be exceeded.
            scale = Mathf.Min(1, layout.comboWidth * .01f / (widest + .15f + 2.48f * title));
            Draw();
        }

        float Damage(string row, int value, float y)
        {
            string key = "total_" + row + "_";
            var label = assets.Hud(key + "unit");
            if (label) Part("Unit_" + row, label, total, NumberX + (row == "hp" ? .4975f : .502f), y + .092f);
            float width = 0;
            int first = used;
            foreach (char digit in value.ToString())
            {
                var sprite = assets.Hud(key + digit);
                if (!sprite) continue;
                if (width > 0) width += .05f;
                float w = sprite.bounds.size.x * total;
                Part("Total_" + row, sprite, total, width + w * .5f, y + sprite.bounds.size.y * total * .5f);
                width += w;
            }
            for (int i = first; i < used; i++)
                parts[i].transform.localPosition += Vector3.right * (NumberX - width);
            return width;
        }

        internal bool Tick(float delta)
        {
            age += delta;
            hitAge += delta;
            if (float.IsPositiveInfinity(delta) || (final && hitAge >= layout.holdMs * .001f + 3 / Fps))
                return false;
            if (frame != 7 || (final && hitAge >= layout.holdMs * .001f)) Draw();
            return true;
        }

        static float Ease(float t)
        {
            float left = 1 - Mathf.Clamp01(t);
            return 1 - left * left;
        }

        void Draw()
        {
            int next = Mathf.Min(7, Mathf.FloorToInt(hitAge * Fps + .0001f));
            if (next != frame)
            {
                frame = next;
                // hitword #458: A B B A A A, then stop on A. #456 starts 6.2px left and 2.6px higher.
                bool lit = frame == 1 || frame == 2;
                var word = parts[0];
                word.sprite = lit ? flare : flame;
                word.transform.localPosition = new Vector2(.3815f, .6295f) +
                    new Vector2(lit ? .618f : .62f, lit ? -.259f : -.26f) * (title * 2);
                for (int i = 0; i < countSize; i++)
                    parts[i+1].sprite = countFrames[i][Mathf.Min(frame, 4)];
            }

            float f = age * Fps;
            float exit = final ? (hitAge - layout.holdMs * .001f) * Fps : -1;
            if (exit >= 0 && !exiting)
            {
                // Flash clears hitnum and HP before the 3-frame exit. SP stays until disposal.
                for (int i = 1; i < shieldStart; i++) parts[i].enabled = false;
                exiting = true;
            }
            float settle = Ease((f - 1) / 3);
            float pulse = f < 1 ? Ease(f) : 1 - settle;
            float slide = Ease(exit / 3);
            Root.localScale = Vector3.one * (scale * (1 + .5f * pulse));
            var point = Vector2.Lerp(start, destination, settle);
            point.x = Mathf.Lerp(point.x, exitX, slide);
            Root.localPosition = point;
            float blur = Mathf.Max(pulse, slide) * .30f;
            if (blur == lastBlur) return;
            lastBlur = blur;
            for (int i = 0; i < used; i++)
            {
                var part = parts[i];
                if (!part.enabled || !part.sprite) continue;
                if (blur == 0 || !assets.ComboBlurMaterial)
                {
                    part.sharedMaterial = assets.SpriteMaterial;
                    part.SetPropertyBlock(null);
                    continue;
                }
                var rect = part.sprite.rect;
                float w = part.sprite.texture.width;
                float radius = .5f * blur / part.transform.lossyScale.x;
                properties.SetTexture("_MainTex", part.sprite.texture);
                properties.SetVector("_ComboBlur", new Vector4(rect.xMin / w, rect.xMax / w, radius, radius * 100 / w));
                part.sharedMaterial = assets.ComboBlurMaterial;
                part.SetPropertyBlock(properties);
            }
        }
    }
}
