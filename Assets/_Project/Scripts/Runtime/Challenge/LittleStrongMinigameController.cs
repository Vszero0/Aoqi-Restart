using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class LittleStrongMinigameController : FiveKingPanel
    {
        protected override string PanelId => "littlestrong";
        protected override string AssetFolder => "ui/minigames/littlestrong";
        const float Center = 980;
        static readonly (string title, string desc)[] MilestoneInfo =
        {
            ("第1胜奖励", "大经验果 ×1（胜利结算时自动发放）"),
            ("第2胜奖励", "大经验果 ×2（胜利结算时自动发放）"),
            ("第3胜奖励", "Lv.10 小不 ×1（胜利结算时自动发放，30级可进化为不死星）"),
            ("第4胜奖励", "大经验果 ×2、金币 ×100（胜利结算时自动发放）"),
            ("第5胜奖励 · 星力解封", "累计5胜后，可将30级【不死星】解封星力技能进化为【星·不死星】。")
        };
        static readonly (int speed, int hp, int power, int damage)[] Stats =
        {
            (300, 2, 8, 15), (150, 4, 4, 12), (250, 1, 5, 12)
        };

        readonly Dictionary<string, Dictionary<string, Clip>> animations = new();
        readonly List<Actor> enemies = new();
        readonly Sprite[] digits = new Sprite[10];
        Sprite[] skillDemoFrames;
        Image skillDemoView;
        float skillDemoTime, skillDemoFps = 6;
        Image progress, healthBar, powerBar, fullPower, banner, tens, ones;
        RectTransform arena, heal;
        ItemHoverTooltip milestoneTooltip;
        Actor hero;
        float remaining, spawnIn, healTime;
        int blood, power, kills, quadrant, turns;
        bool playing, queuedAttack;
        int attackId;
        Action resultAction;

        internal void Bind(PetAssetCache cache, TMP_FontAsset font, MainHudController hud,
            GameFlowManager flow, OfficialClassicPopupController classicPopup) =>
            base.Bind(cache, font, hud, flow, null, classicPopup);

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            Art(core, "main_btn_close", Close);
            Art(core, "main_btn_what", OpenSkillInfo);
            Art(core, "main_btn_enter", Enter);
            Art(core, "main_times_9");
            progress = Picture(Box(core, "Wins", layout["winProgress"][0]), null);
            Art(core, "main_reward_label");
            milestoneTooltip = new ItemHoverTooltip(core, cache);
            for (int i = 0; i < MilestoneInfo.Length; i++)
            {
                int idx = i;
                var hit = Box(core, "Reward", layout["milestones"][i]);
                Picture(hit, null, () =>
                {
                    if (idx == 4 && GetLittleStrongWinCount(Save) >= 5 && !HasLittleStrongStarSkill(Save))
                        OpenUnlockSkill();
                    else
                        ShowMilestoneTooltip(hit, idx);
                }).color = Color.clear;
                var trig = hit.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => ShowMilestoneTooltip(hit, idx));
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => milestoneTooltip?.Hide());
                trig.triggers.Add(enter);
                trig.triggers.Add(exit);
            }
        }

        void ShowMilestoneTooltip(RectTransform anchor, int idx)
        {
            if (milestoneTooltip == null || Save == null) return;
            int wins = GetLittleStrongWinCount(Save);
            bool hasStarSkill = HasLittleStrongStarSkill(Save);
            string title = MilestoneInfo[idx].title;
            string status;
            string desc = MilestoneInfo[idx].desc;
            if (idx < 4)
            {
                status = wins >= idx + 1 ? "状态：已自动发放" : $"条件：累计试炼胜利 {idx + 1} 次";
            }
            else if (hasStarSkill)
            {
                status = "状态：已解封【星·不死星】";
                desc = $"试炼已毕业！继续胜利每次可获大经验果 ×{LittleStrongReplayFruitCount}、金币 ×{LittleStrongReplayGoldAmount}。";
            }
            else if (wins >= 5 && FindLittleStrongPet(Save, LittleStrongMidPetUnitId) != null)
            {
                status = "状态：可立即解封！";
                desc = "点击此处立即为【不死星】解封星力技能，进化为【星·不死星】！";
            }
            else if (wins >= 5)
            {
                status = "状态：等待【小不】30级进化";
                desc = "点击查看提示：先将【小不】升至 30 级进化为【不死星】，再回来解封星力技能。";
            }
            else
            {
                status = "条件：累计试炼胜利 5 次";
            }
            milestoneTooltip.Show(anchor, title, status, desc);
        }

        protected override void OnOpened()
        {
            milestoneTooltip?.Hide();
            if (GetLittleStrongWinCount(Save) >= 5
                && !HasLittleStrongStarSkill(Save)
                && FindLittleStrongPet(Save, LittleStrongMidPetUnitId) != null)
            {
                OpenUnlockSkill();
            }
        }

        void OpenSkillInfo()
        {
            milestoneTooltip?.Hide();
            var skill = Modal("skill_bg");
            Art(skill, "skill_btn_close", CloseSkillInfo);
            Art(skill, "skill_btn_ok", CloseSkillInfo);
            var left = Label(Box(skill, "LeftDesc", layout["skillLeftDescRect"]),
                "星力是精灵装备的所有星神的战力之和！", 24);
            left.color = new Color32(255, 255, 153, 255);
            left.alignment = TextAlignmentOptions.TopLeft;
            left.enableWordWrapping = true;
            var right = Label(Box(skill, "RightDesc", layout["skillRightDescRect"]),
                $"入场生命增加星力×等级÷100点\n满级最多增加{Aoqi.Core.StarPowerV1.Maximum}点生命！", 26);
            right.color = new Color32(255, 255, 204, 255);
            right.alignment = TextAlignmentOptions.Center;
            right.enableWordWrapping = true;
            var demo = layout["skillDemo"];
            if (demo != null)
            {
                if (skillDemoFrames == null)
                {
                    var tex = SpriteFor((string)demo["atlas"]).texture;
                    var arr = (JArray)demo["frames"];
                    skillDemoFrames = new Sprite[arr.Count];
                    skillDemoFps = (float)demo["fps"];
                    for (int i = 0; i < arr.Count; i++)
                    {
                        var f = arr[i];
                        var rect = new Rect((int)f["x"], tex.height - (int)f["y"] - (int)f["h"], (int)f["w"], (int)f["h"]);
                        skillDemoFrames[i] = Sprite.Create(tex, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
                    }
                }
                skillDemoTime = 0;
                skillDemoView = Picture(Box(skill, "Demo", demo["rect"]), skillDemoFrames[0]);
                skillDemoView.preserveAspect = true;
            }
        }

        void CloseSkillInfo()
        {
            skillDemoView = null;
            Dismiss();
        }

        void OpenUnlockSkill()
        {
            milestoneTooltip?.Hide();
            var mid = FindLittleStrongPet(Save, LittleStrongMidPetUnitId);
            if (mid == null)
            {
                var basePet = FindLittleStrongPet(Save, LittleStrongBasePetUnitId);
                if (basePet == null)
                {
                    classicPopup.ShowConfirm(
                        "恭喜你！帮助不死星试炼成功啦！快把小不或不死星放入背包，解封它的星力技能吧！",
                        singleButton: true);
                    return;
                }
                bool inWarehouse = basePet.StorageZone == PetStorageZone.Warehouse;
                string msg = inWarehouse
                    ? $"只有进化了的不死星才能解封星力技能哦！\n仓库中的【小不】当前 Lv.{basePet.Level}（需升至 30 级进化），是否立即前往精灵仓库取出？"
                    : $"只有进化了的不死星才能解封星力技能哦！\n背包中的【小不】当前 Lv.{basePet.Level}（需升至 30 级进化），是否立即前往精灵背包培养？";
                classicPopup.ShowConfirm(msg, () =>
                {
                    Close();
                    if (inWarehouse) hud.OpenPetWarehouse();
                    else hud.OpenPetBagDevelop();
                });
                return;
            }

            var panel = Modal("unlock_bg");
            Art(panel, "unlock_btn_close", ReturnToMain);
            Art(panel, "unlock_star_3");
            Art(panel, "unlock_btn_go", () =>
            {
                var target = FindLittleStrongPet(Save, LittleStrongMidPetUnitId);
                if (target == null) { ReturnToMain(); return; }
                int beforeUnit = target.UnitId;
                var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, target.InstanceId).Final;
                if (!TryUnlockLittleStrongStarSkill(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                    out var evolved, out var error)) { Message(error); return; }
                flow.SaveActive();
                ReturnToMain();
                var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, evolved.InstanceId).Final;
                classicPopup.ShowPetEvolution(beforeUnit, evolved.UnitId, evolved.Level, before8, after8, () =>
                    Message("已解封星力技能并进化为【星·不死星】！现在可回阿修塔与阿修PK了！"));
            });
        }

        protected override void Refresh()
        {
            var bar = layout["winProgress"][GetLittleStrongWinCount(Save)];
            progress.sprite = SpriteFor((string)bar["png"]);
        }

        public override void Close()
        {
            milestoneTooltip?.Hide();
            playing = false;
            skillDemoView = null;
            resultAction = null;
            enemies.Clear();
            arena = null;
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (resultAction != null) resultAction();
            else if (arena != null) Leave();
            else return base.TryHandleEscape();
            return true;
        }

        void Enter()
        {
            milestoneTooltip?.Hide();
            if (Save != null && DailyDiamondTaskService.RecordEvent(Save, DailyTaskKind.Minigame))
                flow.SaveActive();
            var game = Modal("game_bg");
            arena = Full(game, "Actors");
            hero = CreateActor("littlestrong", Center, 648, 1, 2f);
            hero.Play("idle");
            Art(game, "game_btn_leave", Leave);
            healthBar = Bar("game_blood_fill");
            powerBar = Bar("game_power_fill");
            fullPower = Art(game, "game_power_full");
            banner = Art(game, "game_use_ult", Ultimate);
            for (int i = 0; i < digits.Length; i++)
                digits[i] = SpriteFor((string)layout["digits"][i.ToString()]["png"]);
            tens = Picture(Box(game, "Tens", layout["timerSec1Rect"]), null);
            ones = Picture(Box(game, "Ones", layout["timerSec0Rect"]), null);
            tens.preserveAspect = ones.preserveAspect = true;
            heal = Node(game, "Heal", 900, 490, 160, 72);
            Label(heal, "+30", 56).color = new Color32(156, 255, 65, 255);
            heal.gameObject.SetActive(false);
            healTime = 0;
            queuedAttack = false;
            remaining = 60;
            spawnIn = 0.4f;
            blood = 100;
            kills = power = 0;
            UpdateHud();

            var rules = Full(game, "Rules");
            Art(rules, "game_start_bg");
            Art(rules, "game_start_btn_ok", () =>
            {
                rules.gameObject.SetActive(false);
                Resume();
            });

            Image Bar(string key)
            {
                var fill = Art(game, key);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                return fill;
            }
        }

        void Resume()
        {
            quadrant = -1;
            turns = 0;
            playing = true;
        }

        void Leave()
        {
            bool running = playing;
            playing = false;
            classicPopup.ShowConfirm("确定要离开试炼吗？", ReturnToMain, () => { if (running) Resume(); });
        }

        void ReturnToMain()
        {
            playing = false;
            resultAction = null;
            enemies.Clear();
            arena = null;
            Dismiss();
            Refresh();
        }

        void UpdateHud()
        {
            healthBar.fillAmount = blood / 100f;
            powerBar.fillAmount = power / 100f;
            powerBar.gameObject.SetActive(power < 100);
            fullPower.gameObject.SetActive(power >= 100);
            banner.gameObject.SetActive(power >= 100);
            if (power >= 100) banner.color = new Color(1, 1, 1, .83f + .17f * Mathf.Sin(remaining * 7));
            int seconds = Mathf.CeilToInt(remaining);
            tens.sprite = digits[seconds / 10];
            ones.sprite = digits[seconds % 10];
        }

        void Update()
        {
            if (skillDemoView != null && skillDemoFrames != null)
            {
                skillDemoTime += Time.unscaledDeltaTime;
                skillDemoView.sprite = skillDemoFrames[(int)(skillDemoTime * skillDemoFps) % skillDemoFrames.Length];
            }
            if (!playing || !IsOpen || classicPopup.IsOpen) return;
            float dt = Mathf.Min(.1f, Time.unscaledDeltaTime);
            remaining = Mathf.Max(0, remaining - dt);
            if (hero.Advance(dt))
            {
                if (queuedAttack) Attack();
                else hero.Play("idle");
            }
            if ((spawnIn -= dt) <= 0)
            {
                spawnIn += 2;
                int type = UnityEngine.Random.Range(0, Stats.Length);
                int side = UnityEngine.Random.value < .5f ? 1 : -1;
                var enemy = CreateActor("monster" + type, side == 1 ? -60 : 1980, 808, side);
                enemy.Type = type;
                enemy.Hp = Stats[type].hp;
                enemy.Play("walk");
                enemies.Add(enemy);
            }
            if (Input.GetKeyDown(KeyCode.Space)) Ultimate();
            TrackCircle();
            for (int i = enemies.Count - 1; i >= 0 && blood > 0; i--)
                TickEnemy(i, dt);
            if (healTime > 0)
            {
                healTime -= dt;
                heal.anchoredPosition = new Vector2(900, -390 - 100 * healTime);
                heal.gameObject.SetActive(healTime > 0);
            }
            UpdateHud();
            if (blood <= 0 || remaining <= 0) Finish(blood > 0);
        }

        void TrackCircle()
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(arena, Input.mousePosition,
                hero.View.canvas.worldCamera, out var point)) return;
            int next = point.x >= Center ? (point.y >= -648 ? 0 : 3) : (point.y >= -648 ? 1 : 2);
            if (next == quadrant) return;
            int delta = quadrant < 0 ? 0 : (next - quadrant + 4) % 4;
            quadrant = next;
            int step = delta == 1 ? 1 : delta == 3 ? -1 : 0;
            turns = turns * step > 0 ? turns + step : step;
            if (Mathf.Abs(turns) != 4) return;
            turns = 0;
            if (hero.State == "attack") queuedAttack = true;
            else if (hero.State != "ult") Attack();
        }

        void Attack()
        {
            queuedAttack = false;
            attackId++;
            hero.Play("attack");
        }

        void TickEnemy(int index, float dt)
        {
            var enemy = enemies[index];
            bool finished = enemy.Advance(dt);
            if (enemy.State == "dead")
            {
                if (finished)
                {
                    Destroy(enemy.View.gameObject);
                    enemies.RemoveAt(index);
                }
                return;
            }
            var stats = Stats[enemy.Type];
            if (hero.State == "ult") { Kill(enemy); return; }
            if (Mathf.Abs(enemy.X - Center) > 200)
            {
                enemy.X = Mathf.MoveTowards(enemy.X, Center, stats.speed * dt);
                return;
            }
            if (hero.State == "attack")
            {
                if (enemy.LastHit != attackId)
                {
                    enemy.LastHit = attackId;
                    if (--enemy.Hp == 0) Kill(enemy);
                    else enemy.Play("hurt");
                }
                return;
            }
            if (!finished && enemy.State != "walk") return;
            if (enemy.State == "attack")
            {
                blood -= stats.damage;
                power = Mathf.Min(100, power + stats.power);
                hero.Play("hurt");
            }
            enemy.Play("attack");
        }

        void Ultimate()
        {
            if (!playing || power < 100) return;
            power -= 100;
            queuedAttack = false;
            hero.Play("ult");
            foreach (var enemy in enemies)
                if (enemy.State != "dead") Kill(enemy);
            UpdateHud();
        }

        void Kill(Actor enemy)
        {
            enemy.Play("dead");
            power = Mathf.Min(100, power + Stats[enemy.Type].power);
            if (++kills % 10 != 0) return;
            blood = Mathf.Min(100, blood + 30);
            healTime = 1;
        }

        void Finish(bool won)
        {
            playing = false;
            enemies.Clear();
            arena = null;
            var result = Modal(won ? "res_win_bg" : "res_lose_bg");
            resultAction = won ? Claim : ReturnToMain;
            Art(result, "res_btn_close", resultAction);
            Art(result, "res_btn_ok", resultAction);
        }

        void Claim()
        {
            var reward = RecordLittleStrongWin(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation);
            flow.SaveActive();
            ReturnToMain();
            if (reward.GrantedPet)
            {
                var get = Modal("get_bg");
                void ShowPetPopup()
                {
                    Dismiss();
                    string storage = reward.Pet.StorageZone == PetStorageZone.Warehouse
                        ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
                    classicPopup.ShowGetPet(LittleStrongBasePetUnitId, LittleStrongPetLevel, storage, () =>
                    {
                        ReturnToMain();
                        Message("获得 Lv.10 小不！升至 30 级进化为不死星，再通关至 5 胜即可解封星力进化为星·不死星！");
                    });
                }
                Art(get, "get_btn_close", ShowPetPopup);
                Art(get, "get_btn_ok", ShowPetPopup);
                return;
            }
            if (reward.FruitCount > 0 || reward.GoldAmount > 0)
            {
                var grant = new RewardGrantResult();
                if (reward.FruitCount > 0)
                    grant.Granted.Add(new GrantedRewardRecord
                    {
                        Source = RewardEntry.Item(LittleStrongBigExpFruitItemId, reward.FruitCount, "大经验果")
                    });
                if (reward.GoldAmount > 0)
                    grant.Granted.Add(new GrantedRewardRecord
                    {
                        Source = RewardEntry.Currency(CurrencyIds.Gold, reward.GoldAmount, "金币")
                    });
                hud.ShowRewardModal(grant);
                return;
            }
            if (reward.NewWinCount == 5 && !HasLittleStrongStarSkill(Save))
            {
                OpenUnlockSkill();
                return;
            }
            if (reward.NewWinCount == 3) Message("小不已领取！");
        }

        sealed class Clip
        {
            public Sprite[] Frames;
            public float Fps;
            public Vector2 Pivot;
        }

        sealed class Actor
        {
            public Image View;
            public Dictionary<string, Clip> Clips;
            public string State;
            public int Type, Hp, LastHit;
            float elapsed;
            Clip clip;

            public float X
            {
                get => View.rectTransform.anchoredPosition.x;
                set => View.rectTransform.anchoredPosition = new Vector2(value, -808);
            }

            public void Play(string state)
            {
                State = state;
                clip = Clips[state];
                elapsed = 0;
                View.rectTransform.pivot = clip.Pivot;
                View.sprite = clip.Frames[0];
                View.rectTransform.sizeDelta = View.sprite.rect.size;
            }

            public bool Advance(float dt)
            {
                elapsed += dt;
                int frame = (int)(elapsed * clip.Fps);
                if (State == "walk" || State == "idle") frame %= clip.Frames.Length;
                if (frame >= clip.Frames.Length) return true;
                View.sprite = clip.Frames[frame];
                return false;
            }
        }

        Actor CreateActor(string key, float x, float y, int side, float scale = 1f)
        {
            if (!animations.TryGetValue(key, out var clips))
            {
                var actor = layout["actors"][key];
                var texture = SpriteFor((string)actor["atlas"]).texture;
                animations[key] = clips = new Dictionary<string, Clip>();
                foreach (var entry in (JObject)actor["clips"])
                {
                    var data = entry.Value;
                    var frames = (JArray)data["frames"];
                    var sprites = new Sprite[frames.Count];
                    for (int i = 0; i < frames.Count; i++)
                    {
                        var f = frames[i];
                        var rect = new Rect((int)f["x"], texture.height - (int)f["y"] - (int)f["h"],
                            (int)f["w"], (int)f["h"]);
                        sprites[i] = Sprite.Create(texture, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
                    }
                    var size = sprites[0].rect.size;
                    clips[entry.Key] = new Clip
                    {
                        Fps = (float)data["fps"], Frames = sprites,
                        Pivot = new Vector2((float)data["pivotX"] / size.x, 1 - (float)data["pivotY"] / size.y)
                    };
                }
            }
            var node = Node(arena, key, x, y, 0, 0);
            node.localScale = new Vector3(side * scale, scale, 1);
            return new Actor { View = Picture(node, null), Clips = clips };
        }

        void OnDestroy()
        {
            if (skillDemoFrames != null)
                foreach (var sprite in skillDemoFrames) Destroy(sprite);
            foreach (var clips in animations.Values)
                foreach (var clip in clips.Values)
                    foreach (var sprite in clip.Frames) Destroy(sprite);
        }
    }
}
