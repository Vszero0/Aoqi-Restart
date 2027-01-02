using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.Quest;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class PartnerActivityPanel : FiveKingPanel
    {
        string activity;
        protected override string PanelId => activity;
        bool Justice => activity == "wuyuetian";
        QuestPanelController quests;
        TextMeshProUGUI progress, counter, points;
        readonly TextMeshProUGUI[] scores = new TextMeshProUGUI[4];
        Image train, enter, bar;
        readonly Image[] stamps = new Image[3];
        RectTransform arena, actors, prompt;
        readonly List<Image> pool = new();
        readonly List<(string clip, int frame, int x, int y)> effects = new();
        readonly Dictionary<string, Rect> hit = new();
        static readonly string[] FruitNames = { "Apple", "Banana", "BigDurian", "SmallDurian", "Watermelon" };
        static readonly string[] FruitPics = { "mi_apple", "mi_banana", "mi_durian", "mi_small", "mi_melon" };
        static readonly KeyCode[] Keys = { KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.F, KeyCode.J, KeyCode.K, KeyCode.L };
        WuYueTrial wu;
        MiQiLinTrial mi;
        int used, frame, countdown, levelUp;
        float debt;
        bool faceLeft;
        Action escape;
        const float PetY = 427.3f;
        PetCultivationServiceV1 Cultivation => new(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation);

        internal void BindActivity(string id, PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup, QuestPanelController quest)
        {
            activity = id;
            quests = quest;
            base.Bind(assets, font, owner, session, null, popup);
        }

        protected override void BuildFrame(RectTransform frameRoot)
        {
            frameRoot.GetComponent<Image>().color = new Color(0, 0, 0, .64f);
            Art(frameRoot, "clean");
        }

        protected override void Build(RectTransform modern)
        {
            Art(core, "close", Close);
            enter = Art(core, "start", () => StartTrial(false));
            if (Justice) train = Art(core, "train", () => StartTrial(true));
            else
            {
                bar = Picture(Node(core, "Bar", 0, 0, 0, 0), null);
                for (int i = 0; i < stamps.Length; i++)
                {
                    stamps[i] = Art(core, "mi_get");
                    stamps[i].rectTransform.anchoredPosition += new Vector2(0, i * 157);
                }
                foreach (var item in (JObject)layout["hit"])
                {
                    var v = item.Value;
                    float x = (float)v[0], y = (float)v[1], w = (float)v[2], h = (float)v[3];
                    hit[item.Key] = new Rect(x - w, y - h, 2 * w, 2 * h);
                }
            }
            progress = Label(Box(core, "Progress", Nodes["progress"]), "", 26);
            arena = Overlay("Trial", Color.black);
            Art(arena, Justice ? "wu_bg" : "mi_bg");
            actors = Full(arena, "Actors");
            if (Justice)
            {
                Art(arena, "wu_timer");
                counter = Label(Node(arena, "Time", 1712, 225, 84, 60), "", 46);
                points = Label(Node(arena, "Score", 795, 1040, 192, 40), "", 26);
                Button(arena, 1831, 28, 67, 75, AskExit);
            }
            else
            {
                counter = Label(Node(arena, "Time", 967, 24, 176, 60), "", 43);
                for (int i = 0; i < 4; i++)
                    scores[i] = Label(Node(arena, "Score" + i, 353 + i * 261, 1010, 116, 51), "", 34);
                Button(arena, 1770, 0, 150, 136, AskExit);
            }
            arena.gameObject.SetActive(false);
        }

        void Button(Transform parent, int x, int y, int w, int h, Action action) =>
            quests.Store.PlaceHitbox(parent, "Hit", x, y, w, h, action);

        JToken Clip(string key, int index)
        {
            var frames = (JArray)layout["clips"][key];
            return frames[index % frames.Count];
        }

        void Place(Image image, JToken node, float x = 0, float y = 0, float length = 1)
        {
            image.sprite = SpriteFor((string)node["png"]);
            var rt = image.rectTransform;
            rt.anchoredPosition = new Vector2((float)node["x"] + x, -(float)node["y"] - y);
            rt.sizeDelta = new Vector2((float)node["w"] * length, (float)node["h"]);
        }

        void Draw(string key, int index = -1, float x = 0, float y = 0, float length = 1, bool flip = false)
        {
            if (used == pool.Count) pool.Add(Picture(Node(actors, "Actor", 0, 0, 0, 0), null));
            var image = pool[used++];
            image.enabled = true;
            var n = index < 0 ? Nodes[key] : Clip(key, index);
            image.rectTransform.localScale = flip ? new Vector3(-1, 1, 1) : Vector3.one;
            Place(image, n, flip ? x - 2 * (float)n["x"] : x, y, length);
        }

        protected override void Refresh()
        {
            if (Justice)
            {
                bool claimed = Save.HasClaimedReward(WuYueClaim);
                enter.color = claimed ? Color.gray : Color.white;
                train.color = claimed ? Color.white : Color.gray;
                progress.text = $"{(claimed ? WuYueTrainingHits(Save) : WuYueHits(Save)) * WuYuePointsPerHit}/2000";
            }
            else
            {
                int wins = MiQiLinWins(Save);
                Place(bar, Clip("mi_bar", wins));
                for (int i = 0; i < stamps.Length; i++) stamps[i].enabled = i < wins;
                progress.text = $"已通过 {wins}/{MiQiLinWinsRequired} 次考验";
            }
        }

        protected override void OnOpened()
        {
            if (Justice)
            {
                if (WuYueHits(Save) >= WuYueHitsRequired && !Save.HasClaimedReward(WuYueClaim)) GrantWu(false);
                return;
            }
            if (Save.HasClaimedReward("miqilin_intro")) return;
            ShowPrompt(() => { Save.ClaimedRewardFlags.Add("miqilin_intro"); flow.SaveActive(); HidePrompt(); });
            Art(prompt, "mi_intro");
            Button(prompt, 1650, 1005, 259, 106, escape);
        }

        void StartTrial(bool training)
        {
            if (Justice)
            {
                if (Save.HasClaimedReward(WuYueClaim) != training)
                {
                    Message(training ? "先通过正义考验获得武艺吧！" : "已经通过正义考验啦，可以参加升级修炼。");
                    return;
                }
                if (training)
                {
                    var pet = WuYueFollower(Save);
                    if (pet == null) { Message("请先让武艺或武月天跟随你。"); return; }
                    if (pet.Level >= 100) { Message("你的武月天已经满级啦！"); return; }
                }
                wu = new WuYueTrial(Save, UnityEngine.Random.Range(0, int.MaxValue), training);
            }
            else mi = new MiQiLinTrial(Save, UnityEngine.Random.Range(0, int.MaxValue), 475.1);
            frame = countdown = levelUp = 0;
            faceLeft = false;
            effects.Clear();
            debt = 0;
            arena.gameObject.SetActive(true);
            Paint();
            if (!Justice) FoodTip(0, () => { HidePrompt(); countdown = 85; }, ResetGame);
        }

        void ShowPrompt(Action cancel)
        {
            HidePrompt();
            prompt = Overlay("Prompt", new Color(0, 0, 0, .55f));
            escape = cancel;
        }

        void HidePrompt()
        {
            if (prompt != null) { prompt.gameObject.SetActive(false); Destroy(prompt.gameObject); }
            prompt = null;
            escape = null;
        }

        void FoodTip(int page, Action ok, Action cancel)
        {
            ShowPrompt(cancel);
            var node = Clip("mi_tips", page);
            Picture(Box(prompt, "Tip", node), SpriteFor((string)node["png"]));
            Button(prompt, 1330, 294, 141, 149, cancel);
            if (page == 3)
            {
                Button(prompt, 747, 572, 219, 135, ok);
                Button(prompt, 1031, 572, 225, 135, cancel);
            }
            else Button(prompt, 873, 572, 255, 135, ok);
        }

        void AskExit()
        {
            if (prompt != null || levelUp > 0) return;
            void Resume() { HidePrompt(); wu?.SetPaused(false); mi?.SetPaused(false); }
            if (Justice)
            {
                wu.SetPaused(true);
                ShowPrompt(Resume);
                Art(prompt, wu.Training ? "wu_quit2" : "wu_quit");
                Button(prompt, 742, 667, 200, 104, EndWu);
                Button(prompt, 1008, 667, 204, 104, Resume);
            }
            else
            {
                mi.SetPaused(true);
                FoodTip(3, ResetGame, Resume);
            }
        }

        void Update()
        {
            if (!IsOpen || !arena.gameObject.activeSelf || prompt != null || classicPopup.IsOpen) return;
            if (levelUp == 0 && countdown == 0)
            {
                if (Justice)
                {
                    foreach (var code in Keys) if (Input.GetKeyUp(code)) wu.KeyUp();
                    foreach (var code in Keys)
                        if (Input.GetKeyDown(code))
                        {
                            var letter = wu.KeyDown((char)code);
                            if (letter != null) effects.Add((wu.Training ? "wu_hit2" : "wu_hit", frame, letter.X, letter.Y));
                        }
                }
                else
                {
                    var canvas = arena.GetComponentInParent<Canvas>().rootCanvas;
                    Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(arena, Input.mousePosition, cam, out var p))
                    {
                        float x = p.x / 2;
                        if (Math.Abs(x - mi.PetX) > .01) faceLeft = x < mi.PetX;
                        mi.Aim(x, Input.GetMouseButtonDown(0) && arena.rect.Contains(p) && !(p.x > 1770 && p.y > -136));
                    }
                }
            }
            debt += Time.unscaledDeltaTime * (Justice ? WuYueTrial.FramesPerSecond : MiQiLinTrial.FramesPerSecond);
            while (debt >= 1)
            {
                debt--;
                frame++;
                if (levelUp > 0) { if (--levelUp == 0) { ResetGame(); return; } continue; }
                if (countdown > 0) { countdown--; continue; }
                if (Justice)
                {
                    foreach (var l in wu.Letters)
                        if (l.Y >= 506 && l.FadeFrames == 0) effects.Add((wu.Training ? "wu_miss2" : "wu_miss", frame, l.X, l.Y));
                    wu.Step();
                    if (wu.Finished) { EndWu(); return; }
                }
                else
                {
                    mi.Step(PetY, ForkHit, PetHit);
                    if (mi.Finished) { EndFood(); return; }
                }
            }
            Paint();
        }

        Rect Area(string key, double x, double y)
        {
            var rect = hit[key];
            if (key == "pet" && faceLeft) rect.x = -rect.xMax;
            rect.position += new Vector2((float)x, (float)y);
            return rect;
        }
        Rect FruitArea(MiQiLinTrial.Fruit f) => Area(FruitNames[(int)f.Type], f.X, f.Y);
        bool ForkHit(MiQiLinTrial.Fruit f, MiQiLinTrial.Fork fork) => FruitArea(f).Overlaps(Area("fork", fork.X, fork.Y));
        bool PetHit(MiQiLinTrial.Fruit f) => FruitArea(f).Overlaps(Area("pet", mi.PetX, PetY));

        void Paint()
        {
            used = 0;
            if (Justice)
            {
                if (!wu.Training) Draw("wu_target", frame);
                Draw(wu.Training ? "wu_team" : "wu_hero", frame, wu.PlayerOffsetX * 2);
                Draw("wu_bar", Math.Max(0, wu.Hits / 4 - 1));
                if (wu.SecondsLeft <= 10) Draw("wu_warning", frame);
                foreach (var l in wu.Letters)
                {
                    if (l.FadeFrames != 0) continue;
                    Draw(wu.Training ? "wu_light" : "wu_dark", frame, l.X * 2, l.Y * 2 - 36);
                    Draw(l.Key.ToString(), -1, l.X * 2, l.Y * 2);
                }
                effects.RemoveAll(e => frame - e.frame >= ((JArray)layout["clips"][e.clip]).Count);
                foreach (var e in effects) Draw(e.clip, frame - e.frame, e.x * 2, e.y * 2);
                if (levelUp > 0) Draw("wu_up", 47 - levelUp);
                counter.text = wu.SecondsLeft.ToString("D2");
                points.text = $"{wu.Hits * WuYuePointsPerHit}/2000";
            }
            else
            {
                Draw(mi.Hurt ? "mi_hurt" : mi.Protected ? "mi_protect" : "mi_walk", frame, (float)mi.PetX * 2, PetY * 2, flip: faceLeft);
                foreach (var f in mi.Forks) Draw("mi_fork", -1, (float)f.X * 2, (float)f.Y * 2);
                foreach (var f in mi.Fruits)
                {
                    float x = (float)f.X * 2, y = (float)f.Y * 2;
                    Draw(FruitPics[(int)f.Type], -1, x, y);
                    if (f.Type == MiQiLinTrial.Kind.Watermelon) Draw("mi_blood", -1, x - 53, y - 6, f.Hp / 4f);
                }
                if (countdown > 0) Draw("mi_count", 85 - countdown, 700, 370);
                for (int i = 0; i < 3; i++) Draw("mi_hp", i < mi.Lives ? 1 : 0, i * 110);
                var g = mi.Goal;
                var s = mi.Score;
                scores[0].text = $"{s.apples}/{g.apples}";
                scores[1].text = $"{s.bananas}/{g.bananas}";
                scores[2].text = $"{s.smallDurians}/{g.smallDurians}";
                scores[3].text = $"{s.watermelons}/{g.watermelons}";
                counter.text = $"{mi.SecondsLeft / 60:D2}   {mi.SecondsLeft % 60:D2}";
            }
            for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
        }

        void EndWu()
        {
            if (wu.Finish()) flow.SaveActive();
            if (wu.Won) { GrantWu(wu.Training); return; }
            ShowPrompt(ResetGame);
            Art(prompt, "wu_end");
            Label(Node(prompt, "Remaining", 723, 559, 570, 88),
                $"还差 {WuYueHitsRequired - wu.Hits} 次，继续加油吧！", 31, true);
            Button(prompt, 889, 662, 246, 112, ResetGame);
        }

        void GrantWu(bool training)
        {
            var pet = training ? Cultivation.CompleteWuYueTraining() : Cultivation.ClaimWuYi();
            if (pet == null) { ResetGame(); Message("请检查跟随精灵和修炼进度。"); return; }
            flow.SaveActive();
            if (training) { levelUp = 47; return; }
            ResetGame();
            string place = pet.StorageZone == PetStorageZone.Warehouse ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
            quests.PlaySceneMovie("wu_get", Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), AssetFolder, "wu_get.mp4"),
                new Rect(1802, 0, 118, 123), () => classicPopup.ShowGetPet(pet.UnitId, pet.Level, place, Refresh));
        }

        void EndFood()
        {
            bool egg = mi.Finish() && MiQiLinWins(Save) == MiQiLinWinsRequired;
            if (mi.Won) flow.SaveActive();
            void Done()
            {
                ResetGame();
                if (egg) classicPopup.ShowGetPetEgg("米淇淋蛋", SpriteFor((string)Nodes["mi_egg"]["png"]));
            }
            FoodTip(mi.Won ? 1 : 2, Done, Done);
        }

        void ResetGame()
        {
            HidePrompt();
            arena.gameObject.SetActive(false);
            frame = levelUp = countdown = 0;
            wu = null;
            mi = null;
            Refresh();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (escape != null) escape();
            else if (levelUp > 0) ResetGame();
            else if (arena.gameObject.activeSelf) AskExit();
            else Close();
            return true;
        }

        public override void Close()
        {
            if (!IsOpen) return;
            if (wu?.Finish() == true) flow.SaveActive();
            ResetGame();
            base.Close();
        }
    }
}
